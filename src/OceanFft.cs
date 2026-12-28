using System;
using System.Threading;

namespace DawnVisualPack
{
    // No Unity objects on the worker. A single in-flight result belongs to
    // this sea only. Releasing it never requires a wait on the render thread.
    internal sealed class OceanFft
    {
        internal const int Size = 128;
        const int Count = Size * Size;
        const float Tau = 2f * MathF.PI;
        struct Mode
        {
            internal int index, mirror;
            internal float x,z, phase, omega, weight;
        }
        readonly Mode[] modes = new Mode[Count];
        int modeCount;
        readonly float[] re = new float[Count], im = new float[Count];
        readonly float[] cos = new float[Size/2], sin = new float[Size/2];
        readonly int[] reversed = new int[Size];
        readonly WaitCallback work;
        internal readonly byte[] Pixels = new byte[Count*4];
        internal float Tile { get; private set; }
        internal float[] Height => re;
        float time, windX, windZ, length;
        Exception error;
        volatile int state; // 0 available, 1 writing, 2 ready for upload

        internal OceanFft() { work = Run; }
        internal bool Ready => state == 2;
        internal void Published() => state = 0;
        internal bool Request(float seconds, float x, float z, float tile)
        {
            if (state != 0) return false;
            time = seconds; windX = x; windZ = z; length = tile;
            state = 1;
            if (!ThreadPool.QueueUserWorkItem(work)) throw new InvalidOperationException("FFT worker");
            return true;
        }
        void Run(object unused)
        {
            try { Generate(time, windX, windZ, length); }
            catch (Exception e) { error = e; }
            finally { state = 2; }
        }
        internal void CheckResult()
        {
            if (error != null) throw new InvalidOperationException("FFT spectrum", error);
        }

        void Initialize()
        {
            for (int i=0; i<Size; i++)
            {
                for (int n=Size, j=i; n>1; n>>=1, j>>=1)
                    reversed[i] = (reversed[i]<<1) | (j&1);
                if (i >= Size/2) continue;
                cos[i] = MathF.Cos(Tau*i/Size);
                sin[i] = MathF.Sin(Tau*i/Size);
            }
            // Fixed random phases, independent of player position or frame rate.
            // Keep the long swells in the existing analytic model. Roll off
            // both ends of a k^-4 power spectrum before the Nyquist limit.
            var random = new Random(734917);
            for (int z=-Size/2+1; z<Size/2; z++)
            for (int x=-Size/2+1; x<Size/2; x++)
            {
                float r2 = x*x + z*z;
                if (r2 < 9 || r2 > 48*48) continue;
                float r = MathF.Sqrt(r2);
                modes[modeCount++] = new Mode {
                    index = Wrap(z)*Size + Wrap(x), mirror = Wrap(-z)*Size + Wrap(-x),
                    x = x/r, z = z/r, omega = MathF.Sqrt(9.81f*Tau*r),
                    phase = (float)random.NextDouble()*Tau,
                    weight = MathF.Sqrt(-MathF.Log(Math.Max(1e-7f,(float)random.NextDouble()))) *
                        MathF.Exp(-18f/r2 - r2/900f) / r2
                };
            }
        }
        static int Wrap(int i) => i & (Size-1);
        internal void Generate(float seconds, float wx, float wz, float tile)
        {
            if (modeCount == 0) Initialize();
            Tile = tile;
            float wind = MathF.Sqrt(wx*wx + wz*wz);
            if (float.IsFinite(wind) && wind > .0001f) { wx /= wind; wz /= wind; }
            else { wx = 0; wz = 0; }
            float clock = seconds / MathF.Sqrt(tile);
            Array.Clear(re,0,Count);
            Array.Clear(im,0,Count);
            float energy = 0;
            for (int i=0; i<modeCount; i++)
            {
                ref var m = ref modes[i];
                float dot = m.x*wx + m.z*wz;
                // Downwind waves dominate, with a weaker cross sea.
                float axis = dot*dot;
                float a = m.weight * (.045f + axis*(.22f + .78f*axis)*(dot>0 ? 1f : .10f));
                float p = m.phase - m.omega*clock;
                float u = a*MathF.Cos(p), v = a*MathF.Sin(p);
                re[m.index] += u; im[m.index] += v;
                re[m.mirror] += u; im[m.mirror] -= v;
                energy += 2*a*a;
            }
            // Fourier series coefficients already carry spatial amplitude.
            // Normalize expected RMS once, preserving wave-group fluctuations.
            float gain = .42f / MathF.Sqrt(energy);
            for (int i=0; i<Size; i++) Inverse(i*Size,1);
            for (int i=0; i<Size; i++) Inverse(i,Size);
            for (int i=0; i<Count; i++) re[i] *= gain;
            Encode();
        }

        void Inverse(int start, int stride)
        {
            for (int i=0; i<Size; i++)
            {
                if (reversed[i]<=i) continue;
                int a=start+i*stride, b=start+reversed[i]*stride;
                float u=re[a], v=im[a];
                re[a]=re[b]; im[a]=im[b]; re[b]=u; im[b]=v;
            }
            for (int half=1; half<Size; half*=2)
            {
                int step=Size/(half*2);
                for (int group=0; group<Size; group+=half*2)
                for (int i=0; i<half; i++)
                {
                    int a=start+(group+i)*stride, b=a+half*stride, k=i*step;
                    float u=re[b]*cos[k]-im[b]*sin[k], v=re[b]*sin[k]+im[b]*cos[k];
                    re[b]=re[a]-u; im[b]=im[a]-v;
                    re[a]+=u; im[a]+=v;
                }
            }
        }

        static byte Pack(float v) => (byte)Math.Clamp((int)(v+.5f),0,255);
        void Encode()
        {
            float scale=.5f*Size/Tile;
            for (int z=0; z<Size; z++)
            for (int x=0; x<Size; x++)
            {
                int i=z*Size+x;
                float nx=(re[z*Size+Wrap(x-1)]-re[z*Size+Wrap(x+1)])*scale;
                float nz=(re[Wrap(z-1)*Size+x]-re[Wrap(z+1)*Size+x])*scale;
                float inv=127.5f/MathF.Sqrt(1+nx*nx+nz*nz);
                // Native unpack uses R*A and G. Vertex stage decodes B in metres.
                Pixels[4*i]=Pack(127.5f+nx*inv);
                Pixels[4*i+1]=Pack(127.5f+nz*inv);
                Pixels[4*i+2]=Pack(128f+64f*re[i]);
                Pixels[4*i+3]=255;
            }
        }
    }
}

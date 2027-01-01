using System;

namespace DawnVisualPack
{
    // Main-thread wind history for the 16 long wave trains. The FFT worker
    // receives only scalar samples, never references to the game or this state.
    internal sealed class OceanWind
    {
        internal readonly float[] Heading = new float[16];
        internal readonly float[] Weight = new float[16];
        readonly float[] age = new float[16];
        internal float X { get; private set; }
        internal float Z { get; private set; } = 1f;
        internal float Gust { get; private set; }
        bool initialized;

        internal void Advance(float x, float z, float turbulence, float storm, float dt)
        {
            float speed = MathF.Sqrt(x*x + z*z);
            if (float.IsFinite(speed) && speed > .3f)
            {
                X = x/speed;
                Z = z/speed;
            }
            // Retain the last bearing in a lull, including an exact reversal.
            float heading = MathF.Atan2(X,Z) * (180f/MathF.PI);
            float t = float.IsFinite(turbulence) ? Math.Max(turbulence,0f) : 0f;
            float target = Math.Clamp(t/(t+.65f) + .32f*storm,0f,1f);
            dt = Math.Clamp(dt,0f,.25f);
            Gust = initialized ? Gust + (target-Gust)*(1f-MathF.Exp(-dt/3f)) : target;
            for (int i=0; i<Heading.Length; i++)
            {
                if (!initialized)
                {
                    Heading[i]=heading;
                    Weight[i]=1f;
                    continue;
                }
                // Turning a live sinusoid would sweep distant vertices sideways.
                // Retune only at zero amplitude, staggering the handover so
                // most of the swell remains visible even in a 180 degree turn.
                float delta = Math.Abs(MathF.IEEERemainder(heading-Heading[i],360f));
                float delay = i<7 ? 3f*((i*3+2)%7) : .85f*((i*5)%9);
                float fade = i<7 ? 5f : 2.5f;
                if (age[i] >= 0f)
                {
                    if (delta < 6f && age[i] <= delay) { age[i]=0f; continue; }
                    age[i] += dt;
                    if (age[i] < delay) continue;
                    if (age[i] >= delay+fade)
                    {
                        Heading[i] = heading;
                        age[i] = -fade;
                    }
                }
                else age[i] = Math.Min(0f,age[i]+dt);
                float f = age[i] > 0f ? 1f-(age[i]-delay)/fade : 1f+age[i]/fade;
                Weight[i] = f*f*(3f-2f*f);
            }
            initialized=true;
        }
    }
}

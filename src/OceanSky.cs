using System;
using UnityEngine;

namespace DawnVisualPack
{
    // Immutable lighting for an entire cubemap refresh. The changing water normal,
    // Fresnel term, direct specular, cloud cookie and lightning remain in Boscali/Ocean.
    internal readonly struct OceanSky
    {
        readonly Vector3 sun;
        readonly Vector2 drift;
        readonly Color horizon, zenith, vapour, sparkle;
        readonly float cover, cloudWeight, width;
        internal readonly float Saturation;

        internal static Color Saturate(Color colour, float amount)
        {
            float y = colour.r * .2126f + colour.g * .7152f + colour.b * .0722f;
            return Color.Lerp(new Color(y, y, y, colour.a), colour, Unit(amount));
        }

        internal static float Unit(float x) => float.IsFinite(x) ? Math.Clamp(x, 0f, 1f) : 0f;
        internal static float Smooth(float x) { x = Unit(x); return x * x * (3f - 2f * x); }
        internal static int Size(OceanQuality q) => q == OceanQuality.精细 ? 64 : q == OceanQuality.性能 ? 16 : 32;
        internal static float Interval(OceanQuality q) => q == OceanQuality.精细 ? .25f : q == OceanQuality.性能 ? .8f : .4f;

        internal OceanSky(Vector3 sun, Color sunlight, Color fog, float power, Vector2 drift,
            float cloud, float rain, float haze, float glint, float roughness, int size, float saturation)
        {
            Saturation = Unit(saturation);
            this.sun = sun;
            this.drift = drift;
            cover = Unit(cloud);
            float day = Smooth((sun.y + .115f) * 4.5f);
            float lowSun = 1f - Smooth(sun.y * 2.65f);
            float storm = Unit(.54f * cover + .46f * rain);
            float mist = Unit(haze + .36f * rain);
            float light = (.012f + .988f * day) * (1f - .48f * storm);
            float warm = lowSun * day * (1f - storm);
            Color edge = Color.Lerp(new Color(.48f, .71f, .94f), new Color(1f, .48f, .21f), warm);
            horizon = Saturate(Color.Lerp(AtmosphereRenderer.TintHorizon(edge) * light, fog, (.22f + .53f * mist) * day), Saturation);
            var clear = Color.Lerp(new Color(.065f, .26f, .62f), new Color(.105f, .153f, .28f), lowSun);
            zenith = Color.Lerp(Saturate(AtmosphereRenderer.TintZenith(clear), Saturation) * light, horizon, mist * .75f);
            vapour = Saturate(AtmosphereRenderer.TintCloud(Color.Lerp(new Color(.96f, 1f, 1.04f), new Color(1.15f, .68f, .43f), warm)), Saturation)
                * (light * (1.14f - storm * .52f));
            cloudWeight = (1f - .82f * mist) * Smooth(cover * 7f);

            // A soft solar lobe supplements the existing sharp wave glints. Keep
            // it wider than one texel so the sun does not blink between texels.
            float spread = Math.Max(1.7f / size, .046f + .55f * roughness);
            width = 2f / (2.25f * spread * spread);
            float visible = Smooth(sun.y * 16f) * Unit(power) * (1f - .95f * Smooth(cover))
                * (1f - .88f * Unit(rain)) * (1f - .92f * mist);
            sparkle = Color.Lerp(sunlight, new Color(1f, .48f, .16f), lowSun * .8f)
                * (Unit(glint) * visible * Math.Min(7f, .5f / spread));
        }

        // Cube directions share the same projection and noise across all six faces.
        internal static Vector3 Direction(int face, float u, float v)
        {
            var d = face switch {
                0 => new Vector3(1, -v, -u), 1 => new Vector3(-1, -v, u),
                2 => new Vector3(u, 1, v), 3 => new Vector3(u, -1, -v),
                4 => new Vector3(u, -v, 1), _ => new Vector3(-u, -v, -1)
            };
            return d * (1f / (float)Math.Sqrt(1f + u * u + v * v));
        }

        // Sample depends on |y|. Mirror side faces in place, and -Y from +Y.
        internal void FillFace(int face, int size, Color[] dest, Color[] positiveY)
        {
            float step = 2f / size;
            int rows = face == 2 || face == 3 ? size : size / 2;
            for (int y = 0; y < rows; y++)
            {
                int row = y * size, flip = (size - 1 - y) * size;
                if (face == 3)
                {
                    Array.Copy(positiveY, flip, dest, row, size);
                    continue;
                }
                for (int x = 0; x < size; x++)
                    dest[row+x] = Sample(Direction(face, (x+.5f)*step-1, (y+.5f)*step-1));
                if (face != 2) Array.Copy(dest, row, dest, flip, size);
            }
        }

        static float Hash(int x, int y)
        {
            unchecked
            {
                uint v = (uint)((x & 63) + 64 * (y & 63));
                v = (v ^ (v >> 5)) * 0x7feb352du;
                v = (v ^ (v >> 15)) * 0x846ca68bu;
                return (v >> 16) * (1f / 65535f);
            }
        }

        static float Noise(float x, float y)
        {
            int a = (int)Math.Floor(x), b = (int)Math.Floor(y);
            float u = Smooth(x - a), v = Smooth(y - b);
            float p = Hash(a,b), q = Hash(a,b+1);
            p += (Hash(a+1,b) - p) * u;
            q += (Hash(a+1,b+1) - q) * u;
            return p + (q - p) * v;
        }

        internal Color Sample(Vector3 d)
        {
            // Extend the sky below the horizon for rough mip levels.
            float h = Math.Abs(d.y);
            float scale = 2.25f / (.28f + h);
            float x = d.x * scale - drift.x, z = d.z * scale - drift.y;
            float n = .72f * Noise(x,z) + .28f * Noise(2*x-z, x+2*z);
            float cloud = Smooth((n + cover - .82f) * 2.8f) * cloudWeight * Smooth(h * 7f);
            var c = Color.Lerp(horizon, zenith, Smooth(h * 1.35f));
            c = Color.Lerp(c, vapour * (.74f + .42f * n), cloud);
            float cos = sun.x * d.x + sun.y * h + sun.z * d.z;
            float peak = 1f / (1f + Math.Max(0f, 1f - cos) * width);
            c += sparkle * (peak * peak * (1f - .72f * cloud));
            c.a = 1f;
            return c;
        }
    }
}

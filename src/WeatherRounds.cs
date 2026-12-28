using System;
using BoscaliSummer.Features.Weather.Domain;

namespace DawnVisualPack
{
    // No camera, wall clock, Unity random state or frame counter. Forecasts and
    // late joiners may query any mission second in any order.
    internal readonly struct WeatherRounds
    {
        const int Count = 181, Period = 38010;
        [ThreadStatic] static Table cached;
        sealed class Table
        {
            internal readonly uint Seed;
            internal readonly int Cycle;
            internal readonly int[] Ends = new int[Count];

            internal Table(uint seed, int cycle)
            {
                Seed = seed;
                Cycle = cycle;
                uint state = unchecked(seed + 0x9E3779B9u * ((uint)cycle + 1));
                if (state == 0) state = 1;
                for (int i = 0; i < Count; i++) Ends[i] = i;
                for (int i = Count - 1; i > 0; i--)
                {
                    state ^= state << 13;
                    state ^= state >> 17;
                    state ^= state << 5;
                    int j = (int)(((ulong)state * (uint)(i + 1)) >> 32);
                    int tmp = Ends[i]; Ends[i] = Ends[j]; Ends[j] = tmp;
                }
                int end = 0;
                for (int i = 0; i < Count; i++) Ends[i] = end += 120 + Ends[i];
            }
        }

        internal readonly int Index, Start, End;
        internal readonly float Global;
        readonly uint regionSeed;

        internal static bool Applies(WeatherKey key) => key != null &&
            key.Story == WeatherKey.None && key.SkyPin == WeatherKey.None;

        internal WeatherRounds(WeatherKey key, float seconds)
        {
            float time = Math.Max(0f, key.Dynamic ? seconds : key.Epoch);
            int whole = (int)time, cycle = whole / Period;
            var table = cached;
            if (table == null || table.Seed != key.Seed || table.Cycle != cycle)
                cached = table = new Table(key.Seed, cycle);
            int i = Array.BinarySearch(table.Ends, whole % Period);
            i = i < 0 ? ~i : i + 1;
            Index = cycle * Count + i;
            Start = cycle * Period + (i == 0 ? 0 : table.Ends[i - 1]);
            End = cycle * Period + table.Ends[i];

            // Pace affects only the easing window. Even the shortest round
            // has a settled interval, and no accumulated time drift.
            float duration = Math.Clamp(136f - 2.6f * key.SystemSpeed, 76f, 112f);
            float blend = Smooth((time - Start) / duration);
            float prev = Target(key, Math.Max(0, Index - 1));
            Global = Mix(prev, Target(key, Index), blend);
            regionSeed = key.Seed ^ 0xE3785AF3u;
        }

        static float Mix(float a, float b, float t) => a + (b - a) * t;
        static float Smooth(float t)
        {
            t = Math.Clamp(t, 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        static float Noise(uint seed, int x, int z)
        {
            unchecked
            {
                uint h = seed ^ ((uint)x * 0x9E3779B9u) ^ ((uint)z * 0x85EBCA6Bu);
                h = (h ^ (h >> 16)) * 0x7FEB352Du;
                h = (h ^ (h >> 15)) * 0x846CA68Bu;
                return ((h ^ (h >> 16)) >> 8) * (1f / 16777216f);
            }
        }

        // Start in the mission's climate-adjusted regime. Cross intermediate
        // regimes on the way to each new anchor, including across table wraps.
        static float Anchor(WeatherKey key, int n) => n == 0
            ? 0.05f + 0.15f * Math.Min(6, (int)key.MissionClass)
            : 0.05f + 0.90f * Noise(key.Seed ^ 0xDF3418A7u, n, 0);

        static float Target(WeatherKey key, int index) =>
            Mix(Anchor(key, index / 3), Anchor(key, index / 3 + 1), (index % 3) / 3f);

        static float Grid(uint seed, float x, float z)
        {
            int i = (int)Math.Floor(x), j = (int)Math.Floor(z);
            float u = Smooth(x - i), v = Smooth(z - j);
            return Mix(Mix(Noise(seed, i, j), Noise(seed, i + 1, j), u),
                       Mix(Noise(seed, i, j + 1), Noise(seed, i + 1, j + 1), u), v);
        }

        // A stationary, continuous anomaly shared by every round. A second,
        // rotated grid hides the alignment of the first. Worst-case difference
        // is 0.4 over the whole map, with no steps at cell boundaries.
        internal float Local(float x, float z) => Math.Clamp(Global + Anomaly(x, z), 0f, 1f);
        internal float Anomaly(float x, float z)
        {
            float broad = Grid(regionSeed, x / 48000f, z / 48000f);
            float detail = Grid(regionSeed ^ 0x58BCA163u, (0.8f*x + 0.6f*z) / 30000f,
                (0.8f*z - 0.6f*x) / 30000f);
            return 0.4f * (Mix(broad, detail, 0.3f) - 0.5f);
        }

        static float Cover(float s) => Smooth((s - 0.04f) / 0.72f);
        const float RainStart = .63f;
        static float Rain(float s) => Smooth((s - RainStart) / .36f);
        internal static float OpeningStrength(float dryness, float local, float cover) =>
            Smooth((dryness - .035f) / .12f) * Smooth((RainStart - local) / .25f) * Smooth(cover * 4f);
        static float Storm(float s) => Smooth((s - 0.81f) / 0.18f);
        float Base => 2780f - 1840f * Global;
        float Depth => 950f + 2050f * Global + 3400f * Smooth((Global - 0.58f) / 0.42f);

        internal CloudSignal Sky(float min, float max)
        {
            var sky = CloudSignal.Sample(Cover(Global), Cover(Global), 0, Storm(Global),
                Rain(Global), Depth, min, max);
            sky.Flat = 0.45f * Smooth((Global - 0.42f) / 0.24f) * (1f - Storm(Global));
            return sky;
        }

        internal WeatherPoint Sample(WeatherField field, float x, float z)
        {
            var key = field.Key;
            var p = new WeatherPoint();
            float s = Local(x, z), rain = Rain(s), storm = Storm(s);
            float cover = Cover(s);
            p.SkyCover = p.BackgroundCover = cover;
            p.LowCover = cover * (0.65f + 0.35f * s);
            p.MidCover = 0.44f * cover;
            p.HighCover = 0.22f * cover;
            p.ClusterCover = p.CellCover = p.CellShape = p.CoreDepth = storm;
            p.Convective = p.ConvectiveShare = storm;
            // The core stores normalized conditions, not a regime enum.
            p.ClassSampled = s;
            p.BaseVariation = 0;
            p.NativeDeck = p.CloudBase = p.RainBase = Base;
            p.NativeDeckTop = p.CloudTop = p.RainTop = p.HighTop = Base + Depth;
            p.LowTop = p.DeckTop = Base + Depth * 0.55f;
            p.MidBase = Base + Depth * 0.45f;
            p.MidTop = Base + Depth * 0.8f;
            p.HighBase = Base + Depth * 0.75f;
            p.RainCover = rain;
            p.RainRate = rain * 20f;
            p.LightningRate = WeatherClimate.Storms(key.Climate) ? storm * 0.2f : 0f;
            p.Hail = false;
            float haze = Math.Max(0.5f, field.HazeScale * field.climateHaze);
            p.VisibilityKm = Math.Clamp((55f - 32f * cover - 19f * rain) / haze, 0.3f, 50f);
            p.Temperature = 21f + field.diurnal + field.climateShift - 4f * rain;
            p.Qnh = 1021f - 19f * s;
            p.Dewpoint = p.Temperature - Mix(9f, 0.5f, Math.Min(1f, 0.6f * cover + 0.6f * rain));

            // Keep the mission's prevailing direction and let the host apply
            // the configured wind variability to a map-wide speed ratio.
            float heading = key.DownwindHeading * (MathF.PI / 180f);
            float speed = 4.5f + 5f * Global + 4f * Rain(Global);
            p.WindX = MathF.Sin(heading) * speed;
            p.WindZ = MathF.Cos(heading) * speed;
            p.WindUp = 0;
            p.Turbulence = 0.03f + 0.12f * Global + 0.22f * Rain(Global);
            p.Gust = speed * p.Turbulence;
            return p;
        }
    }
}

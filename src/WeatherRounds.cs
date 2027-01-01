using System;
using BoscaliSummer.Features.Weather.Domain;

namespace DawnVisualPack
{
    // No camera, wall clock, Unity random state or frame counter. Forecasts and
    // late joiners may query any mission second in any order.
    internal readonly struct WeatherRounds
    {
        const int Count = 181;
        // Pure mission inputs only. No Unity objects on forecast worker threads.
        internal sealed class Mission
        {
            internal readonly int BaseSeconds, Slot;
            internal readonly float Strength, Coverage, Height, Speed, Turbulence, Conditions;
            internal Mission(float random,float conditions,float height,float speed,float turbulence)
            {
                BaseSeconds = random <= 0 ? 0 : (int)Math.Round(300-240*Math.Clamp(random,0f,1f));
                // Same floor and clamp as EnvironmentTab.UpdateLabels.
                Conditions=Math.Clamp(conditions,0,1);
                Slot = Math.Clamp((int)(Conditions*5),0,4);
                Strength = Slot switch { 0 => 0f, 1 => .275f, 2 => .524f, 3 => .61f, _ => .99f };
                Coverage = WeatherProfiles.Coverage(Slot switch {
                    0 => WeatherProfiles.Clear, 1 => WeatherProfiles.Fair, 2 => WeatherProfiles.Moderate,
                    3 => WeatherProfiles.Overcast, _ => WeatherProfiles.Storm
                });
                Height=height;
                Speed=Math.Max(0,speed);
                Turbulence=Math.Max(0,turbulence);
            }
        }
        internal static volatile Mission Settings;
        // Keep the native weather bins independent of the visual cover curve.
        internal const float OvercastStart = .54f, StormStart = .81f;
        const double GoodShare = .618, BadShare = 1 - GoodShare;
        const double ModerateShare = BadShare * GoodShare;
        const double SevereShare = BadShare * BadShare;
        const double TimingVariation = 150; // Up to 75 seconds of bias in a round's choice.
        const float MaxChange = .30f, TableBoundary = .48f;
        [ThreadStatic] static Table cached;
        sealed class Table
        {
            internal readonly uint Seed;
            internal readonly int Cycle;
            internal readonly int MissionClass;
            internal readonly Mission Setup;
            internal readonly float TransitionSeconds;
            internal readonly int[] Ends = new int[Count];
            internal readonly float[] Targets = new float[Count];
            internal float LastTime = float.NaN, Heading, Response;
            internal WeatherRounds Last;
            internal float Initial => Cycle == 0 ? (Setup?.Strength ?? (.05f + .15f * MissionClass)) : TableBoundary;

            internal Table(uint seed, int cycle, int missionClass, float transitionSeconds, Mission setup)
            {
                Setup = setup;
                Seed = seed;
                Cycle = cycle;
                MissionClass = missionClass;
                TransitionSeconds = transitionSeconds;
                if (setup?.BaseSeconds==0)
                {
                    Ends[0]=int.MaxValue;
                    Targets[0]=Initial;
                    return;
                }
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
                for (int i = 0; i < Count; i++) Ends[i] = end += (setup?.BaseSeconds ?? 120) + Ends[i];
                PlanWeather();
            }

            void PlanWeather()
            {
                double good = 0, moderate = 0, severe = 0;
                float previous = Initial;
                for (int i = 0; i < Count; i++)
                {
                    int seconds = Ends[i] - (i == 0 ? 0 : Ends[i - 1]);
                    if (Cycle == 0 && i == 0)
                        Targets[i] = previous;
                    else
                    {
                        // The shared boundary lets a late joiner build any table
                        // directly. Reserve enough rounds to ease toward it.
                        float reach = MaxChange * (Count - 1 - i);
                        float min = Math.Max(previous - MaxChange, TableBoundary - reach);
                        float max = Math.Min(previous + MaxChange, TableBoundary + reach);
                        min = Math.Min(min, max); // Guard rounding at the boundary.
                        int round = Cycle * Count + i;
                        uint weatherSeed = Seed ^ 0xDF3418A7u;
                        double Jitter(int band) => TimingVariation * (Noise(weatherSeed, round, band + 3) - .5);
                        double dueGood = Ends[i] * GoodShare - good + Jitter(0);
                        double dueModerate = Ends[i] * ModerateShare - moderate + Jitter(1);
                        double dueSevere = Ends[i] * SevereShare - severe + Jitter(2);
                        double bestScore = double.NegativeInfinity;
                        for (int band = 0; band < 3; band++)
                        {
                            float sample = Noise(weatherSeed, round, band);
                            float desired = band switch
                            {
                                0 => Mix(.06f, TableBoundary, sample),
                                1 => Mix(.60f, .755f, sample),
                                _ => Mix(.86f, .95f, sample)
                            };
                            float target = Math.Clamp(desired, min, max);
                            double a = SecondsBelow(previous, target, OvercastStart, seconds, TransitionSeconds);
                            double b = SecondsBelow(previous, target, StormStart, seconds, TransitionSeconds) - a;
                            double c = seconds - a - b;
                            // Compare how much each option reduces the squared
                            // difference from the desired elapsed time in each band.
                            double score = a * (dueGood - .5 * a) + b * (dueModerate - .5 * b) +
                                c * (dueSevere - .5 * c);
                            if (score <= bestScore) continue;
                            bestScore = score;
                            Targets[i] = target;
                        }
                    }
                    double nextGood = SecondsBelow(previous, Targets[i], OvercastStart, seconds, TransitionSeconds);
                    double nextModerate = SecondsBelow(previous, Targets[i], StormStart, seconds, TransitionSeconds) - nextGood;
                    good += nextGood;
                    moderate += nextModerate;
                    severe += seconds - nextGood - nextModerate;
                    previous = Targets[i];
                }
            }
        }

        internal readonly int Index, Start, End;
        internal readonly float Global;
        readonly Mission setup;
        readonly float opening;
        internal bool Locked => setup?.BaseSeconds==0;
        internal float WindSpeed => MathF.Sqrt(windX*windX+windZ*windZ);
        internal float Turbulence => turbulence;
        // Map the two automatic weather boundaries to the start of the
        // native overcast and thunderstorm bins without a jump at either.
        internal float NativeConditions
        {
            get
            {
                float value=Global<OvercastStart ? .6f*(Global/OvercastStart) :
                    Global<StormStart ? .6f+.2f*((Global-OvercastStart)/(StormStart-OvercastStart)) :
                    .8f+.2f*((Global-StormStart)/(1-StormStart));
                return opening==1 ? setup.Conditions : Mix(value,setup?.Conditions ?? 0,opening);
            }
        }
        readonly float windX, windZ, turbulence, gust;
        readonly uint regionSeed;

        internal static bool Applies(WeatherKey key) => key != null &&
            key.Story == WeatherKey.None && key.SkyPin == WeatherKey.None;

        internal WeatherRounds(WeatherKey key, float seconds)
        {
            setup = Settings;
            int basis = setup?.BaseSeconds ?? 120;
            int period = Count*(basis+90);
            float time = basis==0 ? 0 : Math.Max(0f, key.Dynamic ? seconds : key.Epoch);
            int whole = (int)time, cycle = whole / period;
            int missionClass = Math.Min(6, (int)key.MissionClass);
            float duration = Math.Min(Math.Max(1,basis),Math.Clamp(136f - 2.6f * key.SystemSpeed, 76f, 112f));
            var table = cached;
            if (table == null || table.Seed != key.Seed || table.Cycle != cycle ||
                table.MissionClass != missionClass || table.TransitionSeconds != duration || table.Setup!=setup)
                cached = table = new Table(key.Seed, cycle, missionClass, duration, setup);
            // A forecast can seek backwards. Reuse only an exact time and heading
            // within the same seeded table, never a frame number or a camera position.
            float heading = key.DownwindHeading * (MathF.PI / 180f);
            float response=MissionWind.Response;
            if (table.LastTime == time && table.Heading == heading && table.Response==response)
            {
                this = table.Last;
                return;
            }
            int i = basis==0 ? 0 : Array.BinarySearch(table.Ends, whole % period);
            i = basis==0 ? 0 : i < 0 ? ~i : i + 1;
            Index = cycle * Count + i;
            Start = cycle * period + (i == 0 ? 0 : table.Ends[i - 1]);
            End = basis==0 ? int.MaxValue : cycle * period + table.Ends[i];

            float blend = Smooth((time - Start) / duration);
            opening = setup==null ? 0 : Index==0 ? 1 : Index==1 ? 1-blend : 0;
            float prev = i == 0 ? table.Initial : table.Targets[i - 1];
            Global = Mix(prev, table.Targets[i], blend);
            regionSeed = RegionSeed(key.Seed);
            float rain = Rain(Global);
            float speed = MissionWind.Speed(setup?.Speed ?? 0,Global,rain,Storm(Global),response);
            windX = MathF.Sin(heading) * speed;
            windZ = MathF.Cos(heading) * speed;
            turbulence = 0.03f + 0.12f * Global + 0.22f * rain;
            gust = speed * turbulence;
            table.Last = this;
            table.LastTime = time;
            table.Heading = heading;
            table.Response = response;
        }

        static float Mix(float a, float b, float t) => a + (b - a) * t;
        static float Smooth(float t)
        {
            t = Math.Clamp(t, 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        static double SecondsBelow(float start, float end, float threshold, int seconds, float transitionSeconds)
        {
            bool startsBelow = start < threshold;
            if (startsBelow == (end < threshold)) return startsBelow ? seconds : 0;
            float fraction = (threshold - start) / (end - start);
            float lo = 0, hi = 1;
            for (int i = 0; i < 14; i++)
            {
                float mid = (lo + hi) * .5f;
                if (Smooth(mid) < fraction) lo = mid;
                else hi = mid;
            }
            double crossing = (lo + hi) * .5 * transitionSeconds;
            return startsBelow ? crossing : seconds - crossing;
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
        internal float Anomaly(float x, float z) =>
            opening == 1f ? 0f : (1f - opening) * SpatialAnomaly(regionSeed, x, z);

        // Reuse the sampled field at the cached gap centres. Suppress breaks
        // where the local weather is turning to rain.
        internal float GapLocal(float dryness) => Math.Clamp(Global - (1f - opening) * dryness, 0f, 1f);
        internal static float GapFade(float local) => Smooth((RainStart - local) / .02f);

        internal static uint RegionSeed(uint seed) => seed ^ 0xE3785AF3u;

        // Open broad windows in broken cloud, with smaller breaks in stratus.
        internal static float GapScale(float cover) =>
            Smooth(cover / .48f) * (1f - Smooth((cover - .48f) / .40f));

        internal static float SpatialAnomaly(uint regionSeed, float x, float z)
        {
            float broad = Grid(regionSeed, x / 48000f, z / 48000f);
            float detail = Grid(regionSeed ^ 0x58BCA163u, (0.8f*x + 0.6f*z) / 30000f,
                (0.8f*z - 0.6f*x) / 30000f);
            return 0.4f * (Mix(broad, detail, 0.3f) - 0.5f);
        }

        // Interpolate between dry mission presets, then rejoin the rain curve.
        static float Cover(float s)
        {
            float fair = WeatherProfiles.Coverage(WeatherProfiles.Fair);
            float moderate = WeatherProfiles.Coverage(WeatherProfiles.Moderate);
            float overcast = WeatherProfiles.Coverage(WeatherProfiles.Overcast);
            if (s <= .275f) return fair * Smooth(s / .275f);
            if (s <= .524f) return Mix(fair, moderate, (s - .275f) / (.524f - .275f));
            if (s <= .61f) return Mix(moderate, overcast, (s - .524f) / (.61f - .524f));
            if (s <= RainStart) return Mix(overcast, .85f, (s - .61f) / (RainStart - .61f));
            return .85f + .15f * Smooth((s - RainStart) / .13f);
        }
        const float RainStart = .63f;
        static float Rain(float s) => Smooth((s - RainStart) / .36f);
        internal static float OpeningStrength(float dryness, float local, float cover) =>
            Smooth((dryness - .035f) / .12f) * Smooth((RainStart - local) / .25f) * Smooth(cover * 4f);
        static float Storm(float s) => Smooth((s - StormStart) / 0.18f);
        internal float Base => Mix(2780f - 1840f * Global,setup?.Height ?? 0,opening)
            + WeatherProfiles.OvercastLift * Smooth((Global - .524f) / .086f) * (1f - Smooth((Global - .61f) / .1f));
        float MissionCover(float cover) => Mix(cover,setup?.Coverage ?? 0,opening);
        float Depth
        {
            get
            {
                float dry = Mix(WeatherProfiles.FairDepth, 2000f, Smooth((Global - .275f) / .249f));
                dry = Mix(dry, 1450f, Smooth((Global - .524f) / .086f));
                float wet = 950f + 2050f * Global + 3400f * Smooth((Global - .58f) / .42f);
                return Mix(dry, wet, Smooth((Global - .61f) / .10f));
            }
        }

        internal CloudSignal Sky(float min, float max)
        {
            var sky = CloudSignal.Sample(Cover(Global), Cover(Global), 0, Storm(Global),
                Rain(Global), Depth, min, max);
            float broken = Smooth((Global - .275f) / .249f);
            float stratus = Smooth((Global - .524f) / .086f);
            float dry = 1f - Smooth((Global - .61f) / .10f);
            sky.Tall += .24f * broken * (1f - stratus);
            sky.Flat = Mix(.45f * (1f - Storm(Global)), Mix(.10f, 1f, stratus), dry);
            sky.Cover = MissionCover(sky.Cover);
            return sky;
        }

        internal WeatherPoint Sample(WeatherField field, float x, float z)
        {
            var key = field.Key;
            var p = new WeatherPoint();
            float s = Local(x, z), rain = Rain(s), storm = Storm(s);
            float cover = MissionCover(Cover(s));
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

            // Forecasts use prevailing direction. Live samples also receive
            // the current native wind after the game's heading interpolation.
            p.WindX = windX;
            p.WindZ = windZ;
            p.WindUp = 0;
            p.Turbulence = turbulence;
            p.Gust = gust;
            return p;
        }
    }
}

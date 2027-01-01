using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using BoscaliSummer.Features.Weather.Domain;
using BoscaliSummer.Features.Weather.Runtime;

namespace DawnVisualPack
{
    internal static class WeatherProfiles
    {
        internal const byte Clear = 0, Fair = 7, Moderate = 17, Overcast = 28, Wet = 34, Storm = 44;
        internal const byte Eye = 8, Wave = 16, Fog = 32, Squall = 3;

        // WithSkyPin alone preserves the previous scenario's structure bits,
        // story and absolute anchor. Normalise before PinSky broadcasts the key.
        internal static WeatherKey CleanKey(WeatherKey key, byte sky) =>
            key.With(WeatherKey.None, sky, 0).WithoutAnchor();

        internal static bool Pin(WeatherManager manager, byte sky)
        {
            var previous = manager.LiveKey;
            if (previous == null || !manager.CanCommand) return false;
            var previousRain = manager.forcedRainIntensity;
            manager.fieldKey = CleanKey(previous, sky);
            manager.forcedRainIntensity = Dry(sky) ? 0f : (float?)null;
            if (manager.PinSky(sky))
            {
                manager.nextLocalSample = 0f;
                return true;
            }
            manager.fieldKey = previous;
            manager.forcedRainIntensity = previousRain;
            return false;
        }

        static bool Dry(byte sky) => sky is Clear or Fair or Moderate or Overcast;

        internal static void MovingFront(WeatherScenario __0, ref WeatherKey __result)
        {
            if (__0 == WeatherScenario.FrontalPassage && __result != null)
                __result = __result.Rebased(__result.Epoch, true, Math.Max(10f, __result.SystemSpeed));
        }

        // Fixed commands remain independent of the automatic schedule.
        internal static bool Fixed(WeatherKey k) => k != null && k.Sets == 0 &&
            k.Story == WeatherKey.None && (Dry(k.SkyPin) || k.SkyPin == Wet || k.SkyPin == Storm);

        internal static float Coverage(byte sky) => sky switch
        {
            Clear => 0f, Fair => .20f, Moderate => .48f, Overcast => .765f, Wet => 0.94f, Storm => 1f,
            _ => throw new ArgumentOutOfRangeException(nameof(sky))
        };

        internal const float OvercastLift = 200f;
        internal const float FairDepth = 600f;

        // EnvironmentTab divides the slider into equal bins. The coverage
        // used by the cloud shader instead has non-uniform breakpoints.
        internal static float NativePin(byte sky) => sky switch
        {
            Clear => 0f, Fair => .25f, Moderate => .5f, Overcast => .7f, Wet => .77f, Storm => 1f,
            _ => throw new ArgumentOutOfRangeException(nameof(sky))
        };

        static float Smooth(float x)
        {
            x = Math.Clamp(x, 0f, 1f);
            return x * x * (3f - 2f * x);
        }

        static void Precipitation(ref WeatherPoint p, float amount, bool electric)
        {
            p.RainRate = 20f * amount;
            p.RainCover = amount > 0 ? Math.Max(amount, p.RainCover) : 0;
            if (amount > 0)
            {
                p.RainBase = Math.Max(250f, p.CloudBase);
                p.RainTop = Math.Max(p.RainBase + 500f, p.CloudTop);
            }
            if (!electric)
            {
                p.LightningRate = p.ConvectiveShare = 0;
                p.Hail = false;
                p.Convective = Math.Min(p.Convective, 0.06f);
            }
        }

        // Shared by the local view, forecast, native weather and rain/lighting
        // queries. VerticalRain still attenuates precipitation above the deck.
        internal static void ShapePoint(byte sky, ref WeatherPoint p)
        {
            p.SkyCover = Coverage(sky);
            p.LowCover = Dry(sky) ? p.SkyCover * .85f : Math.Max(0.84f, p.LowCover);
            if (Dry(sky))
            {
                p.BackgroundCover = p.SkyCover;
                if (sky == Overcast)
                {
                    p.CloudBase = p.NativeDeck = (WeatherRounds.Settings?.Height ?? p.CloudBase) + OvercastLift;
                    p.CloudTop = p.NativeDeckTop = p.CloudBase + 1450f;
                }
                if (sky == Fair)
                {
                    p.CloudTop = p.NativeDeckTop = p.CloudBase + FairDepth;
                    p.MidCover = p.HighCover = p.Convective = 0;
                }
                Precipitation(ref p, 0, false);
                p.CoreDepth = 0;
                p.VisibilityKm = Math.Max(sky == Clear ? 45f : sky == Fair ? 32f : 16f, p.VisibilityKm);
                return;
            }
            bool storm = sky == Storm;
            p.CloudTop = Math.Max(p.CloudTop, p.CloudBase + (storm ? 6000f : 2500f));
            p.VisibilityKm = Math.Min(p.VisibilityKm, storm ? 7f : 14f);
            if (storm) p.Convective = Math.Max(0.85f, p.Convective);
            Precipitation(ref p, Math.Clamp(p.RainRate / 20f, storm ? 0.72f : 0.35f, storm ? 1f : 0.62f), storm);
        }

        internal static bool TimedSample(WeatherField __instance, float __0, float __1, ref WeatherPoint __result)
        {
            var key = __instance.Key;
            if (!WeatherRounds.Applies(key)) return true;
            __result = new WeatherRounds(key, __instance.Time).Sample(__instance, __0, __1);
            return false;
        }

        internal static void AfterSample(WeatherField __instance, float __0, float __1, ref WeatherPoint __result)
        {
            var manager=MissionWind.Live;
            if (manager is not null && ReferenceEquals(manager.Field,__instance) && manager.targetsReady)
            {
                var wind=manager.currentWind;
                __result.WindX=wind.x;
                __result.WindZ=wind.z;
                __result.Turbulence=manager.currentTurbulence;
                __result.Gust=__result.WindSpeed*__result.Turbulence;
            }
            var key = __instance.Key;
            if (key == null || WeatherRounds.Applies(key)) return;
            if (Fixed(key)) ShapePoint(key.SkyPin, ref __result);
            else if (key.Sets == Fog || key.Sets == Wave)
            {
                Precipitation(ref __result, 0, false);
                if (key.Sets == Fog) __result.VisibilityKm = Math.Min(__result.VisibilityKm, 1.8f);
            }
            else if (key.Sets == Eye || key.Sets == Squall)
            {
                for (int i = 0; i < __instance.SuperstructureCount; i++)
                {
                    var cell = __instance.SuperstructureAt(i);
                    if (cell.Set == Eye && key.Sets == Eye)
                    {
                        float dx = __0 - cell.X, dz = __1 - cell.Z;
                        EyeWeather(MathF.Sqrt(dx * dx + dz * dz) / Math.Max(1f, cell.Size), ref __result);
                        return;
                    }
                    if (cell.Set == 1 && key.Sets == Squall)
                    {
                        float d = Math.Abs((__0 - cell.X) * MathF.Sin(cell.Heading) +
                            (__1 - cell.Z) * MathF.Cos(cell.Heading));
                        float band = 1f - Smooth(d / Math.Max(1f, cell.Extent));
                        __result.SkyCover = Math.Max(__result.SkyCover, band);
                        __result.Convective = Math.Max(__result.Convective, band);
                        if (band > 0.1f)
                            Precipitation(ref __result, Math.Max(__result.RainRate / 20f, band * 0.88f), true);
                    }
                }
            }
        }

        internal static void EyeWeather(float distance, ref WeatherPoint p)
        {
            float wall = Smooth((distance - 0.65f) / 0.45f);
            float outer = Smooth((distance - 1.35f) / 1.2f);
            p.SkyCover = 0.06f + 0.94f * wall;
            p.LowCover = wall * 0.94f;
            p.Convective = wall * (1f - 0.38f * outer);
            p.LightningRate *= wall;
            if (wall < 0.2f) p.VisibilityKm = Math.Max(p.VisibilityKm, 35f);
            Precipitation(ref p, wall * (0.95f - 0.45f * outer), wall > 0.1f);
        }

        // Use the same map samples as the host for native parameters. Local
        // particles still use the camera's own sample.
        internal static bool SharedTargets(WeatherField __0, ref NativeBaseline __5, ref NativeValues __result)
        {
            if (!WeatherRounds.Applies(__0.Key)) return true;
            __result = NativeWeather.Server(__0, in __5);
            return false;
        }

        // Keep the climate and F1 gates. Suppress legacy lightning in dry zones.
        internal static bool StormGate(bool climate, WeatherManager manager)
        {
            WeatherKey k = manager.Field?.Key;
            if (k == null) return climate;
            if (!manager.IsManualOverride)
                return climate && (!WeatherRounds.Applies(k) || manager.LocalWeather.LightningRate > 0f);
            if (Fixed(k)) return k.SkyPin == Storm;
            if (k.Sets == Eye || k.Sets == Squall) return true;
            if (k.Sets == Fog || k.Sets == Wave) return false;
            return climate;
        }

        internal static IEnumerable<CodeInstruction> Lightning(IEnumerable<CodeInstruction> instructions)
        {
            int matches = 0;
            foreach (var instruction in instructions)
            {
                yield return instruction;
                if (instruction.operand is MethodInfo method && method.DeclaringType == typeof(WeatherClimate) &&
                    method.Name == "Storms")
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call, typeof(WeatherProfiles).GetMethod(nameof(StormGate),
                        BindingFlags.Static | BindingFlags.NonPublic));
                    matches++;
                }
            }
            if (matches != 1) throw new InvalidOperationException("Unexpected storm gate");
        }

        internal static void BeforeEase(WeatherManager __instance)
        {
            var m = __instance;
            if (!m.IsManualOverride || !m.targetsReady || m.Field == null) return;
            var k = m.Field.Key;
            if (Fixed(k)) m.targetConditions = NativePin(k.SkyPin);
            else if (k.Sets == Eye) m.targetConditions = 0.97f;
            else if (k.Sets == Fog) m.targetConditions = 0.33f;
            else if (k.Sets == Wave) m.targetConditions = 0.42f;
            // The core advances both channels exactly once, also for manual presets.
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BoscaliSummer.Features.Weather.Domain;
using HarmonyLib;
using UnityEngine;

namespace DawnVisualPack
{
    internal sealed partial class OceanLighting
    {
        // Adjacent periods form wave groups. Cross the shorter trains at
        // different angles instead of scaling every frequency by the same ratio.
        static readonly double[] Wavelengths = {
            304, 263, 175, 143, 116, 85, 68, 53, 38, 32, 24, 18, 15, 11.6, 9.8, 7.3
        };
        static readonly float[] Heading = {
            -11, -6, 9, 17, -16, 8, 14, -32, 7, -14, 43, -27, -25, 19, 54, -47
        };
        readonly int windId = Shader.PropertyToID("_OceanWind");
        static bool Enhanced => active != null && !active.failed && active.config.OceanLightingEnabled.Value;

        // Restrict the four substitutions to the visual component. Both the
        // phase integrator and floating-origin correction need the same k.
        internal static IEnumerable<CodeInstruction> WaveCalls(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            int lengths = 0, speeds = 0, heights = 0, angles = 0;
            for (int i = 0; i < code.Count; i++)
            {
                var c = code[i];
                string replacement = null;
                if (c.opcode == OpCodes.Call && c.operand is MethodInfo m && m.DeclaringType == typeof(SeaState))
                {
                    switch (m.Name)
                    {
                        case "Wavelength": replacement = nameof(Wavelength); lengths++; break;
                        case "SeaWind": replacement = nameof(SurfaceWind); break;
                        case "SeaWindFromConditions": replacement = nameof(SurfaceFallback); break;
                        case "Ease": replacement = nameof(SeaEase); speeds++; break;
                        case "Amplitudes": replacement = nameof(Amplitudes); heights++; break;
                    }
                }
                else if (i >= 2 && i+1 < code.Count && c.opcode == OpCodes.Ldelem_R4 &&
                    code[i+1].opcode == OpCodes.Add &&
                    (code[i-2].operand as FieldInfo)?.Name == "spread")
                {
                    // Consume heading + spread[i] together, preserving labels.
                    replacement = nameof(Spread);
                    code[i+1].opcode = OpCodes.Nop;
                    angles++;
                }
                if (replacement == null) continue;
                c.opcode = OpCodes.Call;
                c.operand = typeof(OceanLighting).GetMethod(replacement, BindingFlags.Static | BindingFlags.NonPublic)
                    ?? throw new MissingMethodException(replacement);
            }
            if (!((lengths == 1 && speeds + heights + angles == 0) ||
                  (lengths == 2 && speeds == 1 && heights == 1 && angles == 1)))
                throw new InvalidOperationException("海浪采样接口变化，停止替换。");
            return code;
        }

        static double Wavelength(int i) => Enhanced ?
            ScaledLength(i, active.config.OceanScale.Value) : SeaState.Wavelength(i);

        internal static double ScaledLength(int i, float scale) =>
            Wavelengths[i] * (.85 + OceanSky.Unit(scale));

        bool WindActive => windHistory != null && fieldTexture != null && config.OceanFftEnabled.Value;

        static float Spread(float heading, float[] original, int i)
        {
            if (!Enhanced) return heading + original[i];
            return active.WindActive ? active.windHistory.Heading[i] + Heading[i] * (i<7 ? .7f : 1f)
                : heading + Heading[i];
        }

        // Rain and clouds may change the appearance of the water but cannot
        // supply a second, unrelated wind speed to the wave spectrum.
        static float SurfaceWind(float speed,float cover,float rain) => Math.Max(0,speed);
        static float SurfaceFallback(float speed,float conditions) => Math.Max(0,speed);

        static float SeaEase(float speed, float target, float dt)
        {
            bool enhanced = Enhanced;
            if (enhanced && active.WindActive)
            {
                dt = StormWindStep(speed,target,dt,active.Boost);
            }
            return EaseWind(speed,target,dt,enhanced);
        }

        // Ramp up the visual sea state with the storm. Keep the original
        // decay and never write to the simulation wind.
        internal static float StormWindStep(float speed,float target,float dt,float boost) =>
            target>speed ? dt*(1f+.75f*boost) : dt;

        // The core uses 45 seconds for growth and 90 for decay.
        internal static float EaseWind(float speed, float target, float dt, bool enhanced) =>
            SeaState.Ease(speed, target, enhanced && target > speed ? dt * 1.5f : dt);

        static void Amplitudes(float speed, float[] a)
        {
            SeaState.Amplitudes(speed, a);
            if (!Enhanced) return;
            ShapeWaves(a, active.config.OceanRipples.Value);
            if (active.WindActive)
            {
                active.UpdateStorm();
                BalanceSpectrum(a,active.FieldGain(speed),active.Boost);
                for (int i=0; i<16; i++) a[i] *= active.windHistory.Weight[i];
            }
        }

        internal static void BalanceSpectrum(float[] a,float gain,float boost)
        {
            // Keep the calm-sea budget for the unboosted spectrum. Storm
            // energy is added afterwards, before the core's steepness guard.
            for (int i=7; i<16; i++) a[i] *= 1f - .82f * Math.Min(1f,(i-6)*.25f);
            float hs = SeaState.SignificantHeight(a);
            float baseFftHs = 4f * .42f * gain / (1f+boost);
            float allowed = MathF.Sqrt(Math.Max(0f,4.5f*4.5f - baseFftHs*baseFftHs));
            float scale = hs > allowed ? allowed/hs : 1f;
            for (int i=0; i<16; i++)
                a[i] *= scale * (1f + boost * (i<7 ? .15f : .055f));
        }

        internal static void ShapeWaves(float[] a, float ripples)
        {
            // Leave a little mid-period energy in calm weather. Keep the same
            // significant-height ceiling and the core's combined steepness guard.
            float fine = OceanSky.Unit(ripples);
            for (int i = 0; i < 16; i++)
            {
                float band = i < 7 ? 1.44f : 1.2f + (.84f*fine - 1.2f) * ((i - 7) / 8f);
                float floor = i >= 7 && i <= 12 ? .042f - .004f * (i - 7) : 0f;
                a[i] = Math.Max(a[i] * band, floor);
            }
            float height = SeaState.SignificantHeight(a);
            if (height > 4.5f)
                for (int i = 0; i < 16; i++) a[i] *= 4.5f / height;
        }

        internal static float FoamCoverage(float baseline, float rain, float strength)
        {
            float wet = OceanSky.Unit(rain);
            float coverage = .008f + .038f * wet + 1.32f * baseline;
            return Math.Min(.22f, coverage * OceanSky.Unit(strength) / .55f);
        }

        internal static float StormFoam(float foam, float boost, float strength) =>
            Math.Min(.34f, foam + .065f * boost * OceanSky.Unit(strength));

        internal static float WindFoam(float foam, float boost, float strength, float gust) =>
            StormFoam(foam,boost,strength) * (.78f+.22f*gust);

        void ApplyCrests(ref Vector4 waves, ref Vector4 mirror, float rain, float light, float height)
        {
            var wind = water.GetVector(windId);
            wind.z *= OceanSky.Unit(config.OceanRipples.Value);
            // The existing world-space gust texture varies ripple strength
            // across the water. Let it break up the otherwise uniform surface.
            float gust = WindActive ? windHistory.Gust : 0f;
            wind.w = WindActive ? .56f + .44f*gust : .82f;
            water.SetVector(windId, wind);
            float foam = FoamCoverage(waves.w, rain, config.OceanFoam.Value);
            if (WindActive)
                foam = WindFoam(foam, Boost, config.OceanFoam.Value, gust);
            // Reduce bright whitecap coverage without changing wave displacement.
            foam *= (.32f+.68f*light) * (1f-.55f*AerialFade(height));
            waves.y = SeaState.WhitecapSigma(foam * .2f);
            waves.z = SeaState.WhitecapSigma(foam);
            waves.w = foam;
            mirror.x = WindActive ? CrestStrength(foam,height) : Math.Max(mirror.x, foam * 2f);
            mirror.x *= .27f+.73f*light;
        }
    }
}

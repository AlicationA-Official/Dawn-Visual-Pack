using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using NuclearOption.Effects.VolumetricClouds;
using BoscaliSummer.Features.Weather.Domain;

namespace DawnVisualPack
{
    internal sealed partial class CloudRenderer
    {
        bool opticsReady, profileReady;
        float illumination, relief;
        MethodInfo ensureProfile;
        VolumetricCloudGenerationSettings generation;
        bool regionsReady;
        uint regionSeed;
        float regionHalfX, regionHalfZ;
        readonly Vector3[] drySpots = new Vector3[8];

        void InstallOptics(Type feature)
        {
            var pass = AccessTools.Inner(feature, "CloudPass");
            var shape = typeof(VolumetricCloudGenerationSettings);
            void Hook(Type type, string name, string transform)
            {
                var method = AccessTools.DeclaredMethod(type, name);
                if (method == null || method.IsStatic) throw new MissingMethodException(name);
                hooks.Patch(method, transpiler: new HarmonyMethod(typeof(CloudRenderer), transform));
            }
            try
            {
                Hook(pass, "SetFrameData", nameof(AdjustLight));
                Hook(pass, "PrepareRaymarchProperties", nameof(AdjustLight));
                opticsReady = true;
                log.LogInfo("原版云光照已接入直射光、环境光和多次散射。");
            }
            catch (Exception e) { log.LogWarning("保留原版云光照。" + e.Message); }
            try
            {
                ensureProfile = AccessTools.DeclaredMethod(shape, "EnsureLookupData");
                foreach (var name in new[] { "Apply", "ApplyCompute", "ApplyParentCloudCompute", "ApplyShadowCompute", "EnsureLookupData" })
                    Hook(shape, name, nameof(AdjustShape));
                profileReady = true;
                log.LogInfo("云层轮廓已接入颜色、深度、雾霭与云影。");
            }
            catch (Exception e) { log.LogWarning("保留原版云轮廓。" + e.Message); }
        }

        void UpdateOptics(SkyFrame sample)
        {
            var sun = sample.Level.sun;
            float elevation = sun != null && sun.isActiveAndEnabled ? -sun.transform.forward.y : -1f;
            illumination = opticsReady ? config.CloudLighting.Value *
                Mathf.SmoothStep(0, 1, (elevation + .065f) / .38f) : 0;
            if (!profileReady) return;
            var next = sample.Level.volumetricCloudSettings.generation;
            float value = config.CloudRelief.Value;
            if (generation == next && relief == value) return;
            if (generation != next) RestoreProfile();
            if (next == null || (generation == null && value == 0)) return;
            generation = next;
            relief = value;
            try { ensureProfile.Invoke(generation, null); }
            catch (Exception e)
            {
                profileReady = false;
                RestoreProfile();
                log.LogWarning("垂直轮廓更新失败，恢复原版。" + e.GetBaseException().Message);
            }
        }

        void RestoreProfile()
        {
            var old = generation;
            generation = null;
            float previous = relief;
            relief = 0;
            // The existing Render Graph handle points to this same runtime LUT.
            // Re-evaluate the untouched native curves once to release our changes.
            if (old == null || previous == 0) return;
            try { ensureProfile.Invoke(old, null); }
            catch (Exception e) { log.LogWarning("云层轮廓恢复失败。" + e.GetBaseException().Message); }
        }

        void ReleaseOptics()
        {
            illumination = 0;
            regionsReady = false;
            RestoreProfile();
        }

        enum LightParam { sunLightMultiplier, lightDistance, phaseForwardAnisotropy,
            phaseBackwardAnisotropy, phaseBackwardWeight, multipleScatteringExtinctionScale }

        internal static IEnumerable<CodeInstruction> AdjustLight(IEnumerable<CodeInstruction> instructions)
        {
            int mask = 0;
            foreach (var op in instructions)
            {
                yield return op;
                if (op.opcode != OpCodes.Ldfld || !(op.operand is FieldInfo f)) continue;
                if (f.DeclaringType == typeof(VolumetricCloudSettings) &&
                    Enum.TryParse(f.Name, out LightParam id) && f.FieldType == typeof(float))
                {
                    yield return new CodeInstruction(OpCodes.Ldc_I4, (int)id);
                    yield return Invoke(nameof(LightRead));
                    mask |= 1 << (int)id;
                }
                if (f.Name == "cloudAmbientColor" && f.FieldType == typeof(Color))
                {
                    yield return Invoke(nameof(AmbientRead));
                    mask |= 64;
                }
            }
            if (mask != 1 && mask != 126) throw new InvalidOperationException("Cloud lighting layout " + mask);
        }

        static float LightRead(float value, LightParam id) =>
            ScaleLight(value, (int)id, active?.illumination ?? 0f);

        internal static float ScaleLight(float v, int id, float amount)
        {
            if (amount <= 0) return v;
            return (LightParam)id switch {
                LightParam.sunLightMultiplier => v * (1f - .20f * amount),
                LightParam.lightDistance => v * (1f + .21f * amount),
                LightParam.phaseForwardAnisotropy => v * (1f - .065f * amount),
                LightParam.phaseBackwardAnisotropy => v * (1f - .09f * amount),
                LightParam.phaseBackwardWeight => v * (1f - .13f * amount),
                LightParam.multipleScatteringExtinctionScale => Math.Min(1f, v * (1f + .35f * amount)),
                _ => v
            };
        }

        static Color AmbientRead(Color c)
        {
            float w = active?.illumination ?? 0;
            c.r *= 1f - .25f * w;
            c.g *= 1f - .20f * w;
            c.b *= 1f - .12f * w;
            return AtmosphereRenderer.TintCloud(c);
        }

        enum ShapeParam { baseHorizontalPeriod, baseVerticalPeriod, erosionStrength,
            erosionWarpStrength, shallowProfile, developedProfile, erosionProfile }

        internal static IEnumerable<CodeInstruction> AdjustShape(IEnumerable<CodeInstruction> instructions,
            MethodBase __originalMethod)
        {
            int mask = 0;
            int curve = -1;
            foreach (var op in instructions)
            {
                yield return op;
                int index;
                if (op.opcode == OpCodes.Ldfld && op.operand is FieldInfo f &&
                    f.DeclaringType == typeof(VolumetricCloudGenerationSettings) &&
                    Enum.TryParse(f.Name, out ShapeParam id))
                {
                    if (f.FieldType == typeof(AnimationCurve)) { curve = (int)id; continue; }
                    if (f.FieldType != typeof(float)) continue;
                    index = (int)id;
                }
                else if (curve >= 0 && op.operand is MethodInfo eval && eval.DeclaringType == typeof(AnimationCurve)
                    && eval.Name == "Evaluate")
                {
                    index = curve;
                    curve = -1;
                }
                else continue;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Ldc_I4, index);
                yield return Invoke(nameof(ShapeRead));
                mask |= 1 << index;
            }
            int required = __originalMethod.Name switch {
                "Apply" => 15, "ApplyCompute" => 12, "EnsureLookupData" => 112, _ => 3
            };
            if (mask != required) throw new InvalidOperationException("Cloud profile layout " + __originalMethod.Name);
        }

        static float ShapeRead(float v, VolumetricCloudGenerationSettings source, int id)
        {
            var o = active;
            return o == null || !o.profileReady || o.generation != source ? v : ScaleProfile(v, id, o.relief);
        }

        // Fixed spatial scales keep noise anchored as weather evolves. The
        // native blend of shallow and developed profiles still follows cover.
        internal static float ScaleProfile(float v, int id, float amount)
        {
            float shoulder = v * (1f - v) * amount;
            return (ShapeParam)id switch {
                ShapeParam.baseHorizontalPeriod => v * (1f + .085f * amount),
                ShapeParam.baseVerticalPeriod => v * (1f + .23f * amount),
                ShapeParam.erosionStrength => v * (1f + .19f * amount),
                ShapeParam.erosionWarpStrength => v * (1f + .14f * amount),
                ShapeParam.shallowProfile => v + .15f * shoulder,
                ShapeParam.developedProfile => v + .56f * shoulder,
                ShapeParam.erosionProfile => v + .24f * shoulder,
                _ => v
            };
        }

        static Vector3 FindBreak(uint seed, int q, float halfX, float halfZ)
        {
            Vector3 best = new Vector3(0, float.NegativeInfinity, 0);
            bool outer = q >= 4;
            for (int i = 0; i < 5; i++)
            for (int j = 0; j < 5; j++)
            {
                if (outer && i < 3 && j < 3) continue;
                float x = halfX * ((q & 1) == 0 ? -1 : 1) * (outer ? .18f + .17f*i : .10f + .08f*i);
                float z = halfZ * ((q & 2) == 0 ? -1 : 1) * (outer ? .18f + .17f*j : .10f + .08f*j);
                float dryness = -WeatherRounds.SpatialAnomaly(seed, x, z);
                if (dryness > best.y) best = new Vector3(x, dryness, z);
            }
            return best;
        }

        // Split each quadrant into an inner and outer region. Search the
        // static field even when fixed weather suppresses local rain variation.
        void RegionalOpenings(WeatherField field, WeatherKey key)
        {
            float weight = config.RegionalClouds.Value;
            bool automatic = WeatherRounds.Applies(key);
            if ((!automatic && !WeatherProfiles.Fixed(key)) || weight <= 0 || field.HalfX <= 0 || field.HalfZ <= 0) return;
            float cover = frame.Signal.Cover;
            if (cover <= 0 || cover >= .88f) return;
            var round = automatic ? new WeatherRounds(key, field.Time) : default;
            if (!regionsReady || regionSeed != key.Seed || regionHalfX != field.HalfX || regionHalfZ != field.HalfZ)
            {
                regionSeed = key.Seed;
                regionHalfX = field.HalfX;
                regionHalfZ = field.HalfZ;
                uint seed = WeatherRounds.RegionSeed(key.Seed);
                for (int q = 0; q < drySpots.Length; q++)
                {
                    drySpots[q] = FindBreak(seed, q, field.HalfX, field.HalfZ);
                }
                regionsReady = true;
            }
            float span = Math.Min(field.HalfX, field.HalfZ);
            float broad = WeatherRounds.GapScale(cover) * Math.Min(42000f, span * .50f);
            float small = Math.Min(10500f, span * .24f) * Math.Clamp((.88f - cover) / .1f, 0f, 1f);
            foreach (var point in drySpots)
            {
                float local = automatic ? round.GapLocal(point.y) : 0f;
                float strength = automatic ? WeatherRounds.OpeningStrength(point.y, local, cover) : 0f;
                float scale = WeatherRounds.GapFade(local) * Math.Clamp(.85f + point.y * 2f, .60f, 1.15f);
                float radius = weight * Math.Max(strength * small, scale * broad);
                if (radius > 30f) Gap(point.x, point.z, radius, true);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using BepInEx.Logging;
using NuclearOption.Effects.VolumetricClouds;
using UnityEngine;
using BoscaliSummer.Features.Weather.Domain;
using BoscaliSummer.Features.Weather.Runtime;
using Quality = NuclearOption.Effects.VolumetricClouds.VolumetricCloudQualitySettings;

namespace DawnVisualPack
{
    internal sealed partial class CloudRenderer : IDisposable
    {
        static CloudRenderer active;
        readonly Harmony hooks = new Harmony(VisualPackPlugin.Guid + ".clouds");
        readonly VolumetricCloudWeatherSettings scratch = new VolumetricCloudWeatherSettings();
        ManualLogSource log;
        PluginConfig config;
        SkyFrame frame;
        bool loggedShape;

        internal void Install(ManualLogSource logger, PluginConfig settings)
        {
            log = logger;
            config = settings;
            active = this;
            HarmonyMethod Hook(string name) => new HarmonyMethod(typeof(CloudRenderer), name);
            try
            {
                hooks.Patch(AccessTools.Method(typeof(VolumetricCloudSettings), "GetWeather", new[] { typeof(float) }),
                    prefix: Hook(nameof(BeforeWeather)), postfix: Hook(nameof(AfterWeather)));
                log.LogInfo("原版体积云形态接口已接入，等待任务天气。");
            }
            catch (Exception e) { log.LogWarning("未接入云形接口，保留游戏按天气值插值的云层。" + e); }
            var feature = typeof(VolumetricCloudFeature);
            InstallOptics(feature);
            InstallCloudViewport(feature);
            InstallCloudPerformance(feature);
            try
            {
                if (qualityField?.FieldType != typeof(Quality)) throw new MissingFieldException("qualitySettings");
                hooks.Patch(AccessTools.Method(feature, "ResolveQualitySettings"),
                    transpiler: new HarmonyMethod(typeof(CloudRenderer), nameof(SelectQuality)));
            }
            catch (Exception e) { log.LogWarning("保留原版云深度采样。" + e); }
            try
            {
                hooks.Patch(AccessTools.Method(feature, "SelectNearestDisruptions"),
                    postfix: new HarmonyMethod(typeof(CloudRenderer), nameof(ShapeOpenings)));
            }
            catch (Exception e) { log.LogWarning("原版云层空间形态接口未接入。" + e); }
        }

        internal void Apply(SkyFrame sample, WeatherManager manager, WeatherKey key, bool changed)
        {
            UpdatePerformance(sample, changed);
            frame = sample;
            UpdateOptics(sample);
            if (changed) loggedGaps = false;
            UpdateStructures(manager, key);
        }

        internal void ReportShape() => loggedShape = false;

        internal void Reset()
        {
            ReleaseOptics();
            frame = default;
            ResetPerformance();
            loggedShape = false;
            ClearStructures();
            ReleaseQuality();
        }

        public void Dispose()
        {
            if (active != this) return;
            active = null;
            try { hooks.UnpatchSelf(); }
            finally { Reset(); }
        }

        static void BeforeWeather(VolumetricCloudSettings __instance, ref float __0, out bool __state)
        {
            var owner = active;
            __state = owner != null && owner.frame.IsCurrent && owner.frame.Level.volumetricCloudSettings == __instance;
            if (__state) __0 = owner.frame.Signal.Cover;
        }

        static void AfterWeather(bool __state, ref VolumetricCloudWeatherState __result)
        {
            var owner = active;
            if (!__state || owner == null) return;
            __result = owner.frame.Signal.Shape(__result, owner.scratch);
            if (owner.loggedShape) return;
            owner.loggedShape = true;
            owner.log.LogInfo($"原版云形已响应拂晓天气，底层覆盖 {__result.baseCoverage:F2}，高耸云覆盖 {__result.tallCoverage:F2}，厚度 {__result.thickness:F0} 米，密度 {__result.densityMultiplier:F2}。");
        }

        // Only the explicit compatibility mode needs to turn off native depth and haze.
        // The precision modes adjust dimensions during graph recording, never the shared preset.
        sealed class Preset
        {
            internal Quality source, adjusted;
        }
        readonly Dictionary<VolumetricCloudFeature, Preset> presets = new Dictionary<VolumetricCloudFeature, Preset>();
        readonly FieldInfo qualityField = AccessTools.Field(typeof(VolumetricCloudFeature), "qualitySettings");
        bool qualityFailed;

        internal static IEnumerable<CodeInstruction> SelectQuality(IEnumerable<CodeInstruction> instructions)
        {
            int matches = 0;
            foreach (var instruction in instructions)
            {
                yield return instruction;
                if (instruction.opcode != OpCodes.Ldelem_Ref) continue;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Call, typeof(CloudRenderer).GetMethod(nameof(ForView),
                    BindingFlags.Static | BindingFlags.NonPublic));
                matches++;
            }
            if (matches != 1) throw new InvalidOperationException("Unknown cloud quality selector");
        }

        static Quality ForView(Quality original, VolumetricCloudFeature feature)
        {
            var owner = active;
            if (owner == null || owner.qualityFailed || !owner.frame.IsCurrent || original == null ||
                feature == null || owner.config.CloudEdges.Value != CloudEdgeMode.兼容) return original;
            try
            {
                if (!owner.presets.TryGetValue(feature, out Preset entry))
                    owner.presets.Add(feature, entry = new Preset());
                if (entry.source == original && entry.adjusted != null) return entry.adjusted;
                var copy = UnityEngine.Object.Instantiate(original);
                copy.hideFlags = HideFlags.HideAndDontSave;
                copy.enableCloudDepth = copy.enableWeatherHaze = false;
                if (entry.adjusted != null) UnityEngine.Object.Destroy(entry.adjusted);
                entry.source = original;
                entry.adjusted = copy;
                owner.log.LogInfo($"原版云海交界兼容模式，{original.name} 已关闭云深度与局部雾霭。");
                return copy;
            }
            catch (Exception e)
            {
                owner.qualityFailed = true;
                owner.log.LogWarning("调整云深度失败，回退原版。" + e);
                return original;
            }
        }

        void ReleaseQuality()
        {
            foreach (var pair in presets)
            {
                var p = pair.Value;
                if (p.adjusted == null) continue;
                if (pair.Key != null && ReferenceEquals(qualityField.GetValue(pair.Key), p.adjusted))
                    qualityField.SetValue(pair.Key, p.source);
                UnityEngine.Object.Destroy(p.adjusted);
            }
            presets.Clear();
        }

        // Only use spare slots in the renderer's local density mask. No
        // simulation entities or lights are created, and real effects win.
        struct Opening
        {
            internal float x, z, radius;
            internal bool regional;
        }
        readonly Opening[] gaps = new Opening[8];
        int gapCount;
        bool loggedGaps;
        void ClearStructures() { gapCount = 0; loggedGaps = false; }
        void Gap(float x, float z, float radius, bool regional = false)
        {
            if (gapCount < gaps.Length) gaps[gapCount++] = new Opening { x = x, z = z, radius = radius, regional = regional };
        }

        void UpdateStructures(WeatherManager manager, WeatherKey key)
        {
            gapCount = 0;
            if (!manager.IsManualOverride || WeatherProfiles.Fixed(key))
            {
                RegionalOpenings(manager.Field, key);
                return;
            }
            var field = manager.Field;
            for (int i = 0; i < field.SuperstructureCount; i++)
            {
                var cell = field.SuperstructureAt(i);
                if (key.Sets == WeatherProfiles.Eye && cell.Set == WeatherProfiles.Eye)
                {
                    Gap(cell.X, cell.Z, cell.Size);
                    return;
                }
                if (key.Sets == WeatherProfiles.Wave && cell.Set == WeatherProfiles.Wave)
                {
                    // Expose elongated islands along the wind by clearing
                    // adjacent strips on either side of the wave group.
                    float dx = MathF.Sin(cell.Heading), dz = MathF.Cos(cell.Heading);
                    float r = cell.Size * 0.82f;
                    for (int s = -1; s <= 1; s += 2)
                    for (int j = -1; j <= 1; j += 2)
                        Gap(cell.X + (s * dx * 1.55f + j * dz * 0.65f) * r,
                            cell.Z + (s * dz * 1.55f - j * dx * 0.65f) * r, r);
                    return;
                }
                if (key.Sets == WeatherProfiles.Squall && cell.Set == 1)
                {
                    float nx = MathF.Sin(cell.Heading), nz = MathF.Cos(cell.Heading);
                    float r = cell.Extent * 0.63f;
                    for (int j = -1; j <= 1; j++)
                        Gap(cell.X + r * (nx * 1.7f + j * nz), cell.Z + r * (nz * 1.7f - j * nx), r);
                    return;
                }
            }
        }

        static void ShapeOpenings(Vector3 __2, float __3, Vector4[] __4, Vector4[] __5,
            float[] __6, ref int __result)
        {
            var owner = active;
            if (owner == null || owner.gapCount == 0 || !owner.frame.IsCurrent || __result < 0 ||
                __4 == null || __5 == null || __6 == null || __3 <= 0f) return;
            int capacity = Math.Min(8, Math.Min(__4.Length, Math.Min(__5.Length, __6.Length)));
            int start = __result;
            for (int i = 0; i < owner.gapCount && __result < capacity; i++)
            {
                var gap = owner.gaps[i];
                Vector3 offset = new GlobalPosition(gap.x, 0, gap.z).ToLocalPosition() - __2;
                float radius = gap.regional ? gap.radius : MathF.Sqrt(gap.radius * gap.radius + 0.25f * __3 * __3);
                // A stationary point on the native radius curve. Compensate
                // for the map's inner clearing fraction and keep all four
                // parameters finite even on a different weather asset.
                float front = radius / Math.Clamp(owner.frame.Level.volumetricCloudSettings.scarRatio, 0.45f, 1f);
                __4[__result] = new Vector4(offset.x, 0.5f * __3, offset.z, front);
                __5[__result] = new Vector4(front * 0.5f, front, front * 0.5f, 1f);
                __6[__result] = offset.sqrMagnitude;
                __result++;
            }
            if (start != __result && !owner.loggedGaps)
            {
                owner.loggedGaps = true;
                owner.log.LogInfo($"已向原版云层提交 {__result - start} 处局部云隙。");
            }
        }
    }
}

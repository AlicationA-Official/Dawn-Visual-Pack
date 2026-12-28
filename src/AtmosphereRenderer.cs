using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Logging;
using BoscaliSummer.Features.Weather.Visuals;
using DawnVisualPack.Unity6;
using HarmonyLib;
using NuclearOption.Effects.VolumetricClouds;
using UnityEngine;

namespace DawnVisualPack
{
    // Keep the native sky and rain transitions on one input. No writes to network conditions.
    internal sealed class AtmosphereRenderer : IDisposable
    {
        static AtmosphereRenderer active;
        readonly Harmony hooks = new Harmony(VisualPackPlugin.Guid + ".atmosphere");
        PluginConfig config;
        SkyFrame frame;
        AirScattering air;
        bool connected, ready, hazeReady;
        float localVisibility;
        ShaftLight savedLight;
        Func<float, float, float> savedScalar;
        Func<Color, Color, Color, Color> savedColour;

        internal void Install(ManualLogSource log, PluginConfig settings)
        {
            config = settings;
            savedLight = ShaftLight.Current;
            savedScalar = RainAtmosphere.Slot.Blend;
            savedColour = RainAtmosphere.ColorSlot.Blend;
            active = this;
            RainAtmosphere.Slot.Blend = RainLightTransition.BlendScalar;
            RainAtmosphere.ColorSlot.Blend = RainLightTransition.BlendColour;
            try
            {
                hooks.Patch(AccessTools.Method(typeof(LevelInfo), "ApplyVolumetricWeatherAtmosphere"),
                    transpiler: new HarmonyMethod(typeof(AtmosphereRenderer), nameof(SkyMaterial)));
                hooks.Patch(AccessTools.Method(typeof(LevelInfo), "ApplyVolumetricWeatherAtmosphere"),
                    transpiler: new HarmonyMethod(typeof(AtmosphereRenderer), nameof(ScatterMaterial)));
                connected = true;
                log.LogInfo("天空散射与远景空气透视已接入原版大气。");
            }
            catch (Exception e) { log.LogWarning("原版天空材质保留任务值。" + e); }
            if (!connected) return;
            try
            {
                hooks.Patch(AccessTools.Method(typeof(LevelInfo), "UpdateVolumetricTimeOfDayLighting"),
                    transpiler: new HarmonyMethod(typeof(AtmosphereRenderer), nameof(SunEmission)));
                log.LogInfo("高空太阳光晕已接入太阳圆盘材质。");
            }
            catch (Exception e) { log.LogWarning("太阳圆盘沿用原版亮度。" + e.Message); }
            try
            {
                var pass = AccessTools.Inner(typeof(VolumetricCloudFeature), "CloudPass");
                foreach (var name in new[] { "SetFrameData", "get_WeatherHazeDensity" })
                    hooks.Patch(AccessTools.DeclaredMethod(pass, name),
                        transpiler: new HarmonyMethod(typeof(AtmosphereRenderer), nameof(CloudHaze)));
                hazeReady = true;
            }
            catch (Exception e) { log.LogWarning("云层雾霭沿用原版颜色和密度。" + e.Message); }
        }

        internal void Apply(SkyFrame sample)
        {
            frame = sample;
            var signal = frame.Signal;
            bool previous = ready;
            ready = false;
            if (connected && sample.IsCurrent)
            {
                var level = sample.Level;
                var sun = level.sun;
                var cameras = CameraStateManager.i;
                var camera = cameras ? cameras.mainCamera : null;
                float altitude = camera && Datum.origin != null ? camera.transform.position.y - Datum.LocalSeaY : 0f;
                float visibility = BoscaliSummer.Features.Weather.Runtime.WeatherManager.Live.LocalWeather.VisibilityKm;
                if (!float.IsFinite(visibility)) visibility = 42f;
                localVisibility = previous ? Mathf.MoveTowards(localVisibility, visibility, 4f * Time.deltaTime) : visibility;
                air = new AirScattering(altitude, sun && sun.isActiveAndEnabled ? -sun.transform.forward.y : -1f,
                    signal.Cover, signal.Rain, signal.Fog, localVisibility,
                    config.SkyScattering.Value, config.DistanceHaze.Value);
                ready = true;
            }
            var shafts = ShaftLight.Tune(config.ShaftStrength.Value, config.ShaftReach.Value,
                config.ShaftSoftness.Value, config.ShaftOcclusion.Value, frame.Level != null,
                signal.Cover, signal.Rain, signal.Fog);
            if (ready)
            {
                shafts.Strength *= air.ShaftGain;
                shafts.Glow *= air.ShaftGain;
            }
            ShaftLight.Current = shafts;
        }

        static float VisualCover(float original, LevelInfo level)
        {
            var owner = active;
            return owner != null && owner.frame.IsCurrent && owner.frame.Level == level
                ? owner.frame.Signal.Cover : original;
        }

        static bool Live => active != null && active.ready && active.frame.IsCurrent;
        internal static Color TintCloud(Color c) => Live ? AirScattering.Tint(c, active.air.Cloud) : c;
        internal static Color TintZenith(Color c) => Live ? AirScattering.Tint(c, active.air.Zenith) : c;
        internal static Color TintSun(Color c) => Live ? AirScattering.Tint(c, active.air.Sun) : c;
        internal static Color TintHorizon(Color c) => Live ? AirScattering.Tint(c, active.air.Horizon) : c;
        static float Scatter(float v) => Live ? v * active.air.SkyGain : v;
        static float SkyAmbient(float v) => Live ? v * active.air.SkyAmbient : v;
        static Color SkySun(Color c)
        {
            if (!Live) return c;
            var colour = AirScattering.Tint(c, active.air.Sun);
            float gain = active.air.SolarGain;
            return new Color(colour.r*gain,colour.g*gain,colour.b*gain,c.a);
        }
        static float Density(float v) => Live ? v * active.air.FogGain : v;

        static Color Disc(Color c) => Live ? AirScattering.Disc(c, active.air.DiscCompression) : c;

        internal static IEnumerable<CodeInstruction> SunEmission(IEnumerable<CodeInstruction> instructions)
        {
            int matches = 0;
            bool sun = false, emission = false;
            var setter = typeof(Material).GetMethod("SetColor", new[] { typeof(int), typeof(Color) });
            foreach (var op in instructions)
            {
                if (op.opcode == OpCodes.Ldfld && op.operand is FieldInfo mat && mat.FieldType == typeof(Material))
                {
                    sun = mat.DeclaringType == typeof(LevelInfo) && mat.Name == "sunMat";
                    emission = false;
                }
                if (op.opcode == OpCodes.Ldsfld && op.operand is FieldInfo id && id.FieldType == typeof(int))
                    emission = id.DeclaringType == typeof(LevelInfo) && id.Name == "id_EmissionColor";
                if (op.operand is MethodInfo method && method == setter)
                {
                    if (sun && emission)
                    {
                        var call = new CodeInstruction(OpCodes.Call, typeof(AtmosphereRenderer).GetMethod(
                            nameof(Disc), BindingFlags.NonPublic | BindingFlags.Static));
                        call.labels.AddRange(op.labels);
                        op.labels.Clear();
                        yield return call;
                        matches++;
                    }
                    sun = emission = false;
                }
                yield return op;
            }
            if (matches != 1) throw new InvalidOperationException("Sun emission writes " + matches);
        }

        // Cloud depth and colour share their own haze medium, separate from RenderSettings.
        static Color HazeColour(Color c) => active?.hazeReady == true ? TintHorizon(c) : c;
        static float HazeDensity(float v) => active?.hazeReady == true ? Density(v) : v;

        internal static IEnumerable<CodeInstruction> CloudHaze(IEnumerable<CodeInstruction> instructions)
        {
            int matches = 0;
            foreach (var op in instructions)
            {
                yield return op;
                string filter;
                if (op.operand is MethodInfo m && m.DeclaringType == typeof(LevelInfo) &&
                    m.Name == "GetVolumetricHazeColor" && m.ReturnType == typeof(Color))
                    filter = nameof(HazeColour);
                else if (op.opcode == OpCodes.Ldfld && op.operand is FieldInfo f &&
                    f.DeclaringType == typeof(VolumetricCloudSettings) && f.Name == "weatherHazeExtinction" &&
                    f.FieldType == typeof(float))
                    filter = nameof(HazeDensity);
                else continue;
                yield return new CodeInstruction(OpCodes.Call, typeof(AtmosphereRenderer).GetMethod(filter,
                    BindingFlags.Static | BindingFlags.NonPublic));
                matches++;
            }
            if (matches != 1) throw new InvalidOperationException("Cloud haze inputs " + matches);
        }

        // Transform the native values immediately before their setters. Never
        // feed last frame's tinted material back into the next frame.
        internal static IEnumerable<CodeInstruction> ScatterMaterial(IEnumerable<CodeInstruction> instructions)
        {
            string property = null;
            int mask = 0;
            foreach (var op in instructions)
            {
                if (op.opcode == OpCodes.Ldsfld && op.operand is FieldInfo f && f.DeclaringType == typeof(LevelInfo))
                    property = f.Name;
                if (op.operand is MethodInfo m)
                {
                    string filter = null;
                    if (m.DeclaringType == typeof(Material) && (m.Name == "SetFloat" || m.Name == "SetColor"))
                    {
                        if (property == "id_ScatterIntensity" && m.Name == "SetFloat") { filter = nameof(Scatter); mask |= 1; }
                        if (property == "id_SunColor" && m.Name == "SetColor") { filter = nameof(SkySun); mask |= 2; }
                        if (property == "id_AmbientIntensity" && m.Name == "SetFloat") { filter = nameof(SkyAmbient); mask |= 32; }
                        if (property == "id_FogColor" && m.Name == "SetColor") { filter = nameof(TintHorizon); mask |= 4; }
                        property = null;
                    }
                    if (m.DeclaringType == typeof(RenderSettings))
                    {
                        if (m.Name == "set_fogDensity") { filter = nameof(Density); mask |= 8; }
                        if (m.Name == "set_fogColor") { filter = nameof(TintHorizon); mask |= 16; }
                    }
                    if (filter != null)
                    {
                        var call = new CodeInstruction(OpCodes.Call, typeof(AtmosphereRenderer).GetMethod(filter,
                            BindingFlags.Static | BindingFlags.NonPublic));
                        call.labels.AddRange(op.labels);
                        op.labels.Clear();
                        yield return call;
                    }
                }
                yield return op;
            }
            if (mask != 63) throw new InvalidOperationException("Atmosphere material layout " + mask);
        }

        internal static IEnumerable<CodeInstruction> SkyMaterial(IEnumerable<CodeInstruction> instructions)
        {
            int matches = 0;
            foreach (var instruction in instructions)
            {
                yield return instruction;
                if (instruction.opcode != OpCodes.Ldfld || !(instruction.operand is FieldInfo field) ||
                    field.DeclaringType != typeof(LevelInfo) || field.Name != "conditions") continue;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Call, typeof(AtmosphereRenderer).GetMethod(nameof(VisualCover),
                    BindingFlags.Static | BindingFlags.NonPublic));
                matches++;
            }
            if (matches != 1) throw new InvalidOperationException("Unknown atmosphere inputs");
        }

        public void Dispose()
        {
            if (active != this) return;
            active = null;
            frame = default;
            if (RainAtmosphere.Slot.Blend == RainLightTransition.BlendScalar)
                RainAtmosphere.Slot.Blend = savedScalar;
            if (RainAtmosphere.ColorSlot.Blend == RainLightTransition.BlendColour)
                RainAtmosphere.ColorSlot.Blend = savedColour;
            ShaftLight.Current = savedLight;
            hooks.UnpatchSelf();
        }
    }
}

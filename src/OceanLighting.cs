using System;
using BepInEx.Logging;
using BoscaliSummer.Features.Weather.Visuals;
using DawnVisualPack.Unity6;
using HarmonyLib;
using UnityEngine;

namespace DawnVisualPack
{
    // Only the wave material consumes this probe. Never change RenderSettings or
    // the main light, and never render a second camera into the temporal pipeline.
    internal sealed partial class OceanLighting : IDisposable
    {
        static OceanLighting active;
        readonly Harmony hooks = new Harmony(VisualPackPlugin.Guid + ".ocean");
        readonly PluginConfig config;
        readonly ManualLogSource log;
        readonly WeatherRendering rendering;
        readonly int sea = Shader.PropertyToID("_OceanSea"), reflection = Shader.PropertyToID("_OceanSea2");
        readonly int deep = Shader.PropertyToID("_OceanDeep"), shallow = Shader.PropertyToID("_OceanShallow");
        readonly int grazing = Shader.PropertyToID("_OceanDeepGrazing"), sky = Shader.PropertyToID("_OceanSky");
        readonly int shore = Shader.PropertyToID("_OceanShore"), foamTint = Shader.PropertyToID("_OceanFoamTint");
        readonly int scatter = Shader.PropertyToID("_OceanScatter");
        Material water;
        Cubemap cube;
        Color[] pixels, positiveY;
        OceanSky snapshot;
        Vector2 drift;
        int face;
        bool ready, failed;
        float next, lastSun;

        OceanLighting(PluginConfig settings, ManualLogSource logger, WeatherRendering renderer)
        {
            config = settings;
            log = logger;
            rendering = renderer;
        }

        internal static OceanLighting Install(PluginConfig config, ManualLogSource log, WeatherRendering rendering)
        {
            OceanLighting module = null;
            try
            {
                module = new OceanLighting(config, log, rendering);
                foreach (string method in new[] { "MoveAnchor", "Drive" })
                    module.hooks.Patch(AccessTools.Method(typeof(OceanDressing), method),
                        transpiler: new HarmonyMethod(typeof(OceanLighting), nameof(WaveCalls)));
                module.hooks.Patch(AccessTools.Method(typeof(OceanDressing), "Release"),
                    prefix: new HarmonyMethod(typeof(OceanLighting), nameof(OnRelease)));
                module.hooks.Patch(AccessTools.Method(typeof(OceanDressing), "Upload"),
                    prefix: new HarmonyMethod(typeof(OceanLighting), nameof(ReserveTrough)),
                    postfix: new HarmonyMethod(typeof(OceanLighting), nameof(AfterUpload)));
                active = module;
                log.LogInfo("海面光影已接入，等待海浪材质。");
                return module;
            }
            catch (Exception e)
            {
                module?.Dispose();
                log.LogWarning("海面光影未接入，保留原有海浪。" + e);
                return null;
            }
        }

        // Upload rewrites all scalar/vector inputs each frame, even while our
        // feature is disabled. Only the infrequently updated texture needs restoring.
        static void AfterUpload(LevelInfo __0, float __2, float __3, Material ___water, float ___seaWind, Vector4[] ___calm)
        {
            var owner = active;
            if (owner == null || owner.failed) return;
            try
            {
                if (___water == null || __0 == null || !owner.config.OceanLightingEnabled.Value)
                {
                    owner.Clear();
                    return;
                }
                owner.Apply(___water, __0, __2, __3, ___seaWind);
                if (owner.WindActive) owner.SoftenShelter(___calm);
            }
            catch (Exception e)
            {
                owner.failed = true;
                owner.Clear();
                owner.log.LogWarning("海面光影已回退至原有海浪。" + e);
            }
        }

        internal static float AerialFade(float height) => OceanSky.Smooth((height-350f)/2100f);

        // The surface can be overcast even when the camera is above the rain layer.
        internal static float SurfaceLight(float sunY, float power, float cover, float rain, float fog, float storm)
        {
            float day = OceanSky.Smooth((sunY+.08f)/.32f) * OceanSky.Smooth(power/.55f);
            float cloud = OceanSky.Smooth((cover-.48f)/.50f);
            float obscured = Math.Max(.86f*cloud, Math.Max(.82f*OceanSky.Unit(fog),
                Math.Max(OceanSky.Unit(storm), OceanSky.Smooth(rain))));
            return day * (1f-obscured);
        }

        internal static float ReflectionScale(float light, float height) =>
            light + (1f-light)*(.14f-.06f*AerialFade(height));

        // The original pixel program blends the seabed through shore.w. The
        // vertex program also uses this opacity to fade its shallow-water input.
        internal static float ShoreOpacity(float light, float height) =>
            1f - .53f * OceanSky.Smooth(light/.68f) * (1f-OceanSky.Smooth((height-250f)/850f));

        internal static float CrestStrength(float coverage, float height) =>
            Math.Min(.48f,1.55f*OceanSky.Unit(coverage)) * (1f-.65f*AerialFade(height));

        internal static float Roughness(float original, float slider, float height)
        {
            float altitude = OceanSky.Unit(height / 6500f);
            float scaled = original * (.65f + .95f * OceanSky.Unit(slider));
            return Math.Clamp(scaled + .038f * altitude, .024f, .2f);
        }

        internal static Color Tint(Color source, float strength, float storm, bool coast)
        {
            float amount = OceanSky.Unit(strength) * (1f - .75f * OceanSky.Unit(storm));
            // The shallow colour's alpha carries turbidity, not opacity.
            return new Color(source.r * (1f + .14f * amount),
                source.g * (1f + (coast ? .24f : .15f) * amount),
                source.b * (1f + (coast ? .02f : .12f) * amount), source.a);
        }

        void Apply(Material material, LevelInfo level, float cover, float rain, float seaWind)
        {
            if (water != material) { Clear(); water = material; }
            var waves = water.GetVector(sea);
            var mirror = water.GetVector(reflection);
            if (!(waves.x > 0f) || !water.HasProperty(sky))
                throw new InvalidOperationException("海面材质参数与当前版本不匹配。");
            var cameras = CameraStateManager.i;
            var camera = cameras == null ? null : cameras.mainCamera;
            float height = camera != null && Datum.origin != null ? camera.transform.position.y - Datum.LocalSeaY : 0f;
            CloudSignal signal = default;
            if (rendering != null && rendering.TryGetSky(level, out signal))
            {
                cover = signal.Cover;
                rain = signal.Rain;
            }
            var sun = level.sun;
            bool lit = sun != null && sun.isActiveAndEnabled;
            float light = SurfaceLight(lit ? -sun.transform.forward.y : -1f, lit ? sun.intensity : 0f,
                cover, rain, signal.Fog, WindActive ? storm : 0f);
            waves.x = Math.Min(.2f, Roughness(waves.x, config.OceanRoughness.Value, height) + .052f*(1f-light));
            float gain = OceanSky.Unit(config.OceanReflection.Value);
            if (config.OceanSkyEnabled.Value && gain > 0)
            {
                var wind = level.windVelocity;
                float dt = Math.Clamp(Time.deltaTime, 0f, .25f);
                drift.x = (drift.x + wind.x * dt * .001f) % 64f;
                drift.y = (drift.y + wind.z * dt * .001f) % 64f;
                Refresh(level, cover, rain, signal.Fog, waves.x);
                if (ready)
                {
                    water.SetTexture(sky, cube);
                    mirror.z = cube.mipmapCount - 1;
                }
            }
            else DropProbe();
            mirror.w *= 1.75f * 1.45f * gain * ReflectionScale(light,height);
            var coastParams = water.GetVector(shore);
            coastParams.w = ShoreOpacity(light, height);
            mirror.y *= (1f-coastParams.w)/.53f;
            water.SetVector(shore, coastParams);
            ApplyCrests(ref waves, ref mirror, rain, light, height);
            ApplyField(level, seaWind, height);
            water.SetVector(sea, waves);
            water.SetVector(reflection, mirror);
            // Foam also receives the ambient probe independently of the reflection gain.
            var foam = water.GetColor(foamTint);
            float brightness = .32f + .68f*light;
            water.SetColor(foamTint, new Color(foam.r*brightness, foam.g*brightness, foam.b*brightness, foam.a));
            var glow = water.GetColor(scatter);
            glow.a *= .2f + .8f*light;
            water.SetColor(scatter, glow);
            float tint = config.OceanColour.Value;
            float saturation = OceanSky.Unit(config.OceanSaturation.Value);
            if (tint > 0f || saturation < 1f)
            {
                float storm = Math.Max(cover * .75f, rain);
                WaterColour(deep, false);
                WaterColour(grazing, false);
                WaterColour(shallow, true);
                void WaterColour(int id, bool coast) =>
                    water.SetColor(id, OceanSky.Saturate(Tint(water.GetColor(id), tint, storm, coast), saturation));
            }
        }

        void Refresh(LevelInfo level, float cover, float rain, float haze, float roughness)
        {
            var quality = config.OceanReflectionQuality.Value;
            int size = OceanSky.Size(quality);
            if (cube == null || cube.width != size)
            {
                DropProbe();
                cube = new Cubemap(size, TextureFormat.RGBAHalf, true) {
                    name = "Dawn Ocean Sky", hideFlags = HideFlags.HideAndDontSave,
                    filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp
                };
                pixels = new Color[size * size];
                positiveY = new Color[pixels.Length];
            }
            if (face == 0)
            {
                if (ready && Time.time < next && lastSun == config.OceanSun.Value &&
                    snapshot.Saturation == config.OceanSaturation.Value) return;
                next = Time.time + OceanSky.Interval(quality);
                lastSun = config.OceanSun.Value;
                var sun = level.sun;
                snapshot = new OceanSky(sun == null ? Vector3.down : -sun.transform.forward,
                    sun == null ? Color.white : AtmosphereRenderer.TintSun(sun.color.linear), RenderSettings.fogColor.linear,
                    sun != null && sun.isActiveAndEnabled ? sun.intensity : 0f, drift, cover, rain, haze,
                    lastSun, roughness, size, config.OceanSaturation.Value);
            }
            // Spread synthesis across frames. Publish all faces and mip levels
            // together, so the water never samples half of two different skies.
            var dest = face == 2 ? positiveY : pixels;
            snapshot.FillFace(face, size, dest, positiveY);
            cube.SetPixels(dest, (CubemapFace)face, 0);
            if (++face < 6) return;
            cube.Apply(true, false);
            face = 0;
            if (!ready) log.LogInfo($"海面天空反射已就绪，{quality}，每面 {size}×{size}，云量 {cover:F2}。");
            ready = true;
        }

        void DropProbe()
        {
            var previous = cube;
            cube = null;
            pixels = positiveY = null;
            face = 0;
            ready = false;
            if (previous == null) return;
            try
            {
                if (water != null && water.HasProperty(sky) && water.GetTexture(sky) == previous)
                    water.SetTexture(sky, GameApi.SkyTexture(LevelInfo.i));
            }
            catch (Exception e) { log.LogWarning("恢复海面反射贴图失败。" + e.Message); }
            finally { UnityEngine.Object.Destroy(previous); }
        }

        void Clear()
        {
            DropField();
            DropProbe();
            water = null;
            drift = default;
        }

        static void OnRelease() => active?.Clear();

        public void Dispose()
        {
            if (active == this) active = null;
            try { hooks.UnpatchSelf(); }
            finally { Clear(); }
        }
    }
}

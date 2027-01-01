using System;
using BepInEx.Logging;
using BoscaliSummer.Core.Game;
using BoscaliSummer.Features.Weather.Domain;
using BoscaliSummer.Features.Weather.Runtime;
using UnityEngine;

namespace DawnVisualPack
{
    // A value snapshot, never a reference to the mutable weather field or a graph texture.
    internal readonly struct SkyFrame
    {
        internal readonly LevelInfo Level;
        internal readonly CloudSignal Signal;
        internal SkyFrame(LevelInfo level, CloudSignal signal) { Level = level; Signal = signal; }
        internal bool IsCurrent => Level != null && Level == LevelInfo.i && Level.useVolumetricClouds &&
            Unity6Weather.Ready(WeatherManager.Live) && !ForeignMods.SkyYielded;
    }

    // One producer per scene. The two renderers own their hooks and can be detached independently.
    [DefaultExecutionOrder(31000)]
    internal sealed class WeatherRendering : MonoBehaviour
    {
        ManualLogSource log;
        CloudRenderer clouds;
        AtmosphereRenderer atmosphere;
        LevelInfo level;
        bool savedMode, nativeMode, sampled, waiting, running;
        CloudSignal signal;
        WeatherKey lastKey;
        int lastRound = -1;
        float nextReport;

        internal bool TryGetSky(LevelInfo current, out CloudSignal sky)
        {
            bool valid = running && sampled && nativeMode && level == current;
            sky = valid ? signal : default;
            return valid;
        }

        internal void Install(ManualLogSource logger, PluginConfig config)
        {
            log = logger;
            try
            {
                clouds = new CloudRenderer();
                clouds.Install(log, config);
            }
            catch (Exception e) { Detach(ref clouds, e); }
            try
            {
                atmosphere = new AtmosphereRenderer();
                atmosphere.Install(log, config);
            }
            catch (Exception e) { Detach(ref atmosphere, e); }
            running = true;
        }

        // A failed renderer must not stop the simulation, its sibling, or the rest of the pack.
        void Detach<T>(ref T module, Exception failure = null) where T : class, IDisposable
        {
            var previous = module;
            module = null;
            if (failure != null) log.LogWarning($"停用 {typeof(T).Name}，其他模块继续运行。{failure}");
            try { previous?.Dispose(); }
            catch (Exception e) { log.LogWarning($"卸载 {typeof(T).Name} 失败。{e}"); }
        }

        void ApplyAtmosphere(SkyFrame frame)
        {
            try { atmosphere?.Apply(frame); }
            catch (Exception e) { Detach(ref atmosphere, e); }
        }

        void LateUpdate()
        {
            if (!running || (clouds == null && atmosphere == null)) return;
            var manager = WeatherManager.Live;
            var current = LevelInfo.i;
            if (current == null || !Unity6Weather.Ready(manager) || ForeignMods.SkyYielded)
            {
                Restore();
                return;
            }
            if (current != level) Restore();
            bool low = manager.Settings.CinematicCloudsEnabled.Value;
            bool ready = manager.flightClouds != null && manager.flightClouds.Active;
            bool useNative = UseNative(low, ready);
            var settings = current.volumetricCloudSettings;
            if (useNative && (settings == null || settings.weatherSets == null || settings.weatherSets.Length == 0))
            {
                // Keep the game's particle fallback on maps with no volumetric presets.
                Restore();
                return;
            }
            if (level == null)
            {
                level = current;
                savedMode = level.useVolumetricClouds;
                nativeMode = savedMode;
                log.LogInfo("拂晓天气已就绪，开始驱动任务云层。");
            }
            else if (level.useVolumetricClouds != nativeMode)
                savedMode = level.useVolumetricClouds;

            // The low-spec renderer needs asynchronous texture preparation.
            // Only switch off the native volumetric pass when its replacement is live.
            if (low && !ready && !waiting) log.LogInfo("低配体积云尚未就绪，暂用原版云。");
            waiting = low && !ready;
            nativeMode = useNative;
            if (level.useVolumetricClouds != useNative)
            {
                level.SetCloudRenderingMode(useNative);
                log.LogInfo(useNative ? "已切换到原版体积云。" : "已切换到低配体积云。");
            }
            if (!useNative) { ResetFrame(); return; }

            var key = manager.Field.Key;
            if (key == null) { ResetFrame(); return; }
            var p = manager.LocalWeather;
            float min = manager.Settings.MinConditions.Value, max = manager.Settings.MaxConditions.Value;
            CloudSignal target;
            if (!manager.IsManualOverride && WeatherRounds.Applies(key))
            {
                var round = new WeatherRounds(key, manager.Field.Time);
                target = round.Sky(min, max);
                if (lastRound != round.Index || lastKey?.Seed != key.Seed)
                    log.LogInfo(round.Locked ? "原版天气随机性为 0%，保持任务天气。" :
                        $"自动天气第 {round.Index + 1} 轮，任务时间 {round.Start}～{round.End} 秒，本轮 {round.End - round.Start} 秒。");
                lastRound = round.Index;
            }
            else
            {
                lastRound = -1;
                target = CloudSignal.Sample(manager.CurrentConditions, p.SkyCover, p.LowCover, p.Convective,
                    manager.LocalRainIntensity, p.CloudTop - p.CloudBase, min, max);
                if (manager.IsManualOverride) target.Command(key);
            }
            if (!sampled) signal = target;
            else signal.Approach(target, Time.deltaTime);

            var frame = new SkyFrame(level, signal);
            bool changed = !sampled || lastKey == null || !lastKey.SameTape(key) || lastKey.Sets != key.Sets ||
                lastKey.SkyPin != key.SkyPin || lastKey.LayoutSalt != key.LayoutSalt || lastKey.Story != key.Story;
            ApplyAtmosphere(frame);
            try { clouds?.Apply(frame, manager, key, changed); }
            catch (Exception e) { Detach(ref clouds, e); }
            if (clouds == null && atmosphere == null) { Restore(); return; }
            sampled = true;
            if (changed)
            {
                lastKey = key;
                nextReport = Time.time + 15f;
                log.LogInfo($"天气切换，预设 {key.SkyPin}，情景 {key.Sets}，故事 {key.Story}，目标云量 {target.Cover:F2}，当地降水 {p.RainRate:F1}。");
            }
            if (nextReport > 0f && Time.time >= nextReport)
            {
                nextReport = 0;
                clouds?.ReportShape();
                log.LogInfo($"天气过渡，云量 {signal.Cover:F2}，云底 {level.cloudHeight:F0} 米，当地降水 {p.RainRate:F1}，能见度 {p.VisibilityKm:F1} 公里。");
            }
        }

        internal static bool UseNative(bool low, bool ready) => !low || !ready;

        void ResetFrame()
        {
            try { if (sampled) clouds?.Reset(); }
            catch (Exception e) { Detach(ref clouds, e); }
            ApplyAtmosphere(default);
            sampled = false;
            lastKey = null;
            nextReport = 0f;
        }

        void Restore()
        {
            ResetFrame();
            waiting = false;
            var previous = level;
            level = null;
            if (previous != null && previous.useVolumetricClouds == nativeMode && nativeMode != savedMode)
                previous.SetCloudRenderingMode(savedMode);
        }

        internal void Shutdown()
        {
            try { if (running) Restore(); }
            finally
            {
                running = false;
                Detach(ref atmosphere);
                Detach(ref clouds);
            }
        }

        void OnDestroy() => Shutdown();
    }
}

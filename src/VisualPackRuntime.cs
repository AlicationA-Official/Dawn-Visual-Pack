// DawnVisualPack - standalone environment/weather visual pack.
// This file is original new code (MIT, see LICENSE). It reuses an audited,
// statically trimmed subset of BoscaliSummer 0.2.17.1 through the
// DawnVisualPack.Core assembly; the original plugin assembly is not
// shipped and is never loaded by this plugin.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using BoscaliSummer.Core.Config;
using BoscaliSummer.Core.Fx;
using BoscaliSummer.Core.Lifecycle;
using BoscaliSummer.Core.Modules;
using BoscaliSummer.Core.Services;
using BoscaliSummer.Core.Ui;
using BoscaliSummer.Features.CockpitControls.Patches;
using BoscaliSummer.Features.Effects.NightVision;
using BoscaliSummer.Features.Weather;
using BoscaliSummer.Features.Weather.Configuration;
using BoscaliSummer.Features.Weather.Domain;
using BoscaliSummer.Features.Weather.Runtime;
using BoscaliSummer.Features.Weather.Visuals;
using BoscaliSummer.Features.Immersion.Configuration;

namespace DawnVisualPack
{
    internal sealed class VisualPackRuntime : MonoBehaviour
    {
        const string OriginalGuid = "com.marci.boscalisummer";

        ManualLogSource Logger;
        PluginConfig _config;
        Harmony _cameraHarmony;
        NativePerformance _performance;
        Harmony _nightVisionHarmony;
        Unity6Weather _unityWeather;
        WeatherRendering _weatherRendering;
        OceanLighting _ocean;
        HangarIntegration _hangar;

        GameObject _root;
        SceneLifecycle _lifecycle;
        ServiceRegistry _services;
        HostSettingsBoard _host;
        ClientSettingsBoard _client;
        readonly List<ModuleContext> _contexts = new List<ModuleContext>();
        bool _installed;
        bool _lateGuardDone;
        bool _runtimeStateDirty;
        WeatherCommand _pendingCommand;
        float _startedAt;

        internal void Initialize(ConfigFile config, ManualLogSource logger)
        {
            Logger = logger;

            // Bind every entry before any master-switch check. Even with the overall switch
            // off, the pack still shows a complete, editable page in F1.
            _config = new PluginConfig(config);
            Logger.LogEvent += _config.Tools.Capture;
            _config.Enabled.SettingChanged += MasterChanged;
            _config.WeatherCommandEntry.SettingChanged += CommandChanged;

            if (!_config.Enabled.Value)
            {
                Logger.LogWarning(VisualPackPlugin.DisplayName + "已关闭，仍可在 F1 中修改设置。");
                return;
            }

            TryInstall();
        }

        // Configuration Manager may have loaded after our Awake. Keep F1 usable
        // even when all visual effects are disabled.
        void Start() => SettingsFolds.Install(Logger);

        static bool OriginalPresent()
        {
            if (Chainloader.PluginInfos != null && Chainloader.PluginInfos.ContainsKey(OriginalGuid))
                return true;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var name = asm.GetName().Name;
                if (name == "BoscaliSummer") return true;
            }
            return false;
        }

        void TryInstall()
        {
            if (_installed) return;
            if (OriginalPresent())
            {
                Logger.LogError("检测到原版波斯卡利之夏，已跳过" + VisualPackPlugin.DisplayName + "以避免冲突。");
                return;
            }
            try
            {
                Install();
            }
            catch (Exception ex)
            {
                Logger.LogError(VisualPackPlugin.DisplayName + "启动失败。" + ex);
                Teardown();
            }
        }

        void Install()
        {
            // Separate cloud-shadow switch: the trimmed core checks this static flag from
            // WeatherCloudShadows.Update and restores the native light cookie when it is off.
            WeatherCloudShadows.CloudShadowsEnabled = _config.CloudShadowsEnabled.Value;

            // The core settings objects carry only the Weather and Immersion sections.
            // ModConfiguration is a container the core reads through; it is created without
            // running its constructor and only the two sections this pack owns are attached.
            var settings = MakeSettings(_config.Weather, _config.Immersion);

            // The core plugin type is a plain static holder in the trimmed assembly.
            SetStaticBackingField(typeof(BoscaliSummer.Core.Plugin), "<Logger>k__BackingField", Logger);
            SetStaticBackingField(typeof(BoscaliSummer.Core.Plugin), "<Settings>k__BackingField", settings);

            _root = new GameObject("DawnVisualPack");
            _root.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(_root);
            _lifecycle = _root.AddComponent<SceneLifecycle>();
            _services = new ServiceRegistry();
            ModuleServices.Active = _services;
            _host = new HostSettingsBoard();
            _client = new ClientSettingsBoard();

            // Weather module: dynamic weather, clouds/sky/rain/snow/sea, terrain response and
            // the host-authoritative weather sync. Unity 6 integration lives in the wrapper.
            var weatherContext = new ModuleContext("weather", _root, _lifecycle, Logger, settings, _services, _host, _client);
            _contexts.Add(weatherContext);
            var weather = new WeatherModule();
            weather.Install(weatherContext);
            var patchTypes = weather.PatchTypes;
            if (patchTypes != null && patchTypes.Length != 0)
                throw new InvalidOperationException("Core build error: weather patch types are present (" + patchTypes.Length + ").");
            _unityWeather = new Unity6Weather();
            _unityWeather.Install(Logger);
            if (!Application.isBatchMode)
            {
                _weatherRendering = _root.AddComponent<WeatherRendering>();
                _weatherRendering.Install(Logger, _config);
                _ocean = OceanLighting.Install(_config, Logger, _weatherRendering);
            }

            // Environment visuals module: airfield/city lights, contrails, dust, vapour,
            // sky optics, vegetation dressing and separate nearby world detail.
            var visualContext = new ModuleContext("visual-environment", _root, _lifecycle, Logger, settings, _services, _host, _client);
            _contexts.Add(visualContext);
            new VisualPackModule(_config).Install(visualContext);

            if (!Application.isBatchMode)
            {
                _hangar = HangarIntegration.Install(_config, Logger);
                visualContext.AddSceneService<CinematicGrade>(70).Configure(_config.Cinematic, Logger);
                visualContext.AddSceneService<TerrainGridOverlay>(72).Configure(_config, Logger);
                visualContext.AddSceneService<MissileLinesOverlay>(73).Configure(_config.MissileLines, Logger);
                _performance = new NativePerformance(_config, Logger);
                InstallCameraPatch();
                InstallNightVision(visualContext);
                try { NeuralBridge.Install(_root, _config.Neural, Logger); }
                catch (Exception ex)
                {
                    _config.Neural.Status = "渲染初始化失败  " + ex.GetBaseException().Message;
                    Logger.LogError("神经渲染初始化失败，已保留其他美化功能。" + ex);
                }
            }

            _installed = true;
            _startedAt = Time.unscaledTime;
            _lateGuardDone = false;
            Logger.LogInfo(VisualPackPlugin.DisplayName + " " + VisualPackPlugin.Version + " 已加载。按 F1 调整设置。");
        }

        void InstallCameraPatch()
        {
            _cameraHarmony = new Harmony(VisualPackPlugin.Guid + ".camera");
            try
            {
                CinematicViewPatch.Setting = _config.CinematicCamera;
                var patches = _cameraHarmony.CreateClassProcessor(typeof(CinematicViewPatch)).Patch();
                if (patches == null || patches.Count != 1)
                    throw new InvalidOperationException("Expected one cinematic camera patch.");
            }
            catch (Exception ex)
            {
                RemoveCameraPatch();
                Logger.LogWarning("Cinematic camera switch is unavailable: " + ex);
            }
        }

        void RemoveCameraPatch()
        {
            if (_cameraHarmony == null) return;
            CinematicViewPatch.Setting = null;
            try { _cameraHarmony.UnpatchSelf(); }
            catch (Exception ex) { Logger.LogWarning("Unable to remove cinematic camera patch: " + ex); }
            _cameraHarmony = null;
        }

        void InstallNightVision(ModuleContext context)
        {
            _nightVisionHarmony = new Harmony(VisualPackPlugin.Guid + ".nightvision");
            try
            {
                var patches = _nightVisionHarmony.CreateClassProcessor(typeof(NightVisionGainPatch)).Patch();
                if (patches == null || patches.Count != 1)
                    throw new InvalidOperationException("Expected one night-vision gain patch.");
                context.AddSceneService<NightVisionLook>(71).Configure(_config.Effects);
            }
            catch (Exception ex)
            {
                RemoveNightVisionPatch();
                Logger.LogWarning("Enhanced night vision is unavailable: " + ex);
            }
        }

        void RemoveNightVisionPatch()
        {
            if (_nightVisionHarmony == null) return;
            try { _nightVisionHarmony.UnpatchSelf(); }
            catch (Exception ex) { Logger.LogWarning("Unable to remove night-vision gain patch: " + ex); }
            _nightVisionHarmony = null;
        }

        // BepInEx may load the original plugin after this one. Re-check shortly after startup and
        // tear everything down if it appeared, so the two packs never run together.
        void Update()
        {
            if (_config == null) return;
            if (_config.Language.Pending)
            {
                _config.Language.Apply();
                _config.localizedReport = null;
                _config.Neural.RefreshLanguage();
                SettingsFolds.Refresh(Logger);
            }
            _config.TerrainGridKey.UpdateCapture();

            if (_runtimeStateDirty)
            {
                _runtimeStateDirty = false;
                if (_config.Enabled.Value)
                    TryInstall();
                else if (_installed)
                    Teardown();
            }

            if (_pendingCommand != WeatherCommand.无)
            {
                var command = _pendingCommand;
                _pendingCommand = WeatherCommand.无;
                try { ApplyWeatherCommand(command); }
                catch (Exception ex) { Logger.LogError("Weather action failed: " + ex); }
                finally { _config.WeatherCommandEntry.Value = WeatherCommand.无; }
            }

            _hangar?.Update();

            if (!_installed || _lateGuardDone) return;
            if (Time.unscaledTime - _startedAt < 3f) return;
            _lateGuardDone = true;
            if (!OriginalPresent()) return;
            Logger.LogError("检测到原版波斯卡利之夏，正在停用" + VisualPackPlugin.DisplayName + "以避免重复同步天气。");
            Teardown();
        }

        void MasterChanged(object sender, EventArgs e) => _runtimeStateDirty = true;

        void CommandChanged(object sender, EventArgs e)
        {
            _pendingCommand = _config.WeatherCommandEntry.Value;
        }

        void ApplyWeatherCommand(WeatherCommand command)
        {
            if (!_installed)
            {
                Logger.LogWarning("Weather action '" + command + "' ignored: the pack runtime is not installed " +
                    "(master switch off or startup conflict). No host state was changed.");
                return;
            }
            if (!_config.Weather.Enabled.Value)
            {
                Logger.LogWarning("Weather action '" + command + "' ignored: the weather master switch is off. " +
                    "Enable 天气系统总开关 first. No host state was changed.");
                return;
            }
            var manager = WeatherManager.Live;
            if (manager == null)
            {
                Logger.LogWarning("Weather action '" + command + "' ignored: no weather manager in this scene.");
                return;
            }
            if (!manager.CanCommand || !manager.IsCaptured || !manager.TryMissionSeconds(out _))
            {
                Logger.LogWarning("Weather action '" + command + "' requires the host of an active mission.");
                return;
            }

            switch (command)
            {
                case WeatherCommand.继续任务天气:
                    manager.Resume();
                    // The old console override would ignore subsequent F1 pauses.
                    manager.consoleAuto = false;
                    Logger.LogInfo("Weather action: mission weather restored.");
                    break;
                case WeatherCommand.重生成云层:
                    manager.RerollLayout();
                    Logger.LogInfo("Weather action: cloud layout re-rolled.");
                    break;
                case WeatherCommand.晴朗:
                    ApplySky(manager, 0, "clear");
                    break;
                case WeatherCommand.少云:
                    ApplySky(manager, 7, "fair-weather cumulus");
                    break;
                case WeatherCommand.多云:
                    ApplySky(manager, WeatherProfiles.Moderate, "moderate cloud");
                    break;
                case WeatherCommand.阴天:
                    ApplySky(manager, 28, "low stratus overcast");
                    break;
                case WeatherCommand.持续降雨:
                    ApplySky(manager, 34, "steady rain");
                    break;
                case WeatherCommand.雷暴:
                    ApplySky(manager, 44, "cold-front storm line");
                    break;
                case WeatherCommand.海雾:
                    ApplyScenario(manager, WeatherScenario.SeaFog, "sea fog");
                    break;
                case WeatherCommand.锋面过境:
                    ApplyScenario(manager, WeatherScenario.FrontalPassage, "frontal passage");
                    break;
                default:
                    Logger.LogWarning("Weather action '" + command + "' is not mapped; nothing changed.");
                    break;
            }
        }

        void ApplySky(WeatherManager manager, byte sky, string label)
        {
            if (WeatherProfiles.Pin(manager, sky))
                Logger.LogInfo("Weather action: " + label + " (sky " + (sky + 1) + ") applied by the host.");
            else
                Logger.LogWarning("Weather action: " + label + " was not applied (host command unavailable).");
        }

        void ApplyScenario(WeatherManager manager, WeatherScenario scenario, string label)
        {
            if (manager.ApplyScenario(scenario))
                Logger.LogInfo("Weather action: " + label + " applied by the host.");
            else
                Logger.LogWarning("Weather action: " + label + " was not applied (host command unavailable).");
        }

        static ModConfiguration MakeSettings(WeatherSettings weather, ImmersionSettings immersion)
        {
            var settings = (ModConfiguration)FormatterServices.GetUninitializedObject(typeof(ModConfiguration));
            SetBackingField(settings, "<Weather>k__BackingField", weather);
            SetBackingField(settings, "<Immersion>k__BackingField", immersion);
            return settings;
        }

        static void SetBackingField(object target, string name, object value)
        {
            var field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null) throw new MissingFieldException(target.GetType().FullName, name);
            field.SetValue(target, value);
        }

        static void SetStaticBackingField(Type type, string name, object value)
        {
            var field = type.GetField(name, BindingFlags.Static | BindingFlags.NonPublic);
            if (field == null) throw new MissingFieldException(type.FullName, name);
            field.SetValue(null, value);
        }

        void OnDestroy()
        {
            SettingsFolds.Shutdown(Logger);
            if (_config != null)
            {
                _config.Enabled.SettingChanged -= MasterChanged;
                Logger.LogEvent -= _config.Tools.Capture;
                _config.WeatherCommandEntry.SettingChanged -= CommandChanged;
            }
            Teardown();
        }

        void Teardown()
        {
            try { _ocean?.Dispose(); }
            catch (Exception e) { Logger?.LogWarning("恢复海面光影失败。" + e); }
            _ocean = null;
            try { _weatherRendering?.Shutdown(); }
            catch (Exception e) { Logger?.LogWarning("恢复原版云层与大气失败。" + e); }
            _weatherRendering = null;
            try { _unityWeather?.Shutdown(); }
            catch (Exception e) { Logger?.LogWarning("恢复原版天气模拟失败。" + e); }
            _unityWeather = null;
            try { _hangar?.Dispose(); }
            catch (Exception e) { Logger?.LogWarning("机库界面恢复失败：" + e); }
            _hangar = null;
            RemoveCameraPatch();
            for (int i = _contexts.Count - 1; i >= 0; i--)
            {
                try { _contexts[i].Rollback(); }
                catch (Exception ex) { Logger?.LogWarning("Module rollback failed: " + ex.Message); }
            }
            _contexts.Clear();
            _performance?.Dispose();
            _performance = null;
            RemoveNightVisionPatch();
            try { FxBus.Shutdown(); }
            catch (Exception ex) { Logger?.LogWarning("FX shutdown failed: " + ex.Message); }
            ModuleServices.Active = null;
            try { _services?.Clear(); } catch { }
            if (_root != null) UnityEngine.Object.Destroy(_root);
            _root = null;
            _installed = false;
        }
    }
}

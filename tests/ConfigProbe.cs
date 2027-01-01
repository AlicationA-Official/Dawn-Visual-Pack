// Headless discovery probe: loads the shipped plugin and Configuration Manager 19.1,
// binds the config exactly as Awake does, and inspects the resulting CM setting entries.
// Exercises the real Configuration Manager entry wrapper without starting Unity.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using BepInEx.Configuration;
using UnityEngine;

static class ConfigProbe
{
    static string Game, Build, CmDir, Preloader;

    static int Main(string[] args)
    {
        Game = args.Length > 0 ? args[0] : throw new ArgumentException("Expected game directory.");
        Build = args.Length > 1 ? args[1] : Directory.GetCurrentDirectory();
        Preloader = args.Length > 2 ? args[2] : null;
        CmDir = Path.Combine(Game, @"BepInEx\plugins\ConfigurationManager");
        AssemblyLoadContext.Default.Resolving += Resolve;
        return CheckConfiguration();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static int CheckConfiguration()
    {
        var pluginPath = Path.Combine(Build, "DawnVisualPack.dll");
        var corePath = Path.Combine(Build, "DawnVisualPack.Core.dll");
        var cmPath = Path.Combine(CmDir, "ConfigurationManager.dll");
        if (!File.Exists(pluginPath)) { Console.Error.WriteLine("missing " + pluginPath); return 2; }
        if (File.Exists(corePath)) { Console.Error.WriteLine("unexpected DLL beside plugin: " + corePath); return 2; }
        if (!File.Exists(cmPath)) { Console.Error.WriteLine("missing " + cmPath); return 2; }

        var plugin = AssemblyLoadContext.Default.LoadFromAssemblyPath(pluginPath);
        var entryPoint = plugin.GetType("DawnVisualPack.VisualPackPlugin", true);
        if (entryPoint.BaseType?.FullName != "BepInEx.BaseUnityPlugin" ||
            !entryPoint.GetCustomAttributesData().Any(a => a.AttributeType.FullName == "BepInEx.BepInPlugin"))
            throw new InvalidOperationException("BepInEx entry point is not discoverable before Core loads.");
        var loader = plugin.GetType("DawnVisualPack.EmbeddedCore", true);
        var initialize = loader.GetMethod("Initialize", BindingFlags.Static | BindingFlags.NonPublic);
        var core = (Assembly)initialize.Invoke(null, null);
        var hangar = (Assembly)loader.GetMethod("InitializeHangar", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
        if (hangar.GetName().Name != "DawnVisualPack.Hangar" || !string.IsNullOrEmpty(hangar.Location) ||
            hangar.GetTypes().Any(t => t.Name is "LiveryPicker" or "LoadoutPresetPanel") ||
            plugin.GetManifestResourceInfo("UIPlus.LICENSE.txt") == null)
            throw new InvalidOperationException("Embedded hangar scope or license is incorrect.");
        if (!ReferenceEquals(core, initialize.Invoke(null, null)) || !string.IsNullOrEmpty(core.Location) ||
            core.GetManifestResourceInfo("BoscaliSummer.QoL.nightvision.bundle") == null ||
            core.GetType("BoscaliSummer.Features.Weather.Networking.VisualPackWeatherSync", true) == null)
            throw new InvalidOperationException("Embedded Core failed its load and resource checks.");
        Console.WriteLine("BepInEx entry discovered before Core load; embedded Core loaded from memory without a sibling DLL.");
        var cfgPath = Path.Combine(Path.GetTempPath(), "bsv-config-probe-" + Guid.NewGuid().ToString("N") + ".cfg");
        File.WriteAllText(cfgPath, "[General]\nEnabled = false\n\n[Weather]\nCloudFuzz = 0.73\nSeedMode = Mission\nQuality = High\nConsoleKey = O\nConsoleKeyRequiresCtrl = true\n\n[Immersion]\nUnderbrushEnabled = true\nHeadMotionEnabled = true\n\n[Effects]\nCinematicLook = Realistic\n\n[QoL]\nNightVisionLook = Fused\n\n[Hangar]\nHangarListStyle = CompactGrid\nWeaponPicker = false\nWeaponPickerStyle = FullBrowser\nWeaponSlots = PylonMarkersOnly\nPylonLabels = BesideAircraft\n");
        File.AppendAllText(cfgPath, "\n[Weather]\nCinematicCloudsEnabled = true\n");
        File.AppendAllText(cfgPath, "\n[Weather]\nNativeCloudEdges = 精细\n");
        File.AppendAllText(cfgPath, "\n[General]\nLanguage = 简体中文\n");
        var cfg = new ConfigFile(cfgPath, true);
        var pluginConfig = plugin.GetType("DawnVisualPack.PluginConfig", true);
        var instance = Activator.CreateInstance(pluginConfig, cfg);
        if (instance == null) { Console.Error.WriteLine("PluginConfig construction failed"); return 3; }
        // Snapshot before CheckNeuralProfile constructs any extra settings objects.
        var entries = ((IDictionary<ConfigDefinition, ConfigEntryBase>)cfg).Values
            .Where(e => e.Definition.Key != "FoldedRankGroups").ToArray();
        if (Preloader != null) CheckNeuralProfile(plugin, cfg);
        Console.WriteLine("bound entries: " + entries.Length);

        var cm = AssemblyLoadContext.Default.LoadFromAssemblyPath(cmPath);
        var cmEntry = cm.GetType("ConfigurationManager.ConfigSettingEntry", true);
        var fieldDrawer = cm.GetType("ConfigurationManager.SettingFieldDrawer", true);
        var buildOptionLabel = fieldDrawer.GetMethod("ObjectToGuiContent", BindingFlags.NonPublic | BindingFlags.Static);
        var expectedLabels = new Dictionary<string, string[]>
        {
            ["Effects/CinematicLook"] = new[] { "氛围", "写实", "战术" },
            ["QoL/NightVisionLook"] = new[] { "原生绿磷", "白磷", "融合夜视" },
            ["Weather/SeedMode"] = new[] { "随机", "按任务固定", "固定种子" },
            ["Weather/Quality"] = new[] { "低", "中", "高", "极高", "自定义" },
            ["Weather/NativeCloudEdges"] = new[] { "原版", "精细", "超精细", "兼容", "均衡" },
            ["Weather/NativeCloudMarch"] = new[] { "原版", "均衡", "性能" },
            ["Weather/NativeCloudShadow"] = new[] { "原版", "均衡", "性能" },
            ["Weather/OceanReflectionQuality"] = new[] { "性能", "均衡", "精细" },
            ["Hangar/HangarListStyle"] = new[] { "原版", "紧凑网格", "按等级分组的侧栏" },
            ["Hangar/WeaponPickerStyle"] = new[] { "紧凑弹窗", "完整浏览器" },
            ["Hangar/WeaponSlots"] = new[] { "仅原版武器栏", "武器栏与挂点标记", "优先使用挂点标记" },
            ["Hangar/PylonLabels"] = new[] { "机体两侧", "贴近挂点" }
        };
        var sliders = new Dictionary<string, (string name, float initial, float min, float max)> {
            ["Weather/CloudLighting"] = ("云层光照增强", .8f, 0f, 1f),
            ["Weather/CloudRelief"] = ("云团立体感", .7f, 0f, 1f),
            ["Weather/RegionalClouds"] = ("分区云隙", .5f, 0f, 1f),
            ["Weather/SkyScattering"] = ("天空散射", .7f, 0f, 1f),
            ["Weather/DistanceHaze"] = ("远景空气透视", .6f, 0f, 1f),
            ["Weather/OceanReflection"] = ("水面反射强度", .65f, 0f, 1f),
            ["Weather/OceanSun"] = ("太阳高光强度", .75f, 0f, 1f),
            ["Weather/OceanRoughness"] = ("海面粗糙度", .5f, 0f, 1f),
            ["Weather/OceanColour"] = ("海水色彩增强", .5f, 0f, 1f),
            ["Weather/OceanSaturation"] = ("海水饱和度", .65f, 0f, 1f),
            ["Weather/OceanScale"] = ("波浪尺度", .55f, 0f, 1f),
            ["Weather/OceanRipples"] = ("细碎波纹强度", .55f, 0f, 1f),
            ["Weather/OceanFoam"] = ("白浪覆盖强度", .55f, 0f, 1f),
            ["Weather/OceanStormGain"] = ("雷暴浪幅倍率", 5f, 1f, 5f),
            ["Immersion/ConeBrightness"] = ("蒸汽锥亮度", 1.2f, 0.5f, 2f),
            ["Immersion/ConeDensity"] = ("蒸汽锥浓度", 1.1f, 0.25f, 2f),
            ["Immersion/ConeSoftness"] = ("蒸汽锥柔和度", 0.65f, 0f, 1f)
        };
        var dispProp = cmEntry.GetProperty("DispName");
        var catProp = cmEntry.GetProperty("Category");
        var descProp = cmEntry.GetProperty("Description");
        var advProp = cmEntry.GetProperty("IsAdvanced");
        var browseProp = cmEntry.GetProperty("Browsable");
        var getMethod = cmEntry.GetMethod("Get");
        var setMethod = cmEntry.GetMethod("Set");
        var typeProp = cmEntry.GetProperty("SettingType");
        var drawerProp = cmEntry.GetProperty("CustomDrawer");
        var cinematicSettings = pluginConfig.GetProperty("Cinematic").GetValue(instance);
        var vignette = cfg[new ConfigDefinition("Effects", "CinematicVignette")];
        if (!Equals(vignette.DefaultValue, 0.27f) || !Equals(vignette.BoxedValue, 0.27f))
            throw new InvalidOperationException("Expected a 40% lower default vignette.");
        var effectsSettings = pluginConfig.GetField("Effects").GetValue(instance);
        var nightVisionEntry = effectsSettings.GetType().GetProperty("NightVisionLook").GetValue(effectsSettings);

        var categories = new Dictionary<string, string>();
        int failures = 0, checkedCount = 0, defaultVisible = 0, editedSwitches = 0, editedCinematicValues = 0, editedNightVisionModes = 0, localizedChoices = 0;
        foreach (var entry in entries)
        {
            var wrapped = Activator.CreateInstance(cmEntry, entry, null);
            var disp = dispProp?.GetValue(wrapped) as string;
            var cat = catProp?.GetValue(wrapped) as string;
            var desc = descProp?.GetValue(wrapped) as string;
            var advanced = advProp?.GetValue(wrapped);
            var browsable = browseProp?.GetValue(wrapped);
            var key = entry.Definition.Section + "/" + entry.Definition.Key;
            categories.Add(key, cat);
            if ((key=="General/Presets" || key=="General/Tools") &&
                (drawerProp.GetValue(wrapped)==null || advanced is not false || cat!="常规"))
                throw new Exception("Missing general button drawer " + key);
            if (key.StartsWith("Weather/Ocean") && (advanced is not false || cat != "降水与海洋" ||
                ((key == "Weather/OceanLightingEnabled" || key == "Weather/OceanSkyEnabled" || key == "Weather/OceanFftEnabled") && !Equals(entry.DefaultValue, true)) ||
                (key == "Weather/OceanReflectionQuality" && entry.DefaultValue.ToString() != "均衡")))
                throw new Exception("Invalid sea setting: " + key);
            if (sliders.TryGetValue(key, out var slider))
            {
                var expectedGroup = key switch {
                    "Weather/CloudLighting" or "Weather/CloudRelief" or "Weather/RegionalClouds" => "体积云与性能诊断",
                    "Weather/SkyScattering" or "Weather/DistanceHaze" => "天空与大气",
                    _ => key.StartsWith("Weather/") ? "降水与海洋" : "飞行特效"
                };
                if (advanced is not false || browsable is false || cat != expectedGroup ||
                    disp != slider.name || !Equals(entry.DefaultValue, slider.initial) ||
                    entry.Description.AcceptableValues is not AcceptableValueRange<float> limits ||
                    limits.MinValue != slider.min || limits.MaxValue != slider.max ||
                    !ReferenceEquals(entry, pluginConfig.GetField(entry.Definition.Key,
                        BindingFlags.Instance | BindingFlags.NonPublic).GetValue(instance)))
                    throw new Exception("Invalid slider " + key);
                var saved = entry.BoxedValue;
                foreach (var level in new[] { slider.min, slider.max, slider.initial })
                {
                    setMethod.Invoke(wrapped, new object[] { level });
                    if (!Equals(entry.BoxedValue, level)) throw new Exception("Slider edit failed " + key);
                }
                setMethod.Invoke(wrapped, new[] { saved });
            }
            if (key.StartsWith("Immersion/Wingtip", StringComparison.Ordinal) &&
                (advanced is not false || cat != "飞行特效" ||
                 (key == "Immersion/WingtipEnabled" ? !Equals(entry.BoxedValue, true) :
                  key == "Immersion/WingtipHighG" ? !Equals(entry.BoxedValue, false) :
                  entry.Description.AcceptableValues is not AcceptableValueRange<float>)))
                throw new Exception("Invalid wingtip setting " + key);
            if (key.StartsWith("Weather/Shaft", StringComparison.Ordinal) &&
                (advanced is not false || cat != "天空与大气" ||
                 entry.Description.AcceptableValues is not AcceptableValueRange<float>))
                throw new Exception("Missing normal shaft slider " + key);
            if (entry.Definition.Section == "Neural" && (advanced is not false || cat != "神经渲染与帧生成" ||
                (key == "Neural/Status" && drawerProp.GetValue(wrapped) == null)))
                throw new Exception("Rendering diagnostics hidden: " + key);
            checkedCount++;
            bool chinese = HasChinese(disp) && HasChinese(desc);
            if (!chinese) { Console.Error.WriteLine("NOT-CHINESE " + key + " disp='" + disp + "' desc='" + desc + "'"); failures++; }
            if (string.IsNullOrEmpty(cat)) { Console.Error.WriteLine("NO-CATEGORY " + key); failures++; }
            if (!(browsable is bool b && b)) { Console.Error.WriteLine("HIDDEN " + key); failures++; }
            if (advanced is bool isAdvanced && !isAdvanced) defaultVisible++;
            if (entry.SettingType == null) { Console.Error.WriteLine("NO-TYPE " + key); failures++; }
            if (key == "TerrainGrid/ToggleKey" && (!Equals(entry.BoxedValue, "") || drawerProp.GetValue(wrapped) == null))
            {
                Console.Error.WriteLine("TERRAIN-KEY-DEFAULT-OR-DRAWER-FAILED");
                failures++;
            }
            if (key == "TerrainGrid/RadiusKm" &&
                (!Equals(entry.BoxedValue, 8f) || entry.Description.AcceptableValues is not AcceptableValueRange<float> radius ||
                 radius.MaxValue != 20f))
            {
                Console.Error.WriteLine("TERRAIN-RADIUS-DEFAULT-OR-MAX-FAILED");
                failures++;
            }
            if (key == "Neural/CloudMotion" && (!Equals(entry.DefaultValue, true) ||
                cat != "神经渲染与帧生成" || advanced is not false || disp != "云层运动矢量与飞机轮廓保护"))
                throw new InvalidOperationException("Check cloud motion setting and F1 group.");
            if (key == "HUD/MissileLines" &&
                (!Equals(entry.DefaultValue, true) || advanced is not false ||
                 !ReferenceEquals(pluginConfig.GetField("MissileLines").GetValue(instance), entry)))
            {
                Console.Error.WriteLine("MISSILE-LINES-BINDING-FAILED");
                failures++;
            }
            if (key == "Weather/LowSpecClouds")
            {
                var weather = pluginConfig.GetField("Weather").GetValue(instance);
                var setting = weather.GetType().GetProperty("CinematicCloudsEnabled",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(weather);
                if (!Equals(entry.BoxedValue, false) || !Equals(entry.DefaultValue, false) ||
                    advanced is not false || disp != "低配体积云" || !ReferenceEquals(setting, entry))
                    throw new InvalidOperationException("Unity 6 default or legacy cloud migration failed.");
            }
            if (key.StartsWith("Weather/NativeCloud", StringComparison.Ordinal))
            {
                if (cat != "体积云与性能诊断" || advanced is not false ||
                    (key == "Weather/NativeCloudReport" && drawerProp.GetValue(wrapped) == null) ||
                    (key == "Weather/NativeCloudDiagnostics" && !Equals(entry.DefaultValue, false)) ||
                    (entry.SettingType.IsEnum && (entry.DefaultValue.ToString() != "均衡" ||
                        entry.BoxedValue.ToString() != (key == "Weather/NativeCloudEdges" ? "精细" : "均衡"))))
                    throw new Exception("Cloud controls or saved edge mode failed " + key);
            }
            if (key == "Hangar/Enabled" &&
                (!Equals(entry.BoxedValue, false) || advanced is not false || cat != "机库" ||
                 (string)dispProp.GetValue(wrapped) != "机库美化总开关" ||
                 !ReferenceEquals(pluginConfig.GetField("HangarEnabled").GetValue(instance), entry)))
            {
                Console.Error.WriteLine("HANGAR-MASTER-BINDING-FAILED");
                failures++;
            }
            if (expectedLabels.TryGetValue(key, out var labels))
            {
                var displayLabels = Enum.GetValues(entry.SettingType).Cast<object>().Select(value =>
                {
                    var content = buildOptionLabel.Invoke(null, new[] { value });
                    return (string)content.GetType().GetProperty("text").GetValue(content);
                }).ToArray();
                if (!displayLabels.SequenceEqual(labels))
                {
                    Console.Error.WriteLine("LOCALIZED-CHOICE-MISMATCH " + key + " " + string.Join(", ", displayLabels));
                    failures++;
                }
                else localizedChoices += labels.Length;
            }
            if (entry.SettingType == typeof(bool) && advanced is bool isAdvancedSwitch && !isAdvancedSwitch)
            {
                bool original = (bool)getMethod.Invoke(wrapped, null);
                setMethod.Invoke(wrapped, new object[] { !original });
                if ((bool)entry.BoxedValue != !original)
                {
                    Console.Error.WriteLine("SET-FAILED " + key);
                    failures++;
                }
                else editedSwitches++;
                setMethod.Invoke(wrapped, new object[] { original });
            }
            if (entry.Definition.Section == "Effects" && entry.Definition.Key.StartsWith("Cinematic", StringComparison.Ordinal))
            {
                var propertyName = entry.Definition.Key.Substring("Cinematic".Length);
                var coreEntry = cinematicSettings.GetType().GetProperty(propertyName)?.GetValue(cinematicSettings);
                if (!ReferenceEquals(coreEntry, entry) || advanced is not false)
                {
                    Console.Error.WriteLine("CINEMATIC-BINDING-FAILED " + key);
                    failures++;
                }
                var original = getMethod.Invoke(wrapped, null);
                object[] values = Array.Empty<object>();
                if (entry.SettingType.IsEnum)
                {
                    string[] expected = { "Atmospheric", "Realistic", "Tactical" };
                    if (!Enum.GetNames(entry.SettingType).SequenceEqual(expected) || original.ToString() != "Realistic")
                    {
                        Console.Error.WriteLine("CINEMATIC-PRESET-MISMATCH " + key);
                        failures++;
                    }
                    values = Enum.GetValues(entry.SettingType).Cast<object>().ToArray();
                }
                else if (entry.SettingType == typeof(float))
                    values = new object[] { 0f, 0.5f, 1f };
                foreach (var value in values)
                {
                    setMethod.Invoke(wrapped, new[] { value });
                    if (!Equals(entry.BoxedValue, value))
                    {
                        Console.Error.WriteLine("CINEMATIC-SET-FAILED " + key);
                        failures++;
                    }
                    else editedCinematicValues++;
                }
                setMethod.Invoke(wrapped, new[] { original });
            }
            if (key == "QoL/NightVisionLook")
            {
                var original = getMethod.Invoke(wrapped, null);
                string[] expected = { "Vanilla", "WhitePhosphor", "Fused" };
                if (!ReferenceEquals(nightVisionEntry, entry) || advanced is not false ||
                    !Enum.GetNames(entry.SettingType).SequenceEqual(expected) || original.ToString() != "Fused")
                {
                    Console.Error.WriteLine("NIGHT-VISION-BINDING-FAILED " + key);
                    failures++;
                }
                foreach (var value in Enum.GetValues(entry.SettingType))
                {
                    setMethod.Invoke(wrapped, new[] { value });
                    if (!Equals(entry.BoxedValue, value))
                    {
                        Console.Error.WriteLine("NIGHT-VISION-SET-FAILED " + value);
                        failures++;
                    }
                    else editedNightVisionModes++;
                }
                setMethod.Invoke(wrapped, new[] { original });
            }
            Console.WriteLine($"  {key} | {disp} | {cat} | advanced={advanced} | type={typeProp?.GetValue(wrapped)}");
        }

        Unity6Probe.CheckFolds(plugin, cm, categories);

        // The old config disables the pack before any runtime is created.
        var master = entries.FirstOrDefault(e => e.Definition.Section == "General" && e.Definition.Key == "Enabled");
        if (master == null || (bool)master.BoxedValue)
        {
            Console.Error.WriteLine("LEGACY-MASTER-OFF-LOST");
            failures++;
        }
        if (Math.Abs((float)cfg[new ConfigDefinition("Weather", "CloudFuzz")].BoxedValue - 0.73f) > 0.001f ||
            !(bool)cfg[new ConfigDefinition("Immersion", "WorldDetailEnabled")].BoxedValue)
        {
            Console.Error.WriteLine("LEGACY-VALUES-LOST");
            failures++;
        }

        // Every retained component switch must exist with the expected English persistent key.
        string[] required =
        {
            "General/Enabled", "General/Presets", "General/Tools", "General/Language",
            "Weather/Enabled", "Weather/LowSpecClouds", "Weather/CloudShadowsEnabled", "Weather/NativeCloudEdges",
            "Weather/NativeCloudDiagnostics", "Weather/NativeCloudReport", "Weather/NativeCloudMarch", "Weather/NativeCloudShadow",
            "Weather/CloudLighting", "Weather/CloudRelief", "Weather/RegionalClouds", "Weather/SkyScattering", "Weather/DistanceHaze",
            "Weather/SunShaftsEnabled", "Weather/SkyPhenomenaEnabled", "Weather/DarkNightsEnabled",
            "Weather/ShaftStrength", "Weather/ShaftReach", "Weather/ShaftSoftness", "Weather/ShaftOcclusion",
            "Weather/RainVisualsEnabled", "Weather/RainAtmosphereEnabled", "Weather/RainAudioEnabled",
            "Weather/LightningEnabled", "Weather/ReducedFlashes", "Weather/CanopyRainEnabled",
            "Weather/CanopyShaderEnabled", "Weather/TerrainRainEnabled", "Weather/TerrainSnowEnabled",
            "Weather/TerrainDetailEnabled", "Weather/OceanWavesEnabled", "Weather/OceanInteractionsEnabled",
            "Weather/OceanLightingEnabled", "Weather/OceanSkyEnabled", "Weather/OceanReflection",
            "Weather/OceanSun", "Weather/OceanRoughness", "Weather/OceanColour", "Weather/OceanReflectionQuality",
            "Weather/OceanSaturation", "Weather/OceanScale", "Weather/OceanRipples", "Weather/OceanFoam", "Weather/OceanFftEnabled", "Weather/OceanStormGain",
            "Weather/SeaSprayEnabled", "Weather/TapeMoves", "Weather/Pace", "Weather/WindVariability",
            "Weather/TurbulenceMultiplier", "Weather/MinConditions", "Weather/MaxConditions",
            "Weather/SeedMode", "Weather/FixedSeed", "Weather/Quality", "Weather/CloudHalfResolution",
            "Weather/CloudTemporalUpdate", "Weather/CloudSteps", "Weather/CloudFarSteps",
            "Weather/WeatherCommand", "Weather/AtmosphericHaze", "Weather/CloudFuzz", "Weather/RainDensity",
            "Immersion/Enabled", "Immersion/AirfieldLightsEnabled", "Immersion/CityLightsEnabled",
            "Immersion/ContrailsEnabled", "Immersion/VapourEnabled", "Immersion/SkyOpticsEnabled",
            "Immersion/ConeBrightness", "Immersion/ConeDensity", "Immersion/ConeSoftness",
            "Immersion/WingtipEnabled", "Immersion/WingtipHighG", "Immersion/WingtipDensity",
            "Immersion/WingtipWidth", "Immersion/WingtipLife",
            "Immersion/DustWakeEnabled", "Immersion/ForestVariationEnabled", "Immersion/UnderbrushEnabled",
            "Immersion/WorldDetailEnabled", "Immersion/TerrainReuse", "Immersion/VaporBudget", "Weather/AuxiliaryClouds",
            "Effects/CinematicEnabled", "Effects/CinematicLook", "Effects/CinematicStrength",
            "Effects/CinematicBloom", "Effects/CinematicVignette", "Effects/CinematicGrain",
            "Autopilot/CinematicCamera", "QoL/NightVisionLook", "HUD/MissileLines",
            "Hangar/Enabled", "Hangar/HangarListStyle", "Hangar/WeaponPicker", "Hangar/WeaponPickerStyle",
            "Hangar/WeaponSlots", "Hangar/PylonLabels",
            "TerrainGrid/Enabled", "TerrainGrid/Opacity", "TerrainGrid/Glow", "TerrainGrid/RadiusKm", "TerrainGrid/LineWidth", "TerrainGrid/RidgeOutline",
            "TerrainGrid/Colour", "TerrainGrid/ToggleKey"
        };
        required = required.Concat(new[] {
#if PLAYER_SHARE
                "Neural/Enabled",
#endif
                "Neural/Render", "Neural/Model", "Neural/Strength", "Neural/Colour", "Neural/Scale",
                "Neural/Upscale", "Neural/Quality", "Neural/Generate", "Neural/Multiplier", "Neural/Hud", "Neural/Cockpit",
                "Neural/PauseNight", "Neural/Rates", "Neural/DetailedLog", "Neural/Status", "Neural/CloudMotion"
            }).ToArray();
        var have = new HashSet<string>(entries.Select(e => e.Definition.Section + "/" + e.Definition.Key));
        foreach (var key in required)
            if (!have.Contains(key)) { Console.Error.WriteLine("MISSING-KEY " + key); failures++; }
        foreach (var key in have.Except(required))
        {
            Console.Error.WriteLine("UNEXPECTED-KEY " + key);
            failures++;
        }

        // No removed hotkey or invalid immersion entry may be bound.
        string[] forbidden =
        {
            "Weather/ConsoleKey", "Weather/ConsoleKeyRequiresCtrl", "Immersion/HeadMotionEnabled",
            "Immersion/PilotModel", "Immersion/MfdGlowEnabled", "Immersion/ArTunnelEnabled"
        };
        foreach (var key in forbidden)
            if (have.Contains(key)) { Console.Error.WriteLine("FORBIDDEN-KEY " + key); failures++; }

        foreach (float saved in new[] { 0f, 0.45f, 0.8f })
        {
            vignette.BoxedValue = saved;
            cfg.Save();
            var reload = new ConfigFile(cfgPath, false) { SaveOnConfigSet = false };
            pluginConfig.GetMethod("BindCinematic", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { reload });
            var loaded = reload[new ConfigDefinition("Effects", "CinematicVignette")];
            if (!Equals(loaded.DefaultValue, 0.27f) || !Equals(loaded.BoxedValue, saved))
                throw new InvalidOperationException("Saved vignette was overwritten.");
        }
        Console.WriteLine("Vignette: new/reset 0.27, saved 0, 0.45 and 0.8 preserved.");
        var gridKey = pluginConfig.GetField("TerrainGridKey").GetValue(instance);
        var lowSpec = cfg[new ConfigDefinition("Weather", "LowSpecClouds")];
        lowSpec.BoxedValue = true;
        cfg.Save();
        var savedCloud = new ConfigFile(cfgPath, false).Bind("Weather", "LowSpecClouds", false);
        if (!savedCloud.Value) throw new InvalidOperationException("Low-spec cloud selection did not persist.");
        lowSpec.BoxedValue = false;
        cfg.Save();
        savedCloud.ConfigFile.Reload();
        if (savedCloud.Value) throw new InvalidOperationException("Native cloud selection did not persist.");
        Console.WriteLine("Unity 6: old cinematic cloud key ignored, both new cloud choices persisted.");
        var saveKey = gridKey.GetType().GetMethod("Save", BindingFlags.NonPublic | BindingFlags.Instance);
        saveKey.Invoke(gridKey, new object[] { KeyCode.K });
        var reloaded = new ConfigFile(cfgPath, false).Bind("TerrainGrid", "ToggleKey", "");
        if (reloaded.Value != "K")
        {
            Console.Error.WriteLine("TERRAIN-KEY-SAVE-FAILED");
            failures++;
        }
        saveKey.Invoke(gridKey, new object[] { KeyCode.None });
        reloaded.ConfigFile.Reload();
        if (reloaded.Value != "")
        {
            Console.Error.WriteLine("TERRAIN-KEY-CLEAR-FAILED");
            failures++;
        }
        Console.WriteLine("Terrain grid single key: saved K through the F1 drawer's save path, reloaded the file, cleared and reloaded.");
        try { File.Delete(cfgPath); } catch { }
        if (editedCinematicValues != 15)
        {
            Console.Error.WriteLine("CINEMATIC-CONTROL-COUNT " + editedCinematicValues);
            failures++;
        }
        Console.WriteLine($"edited {editedCinematicValues} cinematic values via Configuration Manager (3 presets and 3 samples for each of 4 sliders)");
        if (editedNightVisionModes != 3) failures++;
        Console.WriteLine($"edited {editedNightVisionModes} night-vision modes via Configuration Manager");
        if (localizedChoices != expectedLabels.Values.Sum(labels => labels.Length) ||
            cfg[new ConfigDefinition("Weather", "SeedMode")].BoxedValue.ToString() != "Mission")
            failures++;
        Console.WriteLine($"Configuration Manager displayed {localizedChoices} Chinese enum labels while retaining legacy enum values");
        TerrainGridProbe.Run(plugin, core);
        Unity6Probe.Run(plugin, core, hangar);
        CheckMissileLines(plugin, core);
        CheckRainLightTransition(plugin, core);
        CheckHangar(plugin, hangar, cfg);
        CheckPackTools(pluginConfig,cmEntry);
        Console.WriteLine($"checked {checkedCount} settings; {defaultVisible} normal settings; {editedSwitches} switches edited via Configuration Manager with pack disabled; failures={failures}");
        return failures == 0 ? 0 : 4;
    }

    static void CheckPackTools(Type pluginConfig,Type cmEntry)
    {
        var path=Path.Combine(Path.GetTempPath(),"dawn-tools-"+Guid.NewGuid().ToString("N")+".cfg");
        var f=new ConfigFile(path,true);
        var flags=BindingFlags.NonPublic|BindingFlags.Instance;
        var instance=Activator.CreateInstance(pluginConfig,f);
        var tools=pluginConfig.GetField("Tools",flags).GetValue(instance);
        object Call(string name, params object[] args) => tools.GetType().GetMethod(name,flags).Invoke(tools,args);
        ConfigEntryBase Entry(string key,string section="Weather") => f[new ConfigDefinition(section,key)];
        void Require(bool ok,string message) { if (!ok) throw new Exception("Tools: "+message); }
        try
        {
            var lang=pluginConfig.GetField("Language",flags).GetValue(instance);
            var menu=Entry("Language","General");
            Require(menu.BoxedValue.ToString()=="English","first run in English");
            var expected = new[] {"General","Général","Общие","常规","일반","一般","General"};
            Require(Enum.GetNames(menu.SettingType).Length==expected.Length,"seven languages");
            foreach(int i in new[]{0,1,3,4,5,6,2})
            {
                menu.BoxedValue=Enum.ToObject(menu.SettingType,i);
                lang.GetType().GetMethod("Apply",flags).Invoke(lang,null);
                int count=0;
                foreach(var e in ((IDictionary<ConfigDefinition,ConfigEntryBase>)f).Values)
                {
                    if(e.Definition.Key=="FoldedRankGroups") continue;
                    var view=Activator.CreateInstance(cmEntry,e,null);
                    string Read(string key) => (string)cmEntry.GetProperty(key).GetValue(view);
                    string title=Read("DispName"), help=Read("Description"), cat=Read("Category");
                    Require(!string.IsNullOrEmpty(title) && !string.IsNullOrEmpty(help) &&
                        (i==3 || i==5 || !HasChinese(title+help+cat)),"locale "+i+" "+title+" "+help+" "+cat);
                    if(e==menu) Require(cat==expected[i] && cmEntry.GetProperty("CustomDrawer").GetValue(view)==null,"pinned language dropdown");
                    if(e.SettingType.IsEnum && e!=menu && i!=3)
                        foreach(var value in Enum.GetValues(e.SettingType))
                            Require(lang.GetType().GetMethod("Option",BindingFlags.Static|BindingFlags.NonPublic)
                                .Invoke(null,new[]{value}) is string s && (i==5 || !HasChinese(s)),"choice "+title+" "+value);
                    count++;
                }
                var report=(string)lang.GetType().GetMethod("Report",BindingFlags.NonPublic|BindingFlags.Static)
                    .Invoke(null,new object[]{"整帧 GPU 12 毫秒 · 预加载器  渲染总开关已关闭。"});
                Require((i==5 ? report.Contains("フレーム") : HasChinese(report)==(i==3)) && report.Contains("12"),"status language");
                Require(count==128,"entry count");
                Console.WriteLine($"Locale {menu.BoxedValue}: {count} CM entries, status and menu options passed.");
            }
            menu.BoxedValue=Enum.ToObject(menu.SettingType,2);
            lang.GetType().GetMethod("Apply",flags).Invoke(lang,null);
            Entry("Enabled","General").BoxedValue=false;
            Entry("SkyScattering").BoxedValue=.27f;
            Entry("Generate","Neural").BoxedValue=true;
            Entry("FoldedRankGroups","Hangar").BoxedValue="3";
            foreach (bool low in new[]{false,true})
            foreach (int i in new[]{0,2,1})
            {
                Entry("LowSpecClouds").BoxedValue=low;
                Call("Preset",i);
                Require(Entry("OceanReflectionQuality").BoxedValue.ToString()==new[]{"性能","均衡","精细"}[i] &&
                    (bool)Entry("OceanFftEnabled").BoxedValue==(i!=0) &&
                    Entry(low?"Quality":"NativeCloudEdges").BoxedValue.ToString()==
                    (low ? new[]{"Low","High","Ultra"} : new[]{"原版","均衡","精细"})[i],"preset "+i);
                Require((bool)Entry("LowSpecClouds").BoxedValue==low && !(bool)Entry("Enabled","General").BoxedValue &&
                    (bool)Entry("Generate","Neural").BoxedValue && Equals(Entry("SkyScattering").BoxedValue,.27f),"scope");
            }
            Require(((string)Call("Summary")).Contains("0.3.0") && f.SaveOnConfigSet,"summary");
            string before=File.ReadAllText(path);
            Call("Reset");
            Require(menu.BoxedValue.ToString()=="Русский" && File.ReadAllText(path).Contains("Language = Русский"),"retained language");
            Require(File.ReadAllText(Directory.GetFiles(Path.GetDirectoryName(path),Path.GetFileName(path)+".*.bak").Single())==before,"backup");
            Require((bool)Entry("Enabled","General").BoxedValue && Equals(Entry("FoldedRankGroups","Hangar").BoxedValue,"3") &&
                Equals(new ConfigFile(path,false).Bind("Weather","SkyScattering",0f).Value,.7f),"reset persisted");
            Console.WriteLine("Pack tools: both cloud modes, three presets, retained custom options, report, backup and reset passed.");
        }
        finally
        {
            foreach (var backup in Directory.GetFiles(Path.GetDirectoryName(path),Path.GetFileName(path)+".*.bak")) File.Delete(backup);
            File.Delete(path);
        }
    }

    static void CheckHangar(Assembly plugin, Assembly hangar, ConfigFile cfg)
    {
        foreach (var (key, defaultValue, savedValue) in new[] {
            ("Enabled", "False", "False"), ("HangarListStyle", "SideListRank", "CompactGrid"),
            ("WeaponPicker", "True", "False"), ("WeaponPickerStyle", "Popup", "FullBrowser"),
            ("WeaponSlots", "Hybrid", "PylonMarkersOnly"), ("PylonLabels", "NearPylons", "BesideAircraft")
        })
        {
            var entry = cfg[new ConfigDefinition("Hangar", key)];
            if (entry.DefaultValue.ToString() != defaultValue || entry.BoxedValue.ToString() != savedValue)
                throw new InvalidOperationException("Unexpected hangar default or saved value: " + key);
        }
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        var palette = hangar.GetType("UIPlus.Menu.MenuSettings", true);
        var accentType = hangar.GetType("UIPlus.Menu.MenuAccent", true);
        var accent = (Color)palette.GetMethod("ResolveAccent", flags).Invoke(null, new[] { Enum.Parse(accentType, "Green") });
        if (palette.GetField("Accent", flags) != null || Math.Abs(accent.g - 0.85f) > 0.0001f)
            throw new InvalidOperationException("Hangar relies on the original title menu to initialize its accent.");
        Type Get(string name) => hangar.GetType("UIPlus.Hangar." + name, true);
        var gate = Get("HangarList").GetField("FeaturesEnabled", flags);
        foreach (var entryPoint in new[] { Get("HangarList").GetMethod("StartFor", flags), Get("PylonMarkers").GetMethod("Install", flags) })
        {
            // Verify the gate before native calls without initializing Harmony or Unity in the probe.
            var il = entryPoint.GetMethodBody().GetILAsByteArray();
            if (il[0] != System.Reflection.Emit.OpCodes.Ldsfld.Value ||
                entryPoint.Module.ResolveField(BitConverter.ToInt32(il, 1)) != gate ||
                il[5] != System.Reflection.Emit.OpCodes.Brtrue_S.Value || il[6] != 1 ||
                il[7] != System.Reflection.Emit.OpCodes.Ret.Value)
                throw new InvalidOperationException("Hangar entry point is not gated: " + entryPoint.Name);
        }
        var layout = Get("PylonLayout");
        var damp = layout.GetMethod("Damp", flags);
        var box = damp.GetParameters()[0].ParameterType;
        var constructor = box.GetConstructors(flags).Single();
        object previous = constructor.Invoke(new object[] { 0f, 0f, 20f, 20f });
        object target = constructor.Invoke(new object[] { 60f, 60f, 20f, 20f });
        if (!Equals(damp.Invoke(null, new[] { previous, target, (object)(1f / 60f) }), target))
            throw new InvalidOperationException("Hangar pylon labels still tween.");
        foreach (string method in new[] { "TickSide", "MoveSelection", "OwnsStockGrid", "BuildSide" })
            RuntimeHelpers.PrepareMethod(Get("CompactHangarGrid").GetMethod(method, flags).MethodHandle);
        RuntimeHelpers.PrepareMethod(Get("HangarInitializePatch").GetMethod("Postfix", flags).MethodHandle);
        RuntimeHelpers.PrepareMethod(plugin.GetType("DawnVisualPack.HangarIntegration", true)
            .GetMethod("Update", flags).MethodHandle);
        RuntimeHelpers.PrepareMethod(Get("CompactHangarGrid").GetConstructors(flags).Single(c => !c.IsStatic).MethodHandle);
        RuntimeHelpers.PrepareMethod(Get("WeaponPicker").GetMethod("Build", flags).MethodHandle);
        RuntimeHelpers.PrepareMethod(Get("WeaponPicker").GetMethod("BuildRow", flags).MethodHandle);
        var rowLayout = plugin.GetType("DawnVisualPack.HangarWeaponRow", true);
        var fit = rowLayout.GetMethod("FitDetail", flags);
        var detailBudget = rowLayout.GetMethod("DetailBudget", flags);
        var attach = rowLayout.GetMethod("Attach", flags);
        var hook = Get("HangarList").GetField("FitWeaponPopup", flags);
        Delegate.CreateDelegate(hook.FieldType, attach);
        RuntimeHelpers.PrepareMethod(attach.MethodHandle);
        RuntimeHelpers.PrepareMethod(rowLayout.GetMethod("OnRectTransformDimensionsChange", flags).MethodHandle);
        // Synthetic monospace widths and masses, not game data. Exercise both
        // the long guidance/range combination and the narrow-canvas fallback.
        foreach (float scale in new[] { 0.8f, 1f, 1.5f, 2f })
        {
            Func<string, float> measure = text => text.Split('\n').Max(line => line.Length) * 7f * scale;
            string Fit(string text, float width) => (string)fit.Invoke(null, new object[] { text, width * scale, measure });
            const string alm = "INS / Opt.  ·  1000km  ·  12345kg";
            const string normal = "Optical  ·  250km  ·  2525kg";
            // Reproduce the 852px popup with its icon, gutter and star at 1.5x.
            float budget = (float)detailBudget.Invoke(null, new object[] {
                (568f - 112f - 8f - 38f) * scale, 72f * scale, 2.4f * scale });
            float oldWidth = (568f * 0.38f - 8f - 38f) * scale;
            if (measure(alm) <= oldWidth || measure(alm) > budget || budget + 72f * scale > 410f * scale)
                throw new InvalidOperationException("Weapon popup did not reclaim the unused name space.");
            if (Fit(alm, 305) != alm || Fit(normal, 210) != normal ||
                Fit(alm, 210) != "INS / Opt. · 1000km · 12345kg" ||
                Fit(alm, 160) != "INS / Opt. · 1000km\n12345kg" ||
                Fit("INS / Opt.  ·  100km  ·  987kg", 160) != "INS / Opt. · 100km\n987kg" ||
                Fit("INS / Opt.  ·  280km  ·  2345lb", 160) != "INS / Opt. · 280km\n2345lb" ||
                Fit("Very long guidance name  ·  1000km  ·  12345kg", 90) != "… · 1000km\n12345kg" ||
                Fit(alm, 72) != "… · 1000km\n12345kg" ||
                Fit(alm, 60) != "…\n12345kg" ||
                Fit("1000kg", 80) != "1000kg")
                throw new InvalidOperationException("Weapon popup lost detail or truncated a weight.");
        }
        Console.WriteLine("Weapon popup detail layout: original, compact, two lines and units passed at four scales.");
        var pylonBuild = Get("PylonMarkers").GetNestedTypes(flags).Single(t => t.Name.StartsWith("<Build>d__"));
        RuntimeHelpers.PrepareMethod(pylonBuild.GetMethod("MoveNext", flags).MethodHandle);
        foreach (string method in new[] { "Draw", "PlaceNear" })
            RuntimeHelpers.PrepareMethod(Get("PylonMarkers").GetMethod(method, flags).MethodHandle);

        var policy = plugin.GetType("DawnVisualPack.HangarPylonPlacement", true);
        var resolve = policy.GetMethod("ResolveSide", flags);
        object Side(float x, float y, object old) => resolve.Invoke(null, new[] { (object)x, y, 1f, old });
        object SideValue(string name) => Enum.Parse(resolve.ReturnType, name);
        object side = Side(1f, 1f, SideValue("None"));
        for (int i = 0; i < 30; i++) side = Side(i % 2 == 0 ? -22f : 22f, i % 2 == 0 ? -9f : 9f, side);
        if (!Equals(side, SideValue("Above")) || !Equals(Side(-55f, 1f, side), SideValue("Left")) ||
            !Equals(Side(1f, -28f, side), SideValue("Below")))
            throw new InvalidOperationException("Near-pylon labels must keep a centre placement until a significant movement.");

        var slotType = Get("PylonMarkers").GetNestedType("Slot", flags);
        object slot = Activator.CreateInstance(slotType, true);
        var column = policy.GetMethod("UseLeftColumn", flags);
        bool OnLeft(float x) => (bool)column.Invoke(null, new[] { (object)x, 0f, 1f, slot });
        if (!OnLeft(-1f) || !OnLeft(5f) || !OnLeft(-5f) || OnLeft(35f) || OnLeft(-5f))
            throw new InvalidOperationException("The side columns must preserve the per-slot side across centre jitter.");

        var place = policy.GetMethod("PlaceNear", flags);
        var obstacles = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(box));
        var placed = Activator.CreateInstance(obstacles.GetType());
        var safe = MakeBox(0f, 0f, 700f, 400f);
        var nearBox = slotType.GetField("NearBox", flags);
        slotType.GetField("Side", flags).SetValue(slot, side);
        bool Place(float x) => (bool)place.Invoke(null, new[] { MakeBox(x, 150f, 158f, 38f), safe, safe, obstacles, placed, 4f, slot });
        object MakeBox(float x, float y, float width, float height) => constructor.Invoke(new object[] { x, y, width, height });
        if (!Place(200f)) throw new InvalidOperationException("The first pylon label could not be placed.");
        object lastBox = nearBox.GetValue(slot);
        slotType.GetField("NearPlaced", flags).SetValue(slot, true);
        if (!Place(215f) || !Equals(nearBox.GetValue(slot), lastBox))
            throw new InvalidOperationException("A small preview movement needlessly moved a near-pylon label.");
        obstacles.Add(MakeBox(198f, 147f, 30f, 42f));
        if (!Place(215f) || Equals(nearBox.GetValue(slot), lastBox) ||
            !Place(265f) || Equals(nearBox.GetValue(slot), lastBox))
            throw new InvalidOperationException("A near-pylon label must relocate when its previous position is blocked.");
        Console.WriteLine("Hangar: resolved the default accent and compiled all three UI build paths without UI Plus settings.");
        Console.WriteLine("Hangar: six localized controls, master disabled by default, saved subsettings preserved and closed gates verified.");
        Console.WriteLine("Hangar: live aircraft layout and sidebar hooks compiled.");
        Console.WriteLine("Hangar: both pylon modes resist centre jitter, keep valid positions, and relocate when blocked.");
    }

    static void CheckRainLightTransition(Assembly plugin, Assembly core)
    {
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Public;
        var transition = plugin.GetType("DawnVisualPack.RainLightTransition", true);
        var blend = transition.GetMethod("Step", flags | BindingFlags.Static)
            .CreateDelegate<Func<float, float, float, float>>();
        var neutral = transition.GetMethod("PreserveHue", flags | BindingFlags.Static)
            .CreateDelegate<Func<Color, Color, Color>>();
        Color baseline = new Color(0.6f, 0.5f, 0.4f, 1f);
        Color target = new Color(0.15f, 0.48f, 0.22f, 1f);
        var filtered = neutral(baseline, target);
        if (!(filtered.r > filtered.g && filtered.g > filtered.b) ||
            Math.Abs(Luma(filtered) - Luma(target)) > 0.00001f ||
            !neutral(baseline, baseline).Equals(baseline))
            throw new InvalidOperationException("Rain atmosphere changed the native hue or desired brightness.");
        float first = blend(1f, 0.4f, 1f / 60f);
        if (!(first > 0.98f && first < 1f) || blend(first, 0.4f, 0f) != first ||
            blend(1f, 0.4f, 7f) != blend(1f, 0.4f, 0.1f) ||
            Math.Abs(Ease(30) - Ease(120)) > 0.00001f)
            throw new InvalidOperationException("Rain atmosphere transitions do not have a stable frame-rate-independent response.");

        var atmosphere = core.GetType("BoscaliSummer.Features.Weather.Visuals.RainAtmosphere", true);
        var slot = atmosphere.GetNestedType("Slot", flags);
        var track = slot.GetMethod("Track", flags | BindingFlags.Instance);
        var write = slot.GetMethod("WriteWeatherValue", flags | BindingFlags.Instance);
        var native = slot.GetField("Base");
        var written = slot.GetField("Written");
        var sample = Activator.CreateInstance(slot);
        var handler = slot.GetField("Blend", flags | BindingFlags.Static);
        handler.SetValue(null, (Func<float, float, float>)((previous, next) => blend(previous, next, 1f / 60f)));
        try
        {
            track.Invoke(sample, new object[] { 1f, false });
            write.Invoke(sample, new object[] { 0.4f, false });
            float applied = (float)written.GetValue(sample);
            track.Invoke(sample, new object[] { applied, true });
            if (applied != first || !Equals(native.GetValue(sample), 1f))
                throw new InvalidOperationException("Rain atmosphere treated its own write as a native baseline.");
            track.Invoke(sample, new object[] { 0.8f, true });
            if (!Equals(native.GetValue(sample), 0.8f) || !Equals(written.GetValue(sample), applied))
                throw new InvalidOperationException("Native lighting changes must preserve transition history.");
            for (int i = 0; i < 240; i++) write.Invoke(sample, new object[] { 0.4f, true });
            if (Math.Abs((float)written.GetValue(sample) - 0.8f) > 0.001f)
                throw new InvalidOperationException("Rain atmosphere did not fade back to native lighting.");
            // Compile the edited caller without touching live Unity RenderSettings.
            RuntimeHelpers.PrepareMethod(atmosphere.GetMethod("Apply", flags | BindingFlags.Instance).MethodHandle);
        }
        finally { handler.SetValue(null, null); }
        var colourSlot = atmosphere.GetNestedType("ColorSlot", flags);
        var colourSample = Activator.CreateInstance(colourSlot);
        var colourHandler = colourSlot.GetField("Blend", flags | BindingFlags.Static);
        colourHandler.SetValue(null, (Func<Color, Color, Color, Color>)((previous, source, next) => neutral(source, next)));
        try
        {
            colourSlot.GetMethod("Track", flags | BindingFlags.Instance).Invoke(colourSample, new object[] { baseline, false });
            colourSlot.GetMethod("WriteWeatherValue", flags | BindingFlags.Instance).Invoke(colourSample, new object[] { target, false });
            if (!Equals(colourSlot.GetField("Written").GetValue(colourSample), filtered))
                throw new InvalidOperationException("The edited rain colour slot did not apply the hue filter.");
        }
        finally { colourHandler.SetValue(null, null); }
        Console.WriteLine("Rain atmosphere: preserves hue and luminance, blends across frame rates, tracks native updates without feedback, and fades to clear.");

        float Ease(int fps)
        {
            float result = 1f;
            for (int i = 0; i < fps; i++) result = blend(result, 0.4f, 1f / fps);
            return result;
        }

        static float Luma(Color c) => c.r * 0.2126f + c.g * 0.7152f + c.b * 0.0722f;
    }

    static void CheckMissileLines(Assembly plugin, Assembly core)
    {
        const string hud = "BoscaliSummer.Features.Hud.";
        if (core.GetType(hud + "Runtime.MissileTracker") == null ||
            core.GetType(hud + "Presentation.HudBoard") != null)
            throw new InvalidOperationException("Missile lines require the original tracker and a standalone HUD surface.");
        var type = plugin.GetType("DawnVisualPack.MissileLinesOverlay", true);
        var estimate = type.GetMethod("ImpactSeconds", BindingFlags.NonPublic | BindingFlags.Static);
        var distance = new Vector3(910f, 0f, 0f);
        Check(new Vector3(200f, 190f, 0f), 5);
        Check(new Vector3(6f, 0f, 0f), 99);
        Check(new Vector3(5f, 100f, 0f), -1);
        Check(new Vector3(-12f, 0f, 0f), -1);
        Console.WriteLine("Missile lines: original tracker present, standalone HUD, impact estimate rounds up, caps at 99, hides for non-closing targets.");

        void Check(Vector3 velocity, int seconds)
        {
            if (!Equals(estimate.Invoke(null, new object[] { distance, velocity }), seconds))
                throw new InvalidOperationException("Unexpected HUD impact countdown.");
        }
    }

    static void CheckNeuralFiles(Assembly plugin, Assembly loader)
    {
        const BindingFlags helper = BindingFlags.NonPublic | BindingFlags.Static;
        const BindingFlags instance = BindingFlags.NonPublic | BindingFlags.Instance;
        string folder = Path.GetDirectoryName(Preloader);
        string missing = Path.Combine(folder, "absent-root-" + Guid.NewGuid().ToString("N"));
        var cls = plugin.GetType("DawnVisualPack.NeuralCheck", true);
        object Scan(string patchers) => cls.GetMethod("Scan", helper).Invoke(null, new object[] {missing,missing,patchers,3});
        string Summary(object scan) => (string)cls.GetProperty("Summary", instance).GetValue(scan);
        int Mask(object scan) => (int)cls.GetField("Available", instance).GetValue(scan);
        var absent = Scan(missing);
        if (Mask(absent) != 0 || !Summary(absent).Contains("0/10") || !Summary(absent).Contains(Path.Combine(missing,"DawnNeural","OptiScaler.dll")) ||
            !Summary(absent).Contains("NuclearDLSSBridge.dll") || !Summary(absent).Contains("DawnNeural.Preloader.dll") ||
            !Summary(Scan(folder)).Contains("1/10"))
            throw new Exception("Incomplete missing-component diagnostics: " + Summary(absent));
        foreach (int group in new[] {1,2,7})
        {
            var scan = Activator.CreateInstance(cls, true);
            cls.GetMethod("Check", instance).Invoke(scan, new object[] {group,Preloader,new string('0',64)});
            if (Mask(scan) != (7 & ~group) || !Summary(scan).Contains("损坏")) throw new Exception("Bad component not isolated.");
        }
        var settings = plugin.GetType("DawnVisualPack.NeuralSettings", true);
        string GPU(string name, int vendor, string api) => (string)settings.GetMethod("GraphicsInfo",helper).Invoke(null,new object[]{name,vendor,api});
        if (!GPU("RTX 5070 Ti",0x10de,"Direct3D12").Contains("原签名") ||
            !GPU("NVIDIA GeForce RTX 4080 SUPER",0x10de,"Direct3D12").Contains("65%") ||
            !GPU("NVIDIA GeForce RTX 3060 Laptop GPU",0x10de,"Direct3D12").Contains("50%") ||
            !GPU("NVIDIA RTX 5000 Ada",0x10de,"Direct3D12").Contains("核对") ||
            !GPU("AMD",0x1002,"Direct3D12").Contains("无法") || !GPU("RTX 5070",0x10de,"Direct3D11").Contains("无法"))
            throw new Exception("Incorrect graphics diagnostics.");
        var precheck = loader.GetType(cls.FullName, true);
        var early = precheck.GetMethod("Scan",helper).Invoke(null,new object[]{missing,missing,missing,2});
        string text = (string)precheck.GetProperty("Summary",instance).GetValue(early);
        if (!text.Contains("0/7") || text.Contains("nvngx_dlssnr") || !text.Contains("libxess_fg"))
            throw new Exception("Invalid XeFG dependencies: " + text);
        var sr = precheck.GetMethod("Scan",helper).Invoke(null,new object[]{missing,missing,missing,4});
        text = (string)precheck.GetProperty("Summary",instance).GetValue(sr);
        if (!text.Contains("0/5") || text.Contains("nvngx_dlssnr") || text.Contains("libxess_fg") ||
            text.Contains("libxell") || !text.Contains("nvngx_dlss.dll"))
            throw new Exception("Invalid standalone SR dependencies: " + text);
        Console.WriteLine("Render diagnostics: absent root, loader identity, corrupt shared/NR/FG components, DX11/12 and GPU messages passed.");
    }

    static void CheckNeuralProfile(Assembly plugin, ConfigFile cfg)
    {
        const string typeName = "DawnVisualPack.NeuralSettings";
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var loader = AssemblyLoadContext.Default.LoadFromAssemblyPath(Preloader);
        CheckNeuralFiles(plugin, loader);
        const BindingFlags helpers = BindingFlags.NonPublic | BindingFlags.Static;
        var find = loader.GetType("DawnNeuralPreloader", true).GetMethod("FindPlugin", helpers);
        string Find(string root) => (string)find.Invoke(null, new object[] {root});
        if (loader.GetName().Version != plugin.GetName().Version || Find(Build) != plugin.Location ||
            Find(Path.GetDirectoryName(Build)) != plugin.Location)
            throw new Exception("Neural preloader cannot locate the matching main plugin.");
        var migrate = loader.GetType("DawnNeuralPreloader", true).GetMethod("ConfigPath",helpers);
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"dawn-settings-" + Guid.NewGuid().ToString("N"))).FullName;
        var previous = Path.Combine(dir,"com.boscalivisualpack.environment.cfg");
        var migratedPath = Path.Combine(dir,"com.dawnvisualpack.environment.cfg");
        try
        {
            File.WriteAllText(previous,"[Neural]\nGenerate = true\nScale = 83\n");
            if ((string)migrate.Invoke(null,new object[]{dir}) != migratedPath || File.ReadAllText(previous) != File.ReadAllText(migratedPath))
                throw new Exception("Legacy settings migration failed.");
            File.WriteAllText(migratedPath, "keep");
            migrate.Invoke(null,new object[]{dir});
            if (File.ReadAllText(migratedPath) != "keep") throw new Exception("Migration overwrote Dawn settings.");
        }
        finally { File.Delete(previous); File.Delete(migratedPath); Directory.Delete(dir); }
        Console.WriteLine("Dawn: old settings copied once and existing new settings preserved.");
        var evidence = plugin.GetType("DawnVisualPack.NeuralEvidence", true);
        var state = Activator.CreateInstance(evidence, true);
        void Accept(string line) => evidence.GetMethod("Accept", flags).Invoke(state, new object[] {line, 1f});
        string Describe(float now) => (string)evidence.GetMethod("Describe", flags).Invoke(state, new object[] {now,true,true,7});
        if (Describe(1f).Contains("已执行") || Describe(1f).Contains("运行 3 倍")) throw new Exception("Library presence alone is insufficient.");
        Accept("native::LogFpsAfterChange FPS: game 48, shown 48 (NR on, frame generation XeFG x3; frame generation not running)");
        if (!Describe(1f).Contains("未运行") || Describe(1f).Contains("已执行")) throw new Exception("Requested mode misreported as live.");
        Accept("DlssNr_Dx12::Dispatch DLSS-NR running before SR: target 1706x1066");
        Accept("native::LogFpsAfterChange FPS: game 48, shown 144 (NR on, frame generation XeFG x3; frame generation running x3, model applied 75%) | BSV061");
        if (!Describe(1f).Contains("本次已执行") || !Describe(1f).Contains("运行 3 倍") || Describe(55f).Contains("运行 3 倍"))
            throw new Exception("Runtime evidence display or expiry failed.");
        Accept("native::LogFpsAfterChange FPS: game 48, shown 100 (NR on, frame generation XeFG x3; frame generation on and off)");
        if (!Describe(1f).Contains("有中断")) throw new Exception("Missing frame generation interruption.");
        Accept("XeFG_Dx12::Deactivate SetEnabled: false, result: XEFG_SWAPCHAIN_RESULT_SUCCESS (0)");
        if (!Describe(1f).Contains("已暂停")) throw new Exception("Stale generation state.");
        var logDir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"dawn-log-" + Guid.NewGuid().ToString("N"))).FullName;
        var logPath = Path.Combine(logDir, "LastDX12.log");
        try
        {
            void Save(object source) => evidence.GetMethod("SaveLastScene", flags).Invoke(source, new object[] {logDir});
            void Remember(int n, string s) => evidence.GetMethod("Remember", flags).Invoke(state, new object[] {n, s, "云层运动"});
            Remember(0,"idle");
            Save(state);
            if (File.Exists(logPath)) throw new Exception("Recorded an idle session.");
            Remember(15,"active");
            Remember(15,"stale");
            Save(state);
            Save(Activator.CreateInstance(evidence, true));
            string snapshot = File.ReadAllText(logPath);
            if (!snapshot.Contains("active") || !snapshot.Contains("云层运动") || snapshot.Contains("stale"))
                throw new Exception("Inactive session overwrote the last DX12 scene.");
            Console.WriteLine("DX12 snapshot: only progressing scene evaluations are saved on teardown.");
        }
        finally { File.Delete(logPath); Directory.Delete(logDir); }
        Console.WriteLine("Neural loader: flat/nested discovery, version matching, synthetic NR/XeFG display, expiry, interruption and pause verified.");
        object Bind(Assembly assembly, ConfigFile file) =>
            Activator.CreateInstance(assembly.GetType(typeName, true), flags, null, new object[] { file }, null);
        string Profile(object obj) => (string)obj.GetType().GetMethod("ToIni", flags).Invoke(obj, null);
#if PLAYER_SHARE
        const string seriesKey = "DawnVisualPack.Neural.Series";
        var temp = Path.Combine(Path.GetTempPath(), "bsv-migrate-" + Guid.NewGuid().ToString("N") + ".cfg");
        try
        {
            var hardware = loader.GetType("DawnVisualPack.NeuralHardware", true);
            hardware.GetMethod("Detect", helpers).Invoke(null, null);
            Console.WriteLine("Adapter detection: " + AppDomain.CurrentDomain.GetData(seriesKey));
            foreach (int series in new[] {30,40,50})
            {
                AppDomain.CurrentDomain.SetData(seriesKey, series);
                var cls = loader.GetType("DawnVisualPack.NeuralCheck",true);
                var missing = temp + ".absent";
                var probe = cls.GetMethod("Scan",helpers).Invoke(null,new object[]{missing,missing,missing,1});
                string summary = (string)cls.GetProperty("Summary",flags).GetValue(probe);
                if (!summary.Contains(series == 50 ? "RTX50" : "RTX3040") ||
                    summary.Contains(series == 50 ? "RTX3040" : "RTX50"))
                    throw new Exception("Wrong runtime for RTX " + series);
                foreach (string seed in new[] {
                    "[Neural]\nEnabled = true\nRender = true\nGenerate = false\n",
                    "[Neural]\nEnabled = true\nGenerate = true\nQuality = 平衡\nScale = 83\nMultiplier = 4\n",
                    "[Neural]\nEnabled = true\nRender = true\nUpscale = false\nQuality = 性能\n" })
                {
                    File.WriteAllText(temp,seed);
                    var old = new ConfigFile(temp,false){SaveOnConfigSet = false};
                    string boot = Profile(Bind(loader, old));
                    var current = new ConfigFile(temp,false);
                    var bound = Bind(plugin, current);
                    current.Save();
                    var again = new ConfigFile(temp, false){SaveOnConfigSet = false};
                    if (boot != Profile(bound) || boot != Profile(Bind(loader, again)))
                        throw new Exception("Settings diverged on migration");
                    bool custom = seed.Contains("83");
                    int scale = custom ? 83 : series == 30 ? 50 : series == 40 ? 65 : 75;
                    int expectedMultiplier = custom ? 4 : series == 50 ? 3 : 2;
                    string expected = custom ? "features=6 quality=2" : seed.Contains("Upscale") ?
                        "features=1 quality=6" : "features=5 quality=3";
                    if (!boot.Contains(expected) || !boot.Contains("WorkingScale=0." + scale) ||
                        !boot.Contains("InterpolationCount=" + (expectedMultiplier-1)))
                        throw new Exception("Incorrect migration or preset for RTX " + series + " " + boot);
                }
            }
            Console.WriteLine("GPU routing: RTX 30/40 compatibility, RTX 50 signed, fresh presets, old profiles and saved SR off passed.");
        }
        finally { AppDomain.CurrentDomain.SetData(seriesKey,null); File.Delete(temp); }
#endif
        var settings = Bind(plugin, cfg);
        var early = new ConfigFile(cfg.ConfigFilePath, false) { SaveOnConfigSet = false };
        var startup = Bind(loader, early);
        var ini = Profile(startup);
#if PLAYER_SHARE
        bool Active(object obj) => (bool)obj.GetType().GetProperty("Active", flags).GetValue(obj);
        bool Off(string profile) => profile.Contains("ShowFps=false") && profile.Contains("FGOutput=nofg") &&
            profile.Contains("XeFG=false") && !profile.Contains("Enabled=true");
        foreach (string key in new[] { "Enabled", "Upscale", "Render", "Generate", "Rates" })
            foreach (var reader in new[] { cfg, early })
            {
                var entry = reader[new ConfigDefinition("Neural", key)];
                if (!Equals(entry.DefaultValue, false) || !Equals(entry.BoxedValue, false))
                    throw new Exception("Share switch not off: " + key);
            }
        if (Active(settings) || Active(startup) || !Off(ini) || ini != Profile(settings))
            throw new Exception("Share runtime active on first launch");
        var master = cfg.Bind("Neural","Enabled",false);
        var panel = cfg.Bind("Neural","Rates",false);
        var nr = cfg.Bind("Neural","Render",false);
        var fg = cfg.Bind("Neural","Generate",false);
        var sr = cfg.Bind("Neural","Upscale",false);
        nr.Value = fg.Value = panel.Value = sr.Value = true;
        early.Reload();
        if (Active(startup) || !Off(Profile(startup))) throw new Exception("Master switch bypassed");
        master.Value = true;
        early.Reload();
        if (!Active(startup) || !Profile(startup).Contains("ShowFps=true"))
            throw new Exception("Share opt-in failed");
        panel.Value = false;
        early.Reload();
        ini = Profile(startup);
        if (!ini.Contains("ShowFps=false") || !Active(startup)) throw new Exception("Panel switch coupled to renderer");
        Console.WriteLine("Player share: renderer master, DLSS-NR, XeFG and FPS panel default off. Opt-in and master gating passed.");
#endif
        if (ini != Profile(settings) || !ini.Contains("FGOutput=xefg") || !ini.Contains("InterpolationCount=2") ||
            !ini.Contains("RunBeforeSR=true") || !ini.Contains("XeFG=true") || !ini.Contains("ResourceFlip=false"))
            throw new Exception("Neural startup defaults differ from the F1 profile.");
        const string maskKey = "DawnVisualPack.Neural.Available";
        try
        {
            for (int mask = 0; mask < 8; mask++)
            {
                AppDomain.CurrentDomain.SetData(maskKey, mask);
                string partial = Profile(startup).Replace("\r", "");
                if (Profile(settings).Replace("\r", "") != partial ||
                    partial.Contains("[DlssNr]\nEnabled=true") != ((mask & 1) != 0) ||
                    partial.Contains("FGOutput=xefg") != ((mask & 2) != 0) ||
                    !partial.Contains("quality=" + ((mask & 4) != 0 ? "3" : "6")) ||
                    (bool)startup.GetType().GetProperty("Active", flags).GetValue(startup) != (mask != 0))
                    throw new Exception("Unsafe fallback profile " + mask);
            }
        }
        finally { AppDomain.CurrentDomain.SetData(maskKey, null); }
        if (Profile(settings) != ini) throw new Exception("Fallback altered user preferences.");
        var detailed = cfg.Bind("Neural", "DetailedLog", false);
        if (detailed.Value || !ini.Contains("LogLevel=2"))
            throw new Exception("Verbose render logging must be opt-in.");
        detailed.Value = true;
        early.Reload();
        if (Profile(startup) != Profile(settings) || !Profile(startup).Contains("LogLevel=1"))
            throw new Exception("Render logging level not applied on startup.");
        detailed.Value = false;
        var multiple = cfg.Bind("Neural", "Multiplier", 3);
        for (int value = 2; value <= 6; value++)
        {
            multiple.Value = value;
            early.Reload();
            ini = Profile(startup);
            if (!ini.Contains("InterpolationCount=" + (value - 1)) || ini != Profile(settings))
                throw new Exception("XeFG multiplier did not survive restart.");
        }
        multiple.Value = 3;
        var render = cfg.Bind("Neural", "Render", true);
        var generate = cfg.Bind("Neural", "Generate", true);
        var upscale = cfg.Bind("Neural", "Upscale", true);
        for (int bits = 0; bits < 8; ++bits)
        {
            render.Value = (bits & 1) != 0;
            generate.Value = (bits & 2) != 0;
            upscale.Value = (bits & 4) != 0;
            early.Reload();
            string profile = Profile(startup).Replace("\r", "");
            if (Profile(settings) != Profile(startup) ||
                !profile.Contains("features=" + bits + " quality=" + (upscale.Value ? 3 : 6)) ||
                profile.Contains("[DlssNr]\nEnabled=true") != render.Value ||
                profile.Contains("FGOutput=xefg") != generate.Value ||
                (bool)startup.GetType().GetProperty("Active",flags).GetValue(startup) != (bits != 0))
                throw new Exception("Inconsistent independent renderer switches " + bits);
        }
        upscale.Value = false;
        render.Value = generate.Value = false;
        early.Reload();
        if ((bool)startup.GetType().GetProperty("Active", flags).GetValue(startup) ||
            !Profile(startup).Contains("FGOutput=nofg"))
            throw new Exception("Disabled profile still requests a rendering backend.");
#if PLAYER_SHARE
        master.Value = false;
#else
        render.Value = generate.Value = upscale.Value = true;
#endif
        Console.WriteLine("Independent SR: all eight SR/NR/FG combinations, native resolution fallback and standalone dependencies passed.");
        var frame = plugin.GetType("DawnVisualPack.NeuralBridge+Frame", true);
        if (System.Runtime.InteropServices.Marshal.SizeOf(frame) != 544)
            throw new Exception("Native frame structure layout mismatch.");
        Console.WriteLine("Neural settings: F1 and preloader match, 2x-6x and off, frame layout 544 bytes.");
    }

    static Assembly Resolve(AssemblyLoadContext ctx, AssemblyName name)
    {
        foreach (var dir in new[]
        {
            Path.Combine(Game, @"NuclearOption_Data\Managed"),
            Path.Combine(Game, @"BepInEx\core"),
            CmDir,
            Build
        })
        {
            var p = Path.Combine(dir, name.Name + ".dll");
            if (File.Exists(p)) return ctx.LoadFromAssemblyPath(p);
        }
        return null;
    }

    static bool HasChinese(string s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        foreach (var c in s) if (c >= 0x4E00 && c <= 0x9FFF) return true;
        return false;
    }
}

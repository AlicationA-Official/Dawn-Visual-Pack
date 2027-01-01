// F1 / BepInEx Configuration Manager settings for the Visual Pack.
//
// The pack binds its own entries before constructing the trimmed core settings objects.
// The core constructors then reuse the existing ConfigEntry objects (ConfigFile.Bind returns
// the entry that is already present), so their quality/seed event wiring stays intact while
// the display metadata, grouping and ranges come from this file.
//
// No ConfigurationManager assembly is referenced: the tag object below is recognised by
// Configuration Manager 19.1 by its type name, and the other tags are standard
// System.ComponentModel attributes. The pack remains fully usable from the .cfg file alone.
using System;
using System.ComponentModel;
using BepInEx.Configuration;
using BoscaliSummer.Features.Effects.Configuration;
using BoscaliSummer.Features.Effects.NightVision;
using BoscaliSummer.Features.Immersion.Configuration;
using BoscaliSummer.Features.Weather.Configuration;
using BoscaliSummer.Features.Weather.Domain;
using BoscaliSummer.Features.Weather.Visuals;
using UIPlus.Hangar;

namespace DawnVisualPack
{
    // Field names and types intentionally match ConfigurationManager.SettingEntryBase properties.
    // Configuration Manager 19.1 copies public fields from a tag whose type name is
    // "ConfigurationManagerAttributes" (see SetFromAttributes), without any compile-time reference.
    public sealed class ConfigurationManagerAttributes
    {
        public int Order;
        public bool? IsAdvanced;
        public bool? Browsable;
        public bool? ShowRangeAsPercent;
        public Action<ConfigEntryBase> CustomDrawer;
    }

    public enum CloudEdgeMode { 原版, 精细, 超精细, 兼容, 均衡 }
    public enum CloudBudget { 原版, 均衡, 性能 }
    public enum OceanQuality { 性能, 均衡, 精细 }

    public enum WeatherCommand
    {
        无,
        继续任务天气,
        重生成云层,
        晴朗,
        少云,
        多云,
        阴天,
        持续降雨,
        雷暴,
        海雾,
        锋面过境
    }

    internal sealed class PluginConfig
    {
        const string SectionGeneral = "General";
        const string SectionWeather = "Weather";
        const string SectionImmersion = "Immersion";

        // Display categories only. Configuration sections and keys stay stable.
        internal const string CatGeneral = "常规";
        const string CatWeather = "天气控制与风场";
        const string CatClouds = "体积云与性能诊断";
        const string CatSky = "天空与大气";
        const string CatPrecip = "降水与海洋";
        const string CatBeauty = "环境美化";
        const string CatAir = "飞行特效";
        const string CatCinematic = "电影效果与夜视仪";
        const string CatHud = "地形网格与平视显示";

        public readonly ConfigEntry<bool> Enabled;
        public readonly ConfigEntry<WeatherCommand> WeatherCommandEntry;
        public readonly ConfigEntry<bool> CloudShadowsEnabled;
        public readonly ConfigEntry<CloudEdgeMode> CloudEdges;
        public readonly ConfigEntry<CloudBudget> CloudMarch, CloudShadow;
        public readonly ConfigEntry<bool> CloudDiagnostics;
        internal string CloudReport;
        string lastReport;
        internal string localizedReport;
        internal string LocalizedCloudReport()
        {
            if (lastReport != CloudReport || localizedReport == null)
                localizedReport = MenuText.Report(lastReport = CloudReport);
            return localizedReport;
        }
        UnityEngine.GUIStyle cloudLabel;
        public readonly ConfigEntry<float> ShaftStrength, ShaftReach, ShaftSoftness, ShaftOcclusion;
        internal ConfigEntry<float> CloudRelief, CloudLighting, RegionalClouds, SkyScattering, DistanceHaze;
        internal ConfigEntry<bool> OceanLightingEnabled, OceanSkyEnabled, OceanFftEnabled;
        internal ConfigEntry<float> OceanReflection, OceanSun, OceanRoughness, OceanColour;
        internal ConfigEntry<float> OceanSaturation, OceanScale, OceanRipples, OceanFoam;
        internal ConfigEntry<float> OceanStormGain;
        internal ConfigEntry<OceanQuality> OceanReflectionQuality;
        public readonly ConfigEntry<bool> WorldDetailEnabled, TerrainReuse, VaporBudget, AuxiliaryClouds;
        public readonly WeatherSettings Weather;
        public readonly ImmersionSettings Immersion;
        public readonly EffectsSettings Effects;
        public CinematicSettings Cinematic => Effects.Cinematic;
        public readonly ConfigEntry<bool> CinematicCamera;
        public readonly ConfigEntry<bool> MissileLines;
        internal ConfigEntry<float> ConeBrightness, ConeDensity, ConeSoftness;
        internal ConfigEntry<bool> WingtipEnabled, WingtipHighG;
        internal ConfigEntry<float> WingtipDensity, WingtipWidth, WingtipLife;
        public readonly ConfigEntry<bool> HangarEnabled;
        public readonly ConfigEntry<HangarListStyle> AircraftList;
        public readonly ConfigEntry<bool> WeaponPickerEnabled;
        public readonly ConfigEntry<WeaponPickerStyle> WeaponPickerLayout;
        public readonly ConfigEntry<WeaponSlotStyle> PylonDisplay;
        public readonly ConfigEntry<PylonLabelStyle> PylonLabels;
        public readonly ConfigEntry<string> FoldedHangarRanks;
        public readonly ConfigEntry<bool> TerrainGridEnabled;
        public readonly ConfigEntry<float> TerrainGridOpacity;
        public readonly ConfigEntry<float> TerrainGridGlow;
        public readonly ConfigEntry<float> TerrainGridRadius;
        public readonly ConfigEntry<bool> TerrainGridOutline;
        public readonly ConfigEntry<float> TerrainGridWidth;
        public readonly ConfigEntry<string> TerrainGridColour;
        public readonly TerrainGridShortcut TerrainGridKey;
        internal readonly NeuralSettings Neural;
        internal readonly PackTools Tools;
        internal readonly MenuText Language;

        public PluginConfig(ConfigFile config)
        {
            // All entries are bound unconditionally. Turning the master switch off therefore
            // still leaves every option discoverable and editable from F1.
            Enabled = BindBool(config, SectionGeneral, "Enabled", true,
                "总开关",
                "美化包总开关。关闭后立即卸载天气与纯美化运行时；天气关闭会恢复游戏原生天气。关闭时本页所有设置仍可修改，再次开启会重新安装。",
                CatGeneral, 0);

            Neural = new NeuralSettings(config);
            BindWeather(config);
            // The trimmed core constructor only binds entries it still owns; legacy ConsoleKey
            // binds are stripped. Every entry above is reused, preserving the original keys.
            Weather = new WeatherSettings(config);

            BindImmersion(config);
            // Only the retained environment keys are bound before this constructor runs; the
            // ctor's removed bind blocks no longer create the old cockpit/audio/key entries.
            Immersion = new ImmersionSettings(config);

            BindCinematic(config);
            BindEnum(config, "QoL", "NightVisionLook", NvgLook.Vanilla,
                "夜视模式",
                "原生绿磷沿用游戏效果。白磷使用自适应增益。融合夜视在白磷基础上为热源叠加琥珀色轮廓。可在夜视开启时切换。",
                CatCinematic, 5);
            Effects = new EffectsSettings(config);
            const string hangar = "机库";
            HangarEnabled = BindBool(config, "Hangar", "Enabled", false,
                "机库美化总开关", "统一控制飞机列表、武器选择器和挂点标记。关闭时恢复原版界面，保留各项设置。", hangar, 100);
            AircraftList = BindEnum(config, "Hangar", "HangarListStyle", HangarListStyle.SideListRank,
                "飞机列表", "选择原版列表、紧凑网格或按等级分组的侧栏。可在机库打开时切换。", hangar, 90);
            WeaponPickerEnabled = BindBool(config, "Hangar", "WeaponPicker", true,
                "武器选择器", "点击挂点时显示可搜索、分类和收藏的武器列表。关闭可使用原版下拉框。", hangar, 80);
            WeaponPickerLayout = BindEnum(config, "Hangar", "WeaponPickerStyle", WeaponPickerStyle.Popup,
                "武器选择器样式", "在紧凑弹窗和带详情的完整浏览器之间切换。下次打开武器选择时生效。", hangar, 75);
            PylonDisplay = BindEnum(config, "Hangar", "WeaponSlots", WeaponSlotStyle.Hybrid,
                "武器栏与挂点标记", "选择原版武器栏、同时显示武器栏与挂点，或优先使用机体上的可点击挂点。", hangar, 70);
            PylonLabels = BindEnum(config, "Hangar", "PylonLabels", PylonLabelStyle.NearPylons,
                "挂点标签位置", "挂点标签可贴近挂点或排列在机体两侧。", hangar, 65);
            FoldedHangarRanks = config.Bind("Hangar", "FoldedRankGroups", "",
                new ConfigDescription("机库等级分组的折叠状态。", null,
                    new ConfigurationManagerAttributes { Browsable = false }));
            MissileLines = BindBool(config, "HUD", "MissileLines", true,
                "导弹连线", "为本机发射的导弹显示方向箭头、目标虚线和预计命中时间。修改立即生效。",
                CatHud, 100);
            CinematicCamera = BindBool(config, "Autopilot", "CinematicCamera", true,
                "电影镜头",
                "开启时，使用游戏的切换视角操作可进入电影视角。关闭时，从外部轨道视角直接切回座舱。",
                CatCinematic, 10);

            const string grid = "TerrainGrid";
            TerrainGridEnabled = BindBool(config, grid, "Enabled", false,
                "显示地形网格", "在座舱视野中绘制地表轮廓。需要有可用的地图高度数据。", CatHud, 90);
            TerrainGridOpacity = BindFloat(config, grid, "Opacity", 0.55f, 0f, 3f,
                "网格强度", "0 为完全透明，1 是旧版上限，最高可调至旧版上限的三倍。净空较小的地形会更亮。", CatHud, 80);
            TerrainGridGlow = BindFloat(config, grid, "Glow", 0.25f, 0f, 1f,
                "线条柔光", "在线条周围增加逐渐变淡的光晕。0 关闭柔光。", CatHud, 75);
            TerrainGridRadius = BindFloat(config, grid, "RadiusKm", 8f, 0.8f, 20f,
                "圆柱扫描半径（公里）", "以本机为中心，按水平距离限制扫描范围。描出视线中的山脊，并隐藏受地形遮挡的网格。", CatHud, 72);
            TerrainGridOutline = BindBool(config, grid, "RidgeOutline", true,
                "山脊描边", "用细线勾勒连续的可见山脊。关闭时仍保留网格的背坡遮挡。", CatHud, 71);
            TerrainGridWidth = BindFloat(config, grid, "LineWidth", 1f, 0.5f, 4f,
                "线条粗细", "调整线条的参考像素宽度。镜头透视会影响实际显示宽度。", CatHud, 70);
            TerrainGridColour = config.Bind(grid, "Colour", TerrainGridGeometry.DefaultColour,
                Desc("网格颜色", "输入六位十六进制颜色，例如 #26B5ED。输入无效时沿用上一次有效颜色。", CatHud, 60, false));
            TerrainGridKey = new TerrainGridShortcut();
            TerrainGridKey.Bind(config.Bind(grid, "ToggleKey", "",
                Desc("开关快捷键", "点击录入单键，或输入一个键名后保存。默认未绑定。F1 和 Esc 留给设置菜单。", CatHud, 50, false,
                    drawer: TerrainGridKey.Draw)));

            WeatherCommandEntry = BindEnum(config, SectionWeather, "WeatherCommand", WeatherCommand.无,
                "立即执行天气操作",
                "主机在任务中使用，执行后回到「无」。晴朗、少云、多云和阴天不降水。持续降雨和雷暴随高度变化。选择「继续任务天气」解除手动控制。",
                CatWeather, 95);
            WeatherCommandEntry.Value = WeatherCommand.无;
            CloudEdges = BindEnum(config, SectionWeather, "NativeCloudEdges", CloudEdgeMode.均衡,
                "原版云海交界精度",
                "仅原版体积云。均衡、精细、超精细的主视图采样间距上限为 8、6、4 像素。超精细开销较高。海平线有方块时可试精细。兼容会关闭云深度和局部雾霭，可能影响透明物体遮挡。",
                CatClouds, 80);
            CloudMarch = BindEnum(config, SectionWeather, "NativeCloudMarch", CloudBudget.均衡,
                "原版云光线步进", "远离云层时逐渐增大采样步长。性能档节省更多采样，远云细节可能减少。穿云时恢复原步长。各档均逐帧绘制。", CatClouds, 79);
            CloudShadow = BindEnum(config, SectionWeather, "NativeCloudShadow", CloudBudget.均衡,
                "原版云影刷新", "天气稳定时适当延长地面云影的整图检查间隔。性能档间隔更长。保留相机附近的局部更新和游戏强制刷新。", CatClouds, 78);
            CloudLighting = BindFloat(config, SectionWeather, "CloudLighting", .8f, 0f, 1f,
                "云层光照增强", "抑制白天云顶高光，增强云内明暗与逆光层次。零恢复原版光照。", CatClouds, 90);
            CloudRelief = BindFloat(config, SectionWeather, "CloudRelief", .7f, 0f, 1f,
                "云团立体感", "调整原版云的垂直轮廓和边缘侵蚀。零恢复原有形态。", CatClouds, 89);
            RegionalClouds = BindFloat(config, SectionWeather, "RegionalClouds", .5f, 0f, 1f,
                "分区云隙", "在原版体积云中形成区域性晴空，支持自动天气和手动少云、多云及阴天。优先保留原版爆炸效果。零关闭。", CatClouds, 88);
            SkyScattering = BindFloat(config, SectionWeather, "SkyScattering", .7f, 0f, 1f,
                "天空散射", "按太阳高度、海拔与天气调整天空、云层环境光和海面天空倒影，高空收紧太阳光晕。零关闭。", CatSky, 40);
            DistanceHaze = BindFloat(config, SectionWeather, "DistanceHaze", .6f, 0f, 1f,
                "远景空气透视", "让远山和地平线随海拔、当地能见度和降雨渐变。零保留游戏的距离雾。", CatSky, 39);
            CloudDiagnostics = BindBool(config, SectionWeather, "NativeCloudDiagnostics", false,
                "原版云性能诊断", "在任务中每 10 秒汇总一次各通道开销，详细数据写入游戏模组日志。计时会带来少量额外开销，比较完成后可关闭。", CatClouds, 77);
            config.Bind(SectionWeather, "NativeCloudReport", "", Desc("原版云诊断结果",
                "图形处理器计时由游戏提供。无法获取时仅显示已测得的数据。主视图和辅助视图分别统计。",
                CatClouds, 76, false, drawer: _ =>
                {
                    cloudLabel ??= new UnityEngine.GUIStyle(UnityEngine.GUI.skin.label) { wordWrap = true, richText = false };
                    UnityEngine.GUILayout.Label(!CloudDiagnostics.Value ? MenuText.T("诊断已关闭") :
                        LocalizedCloudReport() ?? MenuText.T("等待任务内的原版体积云"), cloudLabel, UnityEngine.GUILayout.ExpandWidth(true));
                }));
            ShaftStrength = BindFloat(config, SectionWeather, "ShaftStrength", 1f, 0f, 2f,
                "光束强度", "只调整太阳光束的附加亮度。1 为标准强度，0 隐藏光束。", CatSky, 31);
            ShaftReach = BindFloat(config, SectionWeather, "ShaftReach", 0.78f, 0.05f, 1f,
                "光束扩散范围", "控制光束沿太阳方向延伸的距离。较小的值让光束更集中。", CatSky, 30);
            ShaftSoftness = BindFloat(config, SectionWeather, "ShaftSoftness", 0.5f, 0f, 1f,
                "光束柔和度", "调节太阳周围的光晕大小与光束边缘的平滑程度。", CatSky, 29);
            ShaftOcclusion = BindFloat(config, SectionWeather, "ShaftOcclusion", 1f, 0f, 1f,
                "云层遮挡强度", "1 使用云层实际遮挡，减小后允许更多光束穿过云层。仅影响光束，不改变云层本身。", CatSky, 28);
            CloudShadowsEnabled = BindBool(config, SectionWeather, "CloudShadowsEnabled", true,
                "低配体积云投影",
                "控制低配体积云投射到地面和水面的动态云影。原版体积云使用游戏自身的云影。",
                CatClouds, 55);
            TerrainReuse = BindBool(config, SectionImmersion, "TerrainReuse", true,
                "植被窗口复用", "在地形网格边界附近避免反复烘焙植被。保留爆炸、地形变更和坐标重置刷新。", CatBeauty, 82);
            VaporBudget = BindBool(config, SectionImmersion, "VaporBudget", true,
                "原版水汽优化", "跳过不可见的跨音速曲线更新和本包已替换的粒子发射，保留原版水汽强度。", CatAir, 41);
            AuxiliaryClouds = BindBool(config, SectionWeather, "AuxiliaryClouds", true,
                "辅助相机云层优化", "小尺寸辅助画面远离云层时减少步进采样。保留高倍变焦和仪表刷新率。原版步进档不生效。", CatClouds, 76);
            WorldDetailEnabled = BindBool(config, SectionImmersion, "WorldDetailEnabled", Immersion.UnderbrushEnabled.Value,
                "近景细节",
                "近处灌木、岩石和倒木等细节。关闭只停止近景细节，不影响树林变化和林下植被。需要开启纯美化总开关。",
                CatBeauty, 83);

            WeatherCloudShadows.CloudShadowsEnabled = CloudShadowsEnabled.Value;
            CloudShadowsEnabled.SettingChanged += (_, __) =>
                WeatherCloudShadows.CloudShadowsEnabled = CloudShadowsEnabled.Value;
            Tools = new PackTools(this, config);
            config.Bind(SectionGeneral, "Presets", "", Desc("画质预设",
                "点击后应用一次。调整云层采样、云影、海面反射、FFT 海浪与近景细节。保留云层模式、天气和神经渲染选项。性能档关闭 FFT 海浪。", CatGeneral, -1, false, drawer: Tools.DrawPresets));
            config.Bind(SectionGeneral, "Tools", "", Desc("拂晓 " + VisualPackPlugin.Version + " 早测",
                "诊断仅保存到 BepInEx 文件夹，含显卡、渲染状态和本次拂晓警告摘要。恢复默认会备份配置并重置拂晓所有选项，包括快捷键和神经渲染。重启后全部生效。", CatGeneral, -2, false, drawer: Tools.DrawTools));
            Language = new MenuText(config);
        }

        static void BindCinematic(ConfigFile config)
        {
            const string section = "Effects";
            BindBool(config, section, "CinematicEnabled", false,
                "电影调色", "启用原版电影调色。保留游戏自动曝光与过载黑视，夜视时自动暂停。",
                CatCinematic, 90);
            BindEnum(config, section, "CinematicLook", CinematicLook.Atmospheric,
                "调色风格", "氛围风格随光照与天气变化。写实风格调色更轻。战术风格的冷色阴影和灯光辉光更明显。",
                CatCinematic, 80);
            BindFloat(config, section, "CinematicStrength", 0.65f, 0f, 1f,
                "调色强度", "控制电影效果的整体强度。0 恢复游戏原生画面。",
                CatCinematic, 70);
            BindFloat(config, section, "CinematicBloom", 0.35f, 0f, 1f,
                "辉光", "控制明亮灯光和加力尾焰周围的额外光晕。",
                CatCinematic, 60);
            BindFloat(config, section, "CinematicVignette", 0.27f, 0f, 1f,
                "暗角", "控制画面边缘的柔和暗角。0 沿用游戏原有暗角。",
                CatCinematic, 50);
            BindFloat(config, section, "CinematicGrain", 0.35f, 0f, 1f,
                "胶片颗粒", "控制胶片颗粒的强度。明亮天空的颗粒较弱。0 沿用游戏原有效果。",
                CatCinematic, 40);
        }

        void BindWeather(ConfigFile c)
        {
            BindBool(c, SectionWeather, "Enabled", true,
                "天气系统总开关",
                "天气系统总开关。关闭后立即停止本包天气驱动，恢复游戏原生天气并清理雨、云、海面与天空特效；再次开启会重新接管。关闭时其余天气设置仍可修改。",
                CatWeather, 100);

            BindBool(c, SectionWeather, "LowSpecClouds", false,
                "低配体积云",
                "默认使用游戏原版体积云。开启后改用拂晓美化包的云层和天空。两种云都受美化包的天气系统驱动。若低配云未就绪，继续使用原版云。",
                CatClouds, 100);
            BindBool(c, SectionWeather, "SunShaftsEnabled", true,
                "太阳光束",
                "使用当前云层遮挡太阳光束。原版云层数据不可用时暂停额外光束。",
                CatSky, 32);
            BindBool(c, SectionWeather, "SkyPhenomenaEnabled", true,
                "夜空光学现象",
                "晴夜极光，以及远处夜雷暴上方的红色精灵和蓝色喷流。",
                CatSky, 22);

            BindFloat(c, SectionWeather, "AtmosphericHaze", 0.45f, 0f, 1f,
                "大气雾霭强度",
                "低空雾霭、远景霾和晨昏金色散射。0 使用游戏原生雾霭。",
                CatSky, 24);
            BindFloat(c, SectionWeather, "CloudFuzz", 0.5f, 0f, 1f,
                "低配体积云边缘柔和度",
                "仅影响低配体积云。0 为清晰的积云边缘，1 为柔和的棉絮边缘与薄云丝。",
                CatClouds, 56);
            BindBool(c, SectionWeather, "DarkNightsEnabled", true,
                "更暗的夜晚",
                "把环境光、雾霭和天空穹顶压暗到新月的约三分之一（满月约五分之二）并偏蓝灰，让星空和灯光更突出。依赖「雨雾与降雨压暗」。",
                CatSky, 26);

            BindBool(c, SectionWeather, "RainVisualsEnabled", true,
                "降雨视觉",
                "雨丝、座舱雨滴和雨雾的总前置。关闭后这些降雨视觉全部停止；地面雨湿和积雪有单独开关。",
                CatPrecip, 70);
            BindFloat(c, SectionWeather, "RainDensity", 1f, 0.25f, 2f,
                "雨丝密度",
                "雨丝密度倍率，粒子总预算固定。",
                CatPrecip, 69);
            BindBool(c, SectionWeather, "RainAtmosphereEnabled", true,
                "雨雾与降雨压暗",
                "降雨时逐渐加厚雾霭、压暗环境光并降低能见度。保持原生光照色相，雨过后平滑恢复。",
                CatPrecip, 68);
            BindBool(c, SectionWeather, "RainAudioEnabled", true,
                "雨声与雷声音效",
                "雨声、座舱雨点声和距离延迟雷声，走游戏效果音量。关闭只关声音，不影响闪电。",
                CatPrecip, 67);
            BindBool(c, SectionWeather, "LightningEnabled", true,
                "雷电与云内闪光",
                "雷暴中的可见闪电和云内闪光。雷声由「雨声与雷声音效」单独控制。",
                CatPrecip, 66);
            BindBool(c, SectionWeather, "ReducedFlashes", false,
                "关闭可见闪光（保留雷声）",
                "抑制可见闪电和云内闪光，但已开启的雷声音效仍然播放。适合对闪光敏感的用户。",
                CatPrecip, 65);
            BindBool(c, SectionWeather, "CanopyRainEnabled", true,
                "座舱雨滴",
                "在本地飞机座舱玻璃上生成雨滴；找不到座舱玻璃时会静默回退。需要开启降雨视觉。",
                CatPrecip, 64);
            BindBool(c, SectionWeather, "CanopyShaderEnabled", true,
                "座舱玻璃雨水流挂",
                "在自动发现的附近玻璃子网格上绘制雨水和气流流挂，保留原玻璃材质；需要开启座舱雨滴。",
                CatPrecip, 63);
            BindBool(c, SectionWeather, "TerrainRainEnabled", true,
                "雨湿地面",
                "近处原生地形的变暗、水洼和阳光反光，并会逐渐变干。最多 8 个可见地形子网格。",
                CatPrecip, 62);
            BindBool(c, SectionWeather, "TerrainSnowEnabled", true,
                "地形积雪",
                "低温地形积雪、降雪堆积和回暖融化；复用雨湿绘制通道，需要开启雨湿地面。",
                CatPrecip, 61);
            BindBool(c, SectionWeather, "TerrainDetailEnabled", false,
                "地形细节",
                "近处土壤和岩石的细部起伏，1 公里内淡出。最多 4 个可见子网格和 3 万三角形。与雨湿共用通道，可独立开关。",
                CatPrecip, 60);

            BindBool(c, SectionWeather, "OceanWavesEnabled", true,
                "海浪与白浪",
                "随风起浪、暴风白浪和涌浪，使用本包海面着色；关闭会恢复游戏原生水面。",
                CatPrecip, 50);
            BindBool(c, SectionWeather, "OceanInteractionsEnabled", false,
                "水面交互（尾迹/下洗）",
                "移动船只的尾迹和飞机下洗对海面的扰动，复用四个交互槽；需要开启海浪。",
                CatPrecip, 49);
            BindBool(c, SectionWeather, "SeaSprayEnabled", true,
                "海面飞沫",
                "飞机低空高速掠过水面时激起的飞沫。建议与海浪同时开启。",
                CatPrecip, 48);
            OceanLightingEnabled = BindBool(c, SectionWeather, "OceanLightingEnabled", true,
                "海面光影增强", "需要开启「海浪与白浪」。增强海面反射、波光与深浅水色。关闭后恢复拂晓原有海面。", CatPrecip, 47);
            OceanSkyEnabled = BindBool(c, SectionWeather, "OceanSkyEnabled", true,
                "天空与云层反射", "根据日照、云量、风雨和雾生成近似倒影。关闭后使用游戏环境贴图，保留基础波光。", CatPrecip, 46);
            OceanReflection = OceanSlider(c, "OceanReflection", .65f, "水面反射强度",
                "控制天空倒影的强弱。贴近海面平视时反射更明显，调至零保留海水底色与直接光照。", 45);
            OceanSun = OceanSlider(c, "OceanSun", .75f, "太阳高光强度",
                "控制天空倒影中的额外太阳光带，随云雨减弱。需要开启天空与云层反射，调至零保留原有太阳高光。", 44);
            OceanRoughness = OceanSlider(c, "OceanRoughness", .5f, "海面粗糙度",
                "越低倒影越清晰，越高反光越分散。保留风浪变化，高空适当柔化波光。", 43);
            OceanColour = OceanSlider(c, "OceanColour", .5f, "海水色彩增强",
                "调整深海和浅滩之间的色调差异，风暴中自动减弱。饱和度单独控制。", 42);
            OceanReflectionQuality = BindEnum(c, SectionWeather, "OceanReflectionQuality", OceanQuality.均衡,
                "反射质量", "调整天空倒影的分辨率与刷新间隔。性能、均衡、精细每面分别为 16、32、64 像素。", CatPrecip, 41);
            OceanSaturation = OceanSlider(c, "OceanSaturation", .65f, "海水饱和度",
                "降低深海、浅滩与天空倒影中的色彩浓度，不影响天空和飞机。百分之百保留完整色彩。", 40);
            OceanScale = OceanSlider(c, "OceanScale", .55f, "波浪尺度",
                "向右拉长波浪间距，向左缩短。只影响可见海浪，不改变任务风速。", 39);
            OceanRipples = OceanSlider(c, "OceanRipples", .55f, "细碎波纹强度",
                "控制细小波纹及短浪的强度，降低后仍保留大尺度涌浪和雨滴扰动。", 38);
            OceanFoam = OceanSlider(c, "OceanFoam", .55f, "白浪覆盖强度",
                "控制浪峰破碎形成的白沫，风雨越强越明显。零关闭额外白浪并抑制浪峰白沫，不关闭舰船尾迹。", 37);
            OceanFftEnabled = BindBool(c, SectionWeather, "OceanFftEnabled", true,
                "FFT 海浪", "依赖「海浪与白浪」和「海面光影增强」。按风向计算近海波高和法线，增加 CPU 与贴图上传开销。低空卡顿时可关闭。", CatPrecip, 36);
            OceanStormGain = BindFloat(c, SectionWeather, "OceanStormGain", 5f, 1f, 5f,
                "雷暴浪幅倍率", "雷暴时逐渐放大 FFT 波高，并适当增强长涌浪与白浪。1 倍恢复原有强度，晴天不受影响。", CatPrecip, 35);

            BindBool(c, SectionWeather, "TapeMoves", true,
                "天气随时间变化",
                "按任务时间轮换。原版天气随机性为 0% 时保持任务天气，50% 时每轮 180～360 秒，100% 时 60～240 秒。飞行和切换视角不会触发换天。",
                CatWeather, 90);
            BindInt(c, SectionWeather, "Pace", 3, 1, 6,
                "天气过渡速度",
                "主机控制每轮内的渐变速度，1 最慢，6 最快。不会改变每轮持续时间。",
                CatWeather, 89);
            BindFloat(c, SectionWeather, "WindVariability", 0.5f, 0f, 1f,
                "天气增风强度",
                "0 保持任务风速，0.5 为标准增风。飞机和海浪共用原版风场。原版风力随机性只控制风向。",
                CatWeather, 88);
            BindFloat(c, SectionWeather, "TurbulenceMultiplier", 1f, 0.1f, 3f,
                "湍流倍率",
                "对任务湍流和天气湍流中的较大值应用该倍率。",
                CatWeather, 87);
            BindFloat(c, SectionWeather, "MinConditions", 0.05f, 0f, 0.4f,
                "最晴云量下限",
                "自动天气的云量下限，0 为完全晴朗。手动指定的固定预设使用各自的目标云量。",
                CatWeather, 86);
            BindFloat(c, SectionWeather, "MaxConditions", 0.88f, 0.5f, 1f,
                "最阴云量上限",
                "自动天气的云量上限。手动指定的固定预设使用各自的目标云量。",
                CatWeather, 85);
            BindEnum(c, SectionWeather, "SeedMode", WeatherSeedMode.Random,
                "天气种子来源（仅主机）",
                "随机模式每次启动换新天空。按任务固定会为同一任务保留天空，固定种子使用自选种子。仅主机在下次任务生效。",
                CatWeather, 84, true);
            BindInt(c, SectionWeather, "FixedSeed", 0, 0, 16777215,
                "固定种子（仅主机）",
                "种子来源选择「固定种子」后使用。范围 1 到 16777215，0 表示随机。仅主机在下次任务生效。",
                CatWeather, 83, true);

            BindEnum(c, SectionWeather, "Quality", WeatherQuality.High,
                "低配体积云质量档",
                "仅低配体积云生效。极高档开销较大。联动云步数、半分辨率与时域更新，手动修改步进参数后显示「自定义」。",
                CatClouds, 60);
            BindBool(c, SectionWeather, "CloudHalfResolution", true,
                "低配体积云半分辨率",
                "体积云以半分辨率计算，再根据场景深度放大，减少显卡开销。关闭后逐像素使用全分辨率。",
                CatClouds, 54, true);
            BindBool(c, SectionWeather, "CloudTemporalUpdate", true,
                "低配体积云时域更新",
                "半分辨率云在帧间重投影混合，抹平步进噪点；关闭则每帧直接显示步进结果。",
                CatClouds, 53, true);
            BindFloat(c, SectionWeather, "CloudSteps", 96f, 24f, 96f,
                "低配体积云步进数",
                "体积云主步进细节；与远景步进共同决定云边缘锐度与开销。",
                CatClouds, 52, true);
            BindFloat(c, SectionWeather, "CloudFarSteps", 32f, 8f, 64f,
                "低配体积云远景步进数",
                "附加到主步进的远景细节；越高越锐利也越贵。",
                CatClouds, 51, true);
        }

        void BindImmersion(ConfigFile c)
        {
            BindBool(c, SectionImmersion, "Enabled", true,
                "纯美化总开关",
                "统一控制「环境美化」和「飞行特效」，不影响天气。关闭后仍可修改这两组设置。",
                CatBeauty, 100);

            BindBool(c, SectionImmersion, "AirfieldLightsEnabled", true,
                "机场灯光",
                "夜间跑道和滑行道边灯、跑道头红绿条、进近灯和顺序闪光、精密进近坡度灯及塔台信标。需开启纯美化总开关。",
                CatBeauty, 30);
            BindBool(c, SectionImmersion, "CityLightsEnabled", true,
                "城镇灯光",
                "夜间窗户和钠灯，按区块流式生成，建筑被毁后熄灭。需开启纯美化总开关。",
                CatBeauty, 31);

            BindBool(c, SectionImmersion, "ContrailsEnabled", true,
                "凝结尾迹",
                "高空冷湿条件下，喷气飞机和动力段导弹会留下随风扩散的航迹云。需开启纯美化总开关。",
                CatAir, 40);
            BindBool(c, SectionImmersion, "VapourEnabled", true,
                "跨声速凝结云（蒸汽锥）",
                "在潮湿空气中接近音速时形成蒸汽锥。开启时隐藏原版蒸汽锥，关闭后恢复原版。翼尖涡流和翼面水汽独立保留。",
                CatAir, 51);
            ConeBrightness = BindFloat(c, SectionImmersion, "ConeBrightness", 1.2f, 0.5f, 2f,
                "蒸汽锥亮度", "调节锥体的白色亮度和轻微补光，保留昼夜明暗变化。", CatAir, 50);
            ConeDensity = BindFloat(c, SectionImmersion, "ConeDensity", 1.1f, 0.25f, 2f,
                "蒸汽锥浓度", "调节水汽的不透明度。数值越大，锥体越浓，不增加粒子数量。", CatAir, 49);
            ConeSoftness = BindFloat(c, SectionImmersion, "ConeSoftness", 0.65f, 0f, 1f,
                "蒸汽锥柔和度", "数值越小，锥体边缘越清晰。数值越大，边缘越柔和，向外扩散越自然。", CatAir, 48);
            WingtipEnabled = BindBool(c, SectionImmersion, "WingtipEnabled", true,
                "原版翼尖涡流美化", "沿用原版左右翼尖位置和出现时机，改为逐渐扩散的柔和涡流。关闭后恢复原版外观。", CatAir, 47);
            WingtipHighG = BindBool(c, SectionImmersion, "WingtipHighG", false,
                "大过载涡流增强", "美化开启时，超过约 3 倍重力加速度会加浓已有涡流，不增加航迹。", CatAir, 46);
            WingtipDensity = BindFloat(c, SectionImmersion, "WingtipDensity", 1f, 0.2f, 2f,
                "翼尖涡流浓度", "调整美化涡流的可见度。", CatAir, 45);
            WingtipWidth = BindFloat(c, SectionImmersion, "WingtipWidth", 1f, 0.5f, 2f,
                "翼尖涡流粗细", "调整美化涡流的核心和外围水汽宽度。", CatAir, 44);
            WingtipLife = BindFloat(c, SectionImmersion, "WingtipLife", 1.6f, 0.5f, 3f,
                "翼尖涡流消散时间（秒）", "涡流从翼尖产生到完全消散的时间。", CatAir, 43);
            BindBool(c, SectionImmersion, "SkyOpticsEnabled", true,
                "天空光学（晕/虹/宝光/流星）",
                "薄云下的晕和幻日、阵雨对面的彩虹、云顶上方观察者影子周围的宝光，以及晴夜流星。需开启纯美化总开关。",
                CatBeauty, 40);

            BindBool(c, SectionImmersion, "DustWakeEnabled", true,
                "低空扬尘",
                "飞机低空高速掠过陆地时扬起的尘土尾迹。需开启纯美化总开关。",
                CatBeauty, 80);
            BindBool(c, SectionImmersion, "ForestVariationEnabled", false,
                "林相变化",
                "用原生森林渲染器混合树冠、高度和颜色。需开启纯美化总开关。",
                CatBeauty, 81);
            BindBool(c, SectionImmersion, "UnderbrushEnabled", false,
                "林下植被",
                "近处手工灌木、岩石和倒木，使用有界实例化绘制并减少远处地被。需开启纯美化总开关。",
                CatBeauty, 82);
        }


        internal static ConfigDescription Desc(string display, string description, string category, int order, bool advanced,
            AcceptableValueBase range = null, Action<ConfigEntryBase> drawer = null)
        {
            var tags = new object[]
            {
                new DisplayNameAttribute(display),
                new DescriptionAttribute(description),
                new CategoryAttribute(category),
                new ConfigurationManagerAttributes
                {
                    Order = order,
                    IsAdvanced = advanced,
                    Browsable = true,
                    ShowRangeAsPercent = false,
                    CustomDrawer = drawer
                }
            };
            return new ConfigDescription(description, range, tags);
        }

        static ConfigEntry<float> OceanSlider(ConfigFile c, string key, float value, string display,
            string description, int order)
        {
            var desc = Desc(display, description, CatPrecip, order, false, new AcceptableValueRange<float>(0f, 1f));
            foreach (var tag in desc.Tags)
                if (tag is ConfigurationManagerAttributes attributes) attributes.ShowRangeAsPercent = true;
            return c.Bind(SectionWeather, key, value, desc);
        }

        static ConfigEntry<bool> BindBool(ConfigFile c, string section, string key, bool value,
            string display, string description, string category, int order, bool advanced = false)
        {
            return c.Bind(section, key, value, Desc(display, description, category, order, advanced));
        }

        static ConfigEntry<int> BindInt(ConfigFile c, string section, string key, int value, int min, int max,
            string display, string description, string category, int order, bool advanced = false)
        {
            return c.Bind(section, key, value,
                Desc(display, description, category, order, advanced, new AcceptableValueRange<int>(min, max)));
        }

        static ConfigEntry<float> BindFloat(ConfigFile c, string section, string key, float value, float min, float max,
            string display, string description, string category, int order, bool advanced = false)
        {
            return c.Bind(section, key, value,
                Desc(display, description, category, order, advanced, new AcceptableValueRange<float>(min, max)));
        }

        static ConfigEntry<T> BindEnum<T>(ConfigFile c, string section, string key, T value,
            string display, string description, string category, int order, bool advanced = false) where T : struct, Enum
        {
            return c.Bind(section, key, value, Desc(display, description, category, order, advanced));
        }
    }
}

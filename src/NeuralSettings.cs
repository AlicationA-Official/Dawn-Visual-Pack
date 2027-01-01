using System;
using System.Globalization;
using System.IO;
using BepInEx;
using BepInEx.Configuration;

namespace DawnVisualPack
{
    // Shared by the early graphics loader and the F1 page. Only the plugin saves the user's file.
    internal sealed partial class NeuralSettings
    {
        internal const string StateKey = "DawnVisualPack.Neural.Startup";
        internal const string ProfileKey = "DawnVisualPack.Neural.Profile";
        internal static string Folder => Path.Combine(Paths.BepInExRootPath, "DawnNeural");
        internal static string Startup => AppDomain.CurrentDomain.GetData(StateKey) as string;
        internal enum Resolution { 原生抗锯齿 = 6, 质量 = 3, 平衡 = 2, 性能 = 1 }
        internal enum Network { 高画质 = 1, 轻量 = 2 }

        internal readonly ConfigEntry<bool> Upscale, Render, Generate, Cockpit, PauseNight, Hud, Rates, DetailedLog;
        internal readonly ConfigEntry<int> Multiplier, Strength, Scale, Colour;
        internal readonly ConfigEntry<Resolution> Quality;
        internal readonly ConfigEntry<Network> Model;
#if PLAYER_SHARE
        const bool DefaultOn = false;
        internal readonly ConfigEntry<bool> Enabled;
        internal bool Allowed => Enabled.Value;
#else
        const bool DefaultOn = true;
        internal bool Allowed => true;
#endif
        internal int Requested => Allowed ? (Render.Value ? NeuralCheck.NR : 0) | (Generate.Value ? NeuralCheck.FG : 0)
            | (Upscale.Value ? NeuralCheck.SR : 0) : 0;
        internal int Effective => Requested & (AppDomain.CurrentDomain.GetData(NeuralCheck.MaskKey) is int mask ? mask : NeuralCheck.All);
        internal bool Active => Effective != 0;
        internal Resolution EffectiveQuality => (Effective & NeuralCheck.SR) != 0 ? Quality.Value : Resolution.原生抗锯齿;

        internal NeuralSettings(ConfigFile file)
        {
#if PLAYER_SHARE
            Enabled = Bind(file, "Enabled", false, "超分辨率、神经渲染与帧生成总开关",
                "默认关闭。开启后可任意组合超分辨率、神经渲染和帧生成。关闭时保留子选项，不加载渲染扩展。", 140);
#endif
            int series = NeuralHardware.Series;
            Render = Bind(file, "Render", DefaultOn, "DLSS 5 神经渲染", "需要 DX12 和渲染总开关，显存与算力开销较高。30、40 系使用未签名的社区兼容模型，50 系使用原签名模型。运行情况见本次启动状态。", 120);
            Model = Bind(file, "Model", Network.轻量, "神经网络模型", "轻量模型适合高帧率，高画质模型需要更多显存和算力。", 110);
            Strength = Bind(file, "Strength", 60, "神经渲染强度（%）", "原画与模型结果的混合比例。", 100, new AcceptableValueRange<int>(0, 100));
            Colour = Bind(file, "Colour", 20, "模型色彩影响（%）", "降低后更多保留天气与电影调色的色相。", 90, new AcceptableValueRange<int>(0, 100));
            Scale = Bind(file, "Scale", series == 30 ? 50 : series == 40 ? 65 : 75, "模型分辨率（%）", "相对超分前画面的宽高比例。降低可减少神经渲染开销。", 80, new AcceptableValueRange<int>(25, 100));
            Quality = Bind(file, "Quality", Resolution.质量, "超分辨率档位", "独立选择质量、平衡、性能或原生抗锯齿。关闭超分辨率时保留此档位。", 124);
            Generate = Bind(file, "Generate", DefaultOn, "XeSS 帧生成", "使用场景深度和运动矢量生成中间帧。", 60);
            // Old profiles always ran their chosen SR quality with either feature.
            // ConfigFile.Bind keeps an explicit false once this new key exists.
            Upscale = Bind(file, "Upscale", Render.Value || Generate.Value, "DLSS 超分辨率",
                "可单独使用。关闭后若仍开着神经渲染或帧生成，将按原生分辨率进行抗锯齿，不降低场景分辨率。", 125);
            Multiplier = Bind(file, "Multiplier", series == 30 || series == 40 ? 2 : 3, "显示帧倍率", "含真实帧。3 倍会请求每个真实帧生成两帧。实际倍率取决于运行库支持。", 50, new AcceptableValueRange<int>(2, 6));
            Hud = Bind(file, "Hud", true, "平视显示保护", "尝试在插帧时分离界面。若画面异常，可关闭此项。", 40);
            Cockpit = Bind(file, "Cockpit", true, "座舱原生分辨率", "单独绘制座舱仪表，减少神经渲染对文字和刻度的影响。", 30);
            PauseNight = Bind(file, "PauseNight", true, "夜视时暂停渲染增强", "使用夜视时暂停整条增强流程，退出夜视后重新建立历史帧。", 20);
            Rates = Bind(file, "Rates", DefaultOn, "显示帧率与倍率", "在画面上显示原生组件报告的帧率和倍率，供测试使用。", 10);
            DetailedLog = Bind(file, "DetailedLog", false, "详细渲染日志", "默认记录暂停原因和周期性帧时间统计。打开后会产生大量调试信息，可能影响流畅度，仅建议短时间排查时使用。", 5);
#if !NEURAL_PRELOADER
            CloudMotion = file.Bind("Neural", "CloudMotion", true,
                PluginConfig.Desc("云层运动矢量与飞机轮廓保护", "仅在主视图启用 DX12 渲染增强时生效。根据原版云层平移和前后帧云图估算速度，保留飞机及轮廓附近的游戏矢量。关闭即可对比。", "神经渲染与帧生成", 35, false));
            file.Bind("Neural", "Status", "", PluginConfig.Desc("本次启动状态", "检查渲染组件、显卡和预加载器。修复文件后需重启游戏。", "神经渲染与帧生成", 130, false,
                drawer: entry => DrawDiagnostics()));
#endif
        }

        static ConfigEntry<T> Bind<T>(ConfigFile file, string key, T value, string title, string help, int order,
            AcceptableValueBase range = null)
        {
#if NEURAL_PRELOADER
            var description = new ConfigDescription(help, range);
#else
            var description = PluginConfig.Desc(title, help + " 重启游戏后生效。", "神经渲染与帧生成", order, false, range);
#endif
            return file.Bind("Neural", key, value, description);
        }

#if !NEURAL_PRELOADER
        internal string Status = "正在等待主相机画面";
        internal bool HasProfile => AppDomain.CurrentDomain.GetData(ProfileKey) is string;
#endif

        static string Flag(bool value) => value ? "true" : "false";
        static string Fraction(int percent) => (percent / 100.0).ToString("0.00", CultureInfo.InvariantCulture);

        // OptiScaler reads the file during DLL initialization. The private copy is regenerated each launch.
        internal string ToIni()
        {
            bool render = (Effective & NeuralCheck.NR) != 0;
            bool generate = (Effective & NeuralCheck.FG) != 0;
            return $@"; Dawn Visual Pack 0.3.0 / OptiScaler F5 v0.1.42
; features={Effective} quality={(int)EffectiveQuality} cockpit={Cockpit.Value} pauseNight={PauseNight.Value}
[Upscalers]
Dx12Upscaler=dlss
[Inputs]
EnableFfxInputs=true
UseFfxInputs=true
EnableHotSwapping=false
[Libraries]
NvngxDlssPath=OptiScaler\nvngx_dlss.dll
[DlssNr]
Enabled={Flag(render)}
Preset={(int)Model.Value}
Passes=1
RunBeforeSR=true
FinishedPicture=false
DeferredDLSS=false
NativeUpscaler=false
NativeInput=false
AutoCapture=false
WorkingScale={Fraction(Scale.Value)}
TransferStrength={Fraction(Strength.Value)}
ColourStrength={Fraction(Colour.Value)}
ToggleKey=-1
[FrameGen]
External=false
Enabled={Flag(generate)}
FGInput={(generate ? "upscaler" : "nofg")}
FGOutput={(generate ? "xefg" : "nofg")}
MotionSource=game
[OptiFG]
ResourceFlip=false
HudlessFlip=false
HUDFix={Flag(Hud.Value && generate)}
DisableHUDFix={Flag(!Hud.Value || !generate)}
[XeFG]
InterpolationCount={Multiplier.Value - 1}
DynamicMFG=false
DepthInverted=true
HighResMV=false
JitteredMV=false
UIComposition={Flag(Hud.Value)}
LowLatencyOutput=xell
[MFGUnlock]
XeFG={Flag(generate && Multiplier.Value > 2)}
RTX40=false
RTX2030=false
[Menu]
OverlayMenu=true
DisableSplash=true
ShortcutKey=-1
FGShortcutKey=-1
FpsShortcutKey=-1
FpsCycleShortcutKey=-1
ShowFps={Flag(Active && Rates.Value)}
FpsOverlayType=2
FpsOverlayShowRatio=true
[Plugins]
LoadAsiPlugins=false
[Hotfix]
CheckForUpdate=false
DisableOverlays=false
[Spoofing]
Dxgi=false
StreamlineSpoofing=false
[Log]
LogToFile=true
LogLevel={(DetailedLog.Value ? 1 : 2)}
LogGpuMemory=false
SingleFile=true
LogFileName=OptiScaler.log
";
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using DawnVisualPack;
using Mono.Cecil;

[assembly: System.Reflection.AssemblyTitle("拂晓美化包渲染预加载器")]
[assembly: System.Reflection.AssemblyProduct("拂晓美化包")]
[assembly: System.Reflection.AssemblyVersion("0.2.0.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("0.2.0")]

// BepInEx 5 runs Initialize before Unity creates the game's swap chain.
public static class DawnNeuralPreloader
{
    public static IEnumerable<string> TargetDLLs => Array.Empty<string>();
    public static void Patch(AssemblyDefinition unused) { }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    static extern IntPtr LoadLibraryExW(string path, IntPtr reserved, uint flags);

    static void Report(string text)
    {
        AppDomain.CurrentDomain.SetData(NeuralSettings.StateKey, text);
        Console.WriteLine("[拂晓渲染] " + text);
    }

    internal static string FindPlugin(string plugins)
    {
        const string file = "DawnVisualPack.dll";
        string direct = Path.Combine(plugins, file);
        string nested = Path.Combine(plugins, "DawnVisualPack", file);
        if (File.Exists(direct) && File.Exists(nested))
            throw new InvalidOperationException("检测到两个美化包副本，渲染扩展已暂停。");
        return File.Exists(nested) ? nested : File.Exists(direct) ? direct : null;
    }

    internal static string ConfigPath(string directory)
    {
        var current = Path.Combine(directory, "com.dawnvisualpack.environment.cfg");
        var previous = Path.Combine(directory, "com.boscalivisualpack.environment.cfg");
        if (!File.Exists(current) && File.Exists(previous))
            File.Copy(previous, current, false);
        return current;
    }

    public static void Initialize()
    {
        try
        {
            if (IntPtr.Size != 8 || !string.Equals(Path.GetFileName(Paths.ExecutablePath),
                "NuclearOption.exe", StringComparison.OrdinalIgnoreCase)) return;
            string plugin = FindPlugin(Paths.PluginPath);
            if (plugin == null)
            {
                Report("未找到主插件，请检查 " + Path.Combine(Paths.PluginPath, "DawnVisualPack", "DawnVisualPack.dll"));
                return;
            }
            if (System.Reflection.AssemblyName.GetAssemblyName(plugin).Version != typeof(DawnNeuralPreloader).Assembly.GetName().Version)
            {
                Report("预加载器与美化包版本不匹配，已跳过扩展。");
                return;
            }
            if (File.Exists(Path.Combine(Paths.PluginPath, "BoscaliSummerVisualPack.dll")) ||
                File.Exists(Path.Combine(Paths.PluginPath, "BoscaliSummerVisualPack", "BoscaliSummerVisualPack.dll")) ||
                File.Exists(Path.Combine(Paths.PatcherPluginPath, "BoscaliNeural.Preloader.dll")))
            {
                Report("检测到旧版美化包或预加载器，请移出旧版后重启。");
                return;
            }
            string path = ConfigPath(Paths.ConfigPath);
            var player = Path.Combine(Paths.GameRootPath, "UnityPlayer.dll");
            if (!File.Exists(player) || System.Diagnostics.FileVersionInfo.GetVersionInfo(player).FileMajorPart != 6000)
            {
                Report("此渲染扩展需要 Unity 6 版核选项。");
                return;
            }
            if (Array.Exists(Environment.GetCommandLineArgs(), arg =>
                string.Equals(arg, "-batchmode", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(arg, "-nographics", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(arg, "-force-d3d11", StringComparison.OrdinalIgnoreCase) ||
                arg.StartsWith("-force-vulkan", StringComparison.OrdinalIgnoreCase)))
            {
                Report("需要 DirectX 12 图形模式。");
                return;
            }
            var folder = NeuralSettings.Folder;
            if (File.Exists(Path.Combine(folder, "disabled.txt")))
            {
                Report("神经渲染扩展已通过 disabled.txt 停用。");
                return;
            }
            var file = new ConfigFile(path, false) { SaveOnConfigSet = false };
            NeuralHardware.Detect();
            var settings = new NeuralSettings(file);
            if (!file.Bind("General", "Enabled", true).Value || !settings.Active)
            {
                Report("启动时已关闭，重新开启后请重启游戏。");
                return;
            }

            var check = NeuralCheck.Scan(Paths.GameRootPath, Paths.BepInExRootPath, Paths.PatcherPluginPath, settings.Requested);
            AppDomain.CurrentDomain.SetData(NeuralCheck.MaskKey, check.Available);
            if (check.Available != NeuralCheck.All)
                Console.WriteLine("[拂晓渲染] " + check.Summary);
            if (!settings.Active)
            {
                Report("所选功能的组件校验未通过，本次未加载渲染扩展。");
                return;
            }
            string profile = settings.ToIni();
            string ini = Path.Combine(folder, "OptiScaler.ini");
            if (!File.Exists(ini) || File.ReadAllText(ini) != profile)
            {
                string temp = ini + ".new";
                File.WriteAllText(temp, profile, new UTF8Encoding(false));
                if (File.Exists(ini)) File.Replace(temp, ini, null);
                else File.Move(temp, ini);
            }
            // OptiScaler supports its own filename. Keep the game directory's existing loader intact.
            NeuralEvidence.MarkStart(folder);
            var module = LoadLibraryExW(Path.Combine(folder, "OptiScaler.dll"), IntPtr.Zero, 0x1100);
            if (module == IntPtr.Zero)
            {
                Report("原生扩展加载失败，Windows 错误 " + Marshal.GetLastWin32Error());
                return;
            }
            AppDomain.CurrentDomain.SetData(NeuralSettings.ProfileKey, profile);
            Report("渲染扩展已加载。" +
                ((settings.Effective & NeuralCheck.NR) == 0 ? "" :
                    NeuralHardware.Compat ? "已选择 30、40 系社区兼容模型。" : "已选择 50 系原签名模型。") +
                (check.Available == NeuralCheck.All ? "" : "\n" + check.Summary));
        }
        catch (Exception ex)
        {
            Report("预加载失败 " + ex.Message);
        }
    }
}

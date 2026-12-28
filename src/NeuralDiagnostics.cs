using System;
using System.Threading.Tasks;
using BepInEx;
using UnityEngine;

namespace DawnVisualPack
{
    internal sealed partial class NeuralSettings
    {
        internal readonly BepInEx.Configuration.ConfigEntry<bool> CloudMotion;
        internal string CloudStatus = "等待 DX12 渲染输入";
        Task<NeuralCheck> checking;
        string report, hardware, visibleReport;
        GUIStyle label;
        float copiedUntil, nextRefresh;

        internal static string GraphicsInfo(string name, int vendor, string api)
        {
            bool dx12 = api == "Direct3D12";
            string gpu;
            if (vendor != 0x10de)
                gpu = "此版渲染桥接需要 NVIDIA 显卡";
            else gpu = NeuralHardware.Identify(name) switch
            {
                30 => "RTX 30 系 · 社区兼容神经渲染（实验性）· 建议轻量模型、50% 分辨率",
                40 => "RTX 40 系 · 社区兼容神经渲染（实验性）· 建议轻量模型、65% 分辨率",
                50 => "RTX 50 系 · 支持原签名神经渲染模型",
                _ => "未识别为 GeForce RTX 30、40 或 50 系，请核对显卡型号"
            };
            return "显卡  " + name + "\n" + gpu + "\n图形接口  " +
                (dx12 ? "DirectX 12" : api + "，请使用 DirectX 12 启动") +
                (dx12 && vendor == 0x10de ? "\n帧生成支持情况以任务内运行状态为准" : "\n本次无法使用渲染增强");
        }

        void CheckFiles()
        {
            // Capture BepInEx paths here. The worker only reads files, never the Unity API.
            nextRefresh = 0;
            var game = Paths.GameRootPath;
            var bep = Paths.BepInExRootPath;
            var patchers = Paths.PatcherPluginPath;
            checking = Task.Run(() => NeuralCheck.Scan(game, bep, patchers, NeuralCheck.All));
            report = "正在后台校验渲染组件…";
        }

        internal string SessionInfo()
        {
            var startup = Startup;
            string text = "预加载器  " + (string.IsNullOrEmpty(startup)
                ? "未收到启动记录，请检查下方组件和 BepInEx 日志。" : "已运行 · " + startup);
            if (HasProfile)
            {
                text += "\n" + Status;
                text += "\n云层运动与轮廓保护  " + (CloudMotion.Value ? CloudStatus : "已关闭");
                if ((string)AppDomain.CurrentDomain.GetData(ProfileKey) != ToIni())
                    text += "\n设置已更改，重启后生效。";
            }
            else if (!Allowed) text += "\n渲染总开关已关闭。";
            else if (Requested == 0) text += "\n请勾选超分辨率、神经渲染或帧生成。";
            else text += "\n本次未启用。确认组件与总开关后重启游戏。";
            return text;
        }

        internal void RefreshLanguage() { visibleReport = hardware = null; nextRefresh = 0; }

        void DrawDiagnostics()
        {
            // Keep the text stable between the IMGUI layout and repaint passes.
            if (visibleReport == null || (Event.current.type == EventType.Layout && Time.realtimeSinceStartup >= nextRefresh))
            {
                hardware ??= GraphicsInfo(SystemInfo.graphicsDeviceName ?? "未知", SystemInfo.graphicsDeviceVendorID,
                    SystemInfo.graphicsDeviceType.ToString());
                if (checking == null && report == null) CheckFiles();
                if (checking != null && checking.IsCompleted)
                {
                    report = checking.IsFaulted ? "校验失败  " + checking.Exception.GetBaseException().Message :
                        checking.IsCanceled ? "检查已取消" : checking.Result.Summary;
                    checking = null;
                }
                visibleReport = VisualPackPlugin.DisplayName + " " + VisualPackPlugin.Version + "\n" +
                    MenuText.Report(SessionInfo() + "\n" + hardware + "\n" + report);
                nextRefresh = Time.realtimeSinceStartup + 0.5f;
            }
            label ??= new GUIStyle(GUI.skin.label) { wordWrap = true, richText = false, stretchWidth = true };
            GUILayout.BeginVertical();
            try
            {
                GUILayout.Label(visibleReport, label, GUILayout.ExpandWidth(true));
                GUILayout.BeginHorizontal();
                try
                {
                    if (GUILayout.Button(MenuText.T("重新检查")) && checking == null) CheckFiles();
                    if (GUILayout.Button(Time.realtimeSinceStartup < copiedUntil ? MenuText.T("已复制") : MenuText.T("复制诊断信息")))
                    {
                        GUIUtility.systemCopyBuffer = visibleReport;
                        copiedUntil = Time.realtimeSinceStartup + 2;
                    }
                }
                finally { GUILayout.EndHorizontal(); }
            }
            finally { GUILayout.EndVertical(); }
        }
    }
}

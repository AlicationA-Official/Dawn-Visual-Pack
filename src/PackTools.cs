using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BoscaliSummer.Features.Weather.Configuration;
using UnityEngine;

namespace DawnVisualPack
{
    // Buttons issue one-shot commands. Reloading a config never replays them.
    internal sealed class PackTools
    {
        readonly PluginConfig c;
        readonly ConfigFile file;
        readonly Queue<string> warnings = new Queue<string>();
        float confirmUntil;
        string notice = "";
        GUIStyle label;
        internal PackTools(PluginConfig config, ConfigFile settings) { c = config; file = settings; }

        internal void DrawPresets(ConfigEntryBase entry)
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(MenuText.T("性能"))) Choose(0);
            if (GUILayout.Button(MenuText.T("均衡"))) Choose(1);
            if (GUILayout.Button(MenuText.T("画质"))) Choose(2);
            GUILayout.EndHorizontal();
        }

        internal void DrawTools(ConfigEntryBase entry)
        {
            bool armed = Time.realtimeSinceStartup < confirmUntil;
            GUILayout.BeginVertical();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(MenuText.T("导出诊断"))) Run(Export);
            if (GUILayout.Button(armed ? MenuText.T("确认全部重置") : MenuText.T("恢复默认")))
            {
                if (armed) Run(Reset);
                else { confirmUntil = Time.realtimeSinceStartup + 6f; notice = ""; }
            }
            GUILayout.EndHorizontal();
            label ??= new GUIStyle(GUI.skin.label) { richText = false, wordWrap = true };
            GUILayout.Label(armed ? MenuText.T("将备份并重置全部拂晓设置。6 秒后取消。") : notice, label);
            GUILayout.EndVertical();
        }

        void Run(Func<string> action)
        {
            confirmUntil = 0;
            try { notice = action(); }
            catch (Exception ex) { notice = MenuText.T("操作失败，请检查文件权限。") + ex.GetType().Name; }
        }

        void Choose(int tier) => Run(() => {
            Preset(tier);
            return MenuText.T("已应用") + new[] { MenuText.T("性能"), MenuText.T("均衡"), MenuText.T("画质") }[tier] + MenuText.T("档，可继续微调。");
        });

        void Edit(Action apply)
        {
            bool save = file.SaveOnConfigSet;
            file.SaveOnConfigSet = false;
            try { apply(); file.Save(); }
            finally { file.SaveOnConfigSet = save; }
        }

        internal void Preset(int tier)
        {
            if (tier < 0 || tier > 2) throw new ArgumentOutOfRangeException(nameof(tier));
            Edit(() => {
                if ((bool)file[new ConfigDefinition("Weather","LowSpecClouds")].BoxedValue)
                {
                    file[new ConfigDefinition("Weather","Quality")].BoxedValue =
                        tier == 0 ? WeatherQuality.Low : tier == 1 ? WeatherQuality.High : WeatherQuality.Ultra;
                    c.CloudShadowsEnabled.Value = tier != 0;
                }
                else
                {
                    c.CloudEdges.Value = tier == 0 ? CloudEdgeMode.原版 : tier == 1 ? CloudEdgeMode.均衡 : CloudEdgeMode.精细;
                    c.CloudMarch.Value = c.CloudShadow.Value =
                        tier == 0 ? CloudBudget.性能 : tier == 1 ? CloudBudget.均衡 : CloudBudget.原版;
                }
                c.OceanReflectionQuality.Value = (OceanQuality)tier;
                c.OceanFftEnabled.Value = tier != 0;
                c.WorldDetailEnabled.Value = tier != 0;
            });
        }

        internal string Reset()
        {
            file.Save();
            string backup = file.ConfigFilePath + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".bak";
            File.Copy(file.ConfigFilePath, backup);
            var entries = new List<ConfigEntryBase>(((IDictionary<ConfigDefinition,ConfigEntryBase>)file).Values);
            Edit(() => {
                foreach (var entry in entries)
                {
                    if (entry == c.FoldedHangarRanks || entry == c.WeatherCommandEntry ||
                        entry == c.Enabled || entry.Definition.Section == "General") continue;
                    entry.BoxedValue = entry.DefaultValue;
                }
                // Migration defaults for these entries depend on the user's old values.
                c.Neural.Upscale.Value = c.Neural.Render.Value || c.Neural.Generate.Value;
                c.WorldDetailEnabled.Value = c.Immersion.UnderbrushEnabled.Value;
                var quality = file[new ConfigDefinition("Weather","Quality")];
                quality.BoxedValue = quality.DefaultValue;
                c.Enabled.Value = (bool)c.Enabled.DefaultValue;
            });
            return MenuText.T("已恢复默认，重启后全部生效。原配置备份在 config 文件夹。");
        }

        internal void Capture(object sender, LogEventArgs args)
        {
            if ((args.Level & (LogLevel.Error | LogLevel.Warning | LogLevel.Fatal)) == 0) return;
            string text = args.Data?.ToString() ?? "";
            int end = text.IndexOfAny(new[] { '\r','\n' });
            if (end >= 0) text = text.Substring(0,end);
            lock (warnings)
            {
                if (warnings.Count >= 20) warnings.Dequeue();
                warnings.Enqueue(args.Level + " " + text.Substring(0,Math.Min(text.Length,220)));
            }
        }

        internal string Summary()
        {
            var s = new StringBuilder();
            s.AppendLine(VisualPackPlugin.DisplayName + " " + VisualPackPlugin.Version + " 早期测试版");
            s.AppendLine($"总开关 {c.Enabled.Value}  天气 {c.Weather.Enabled.Value}  纯美化 {c.Immersion.Enabled.Value}");
            foreach (var key in new[] { "LowSpecClouds","Quality","NativeCloudEdges","NativeCloudMarch",
                "NativeCloudShadow","CloudLighting","CloudRelief","SkyScattering","DistanceHaze",
                "OceanWavesEnabled","OceanLightingEnabled","OceanFftEnabled","OceanStormGain","OceanReflectionQuality" })
                s.AppendLine(key + " = " + file[new ConfigDefinition("Weather",key)].BoxedValue);
            s.AppendLine("凝结尾迹 " + c.Immersion.ContrailsEnabled.Value);
            s.AppendLine($"渲染总开关 {c.Neural.Allowed}  DLSS 超分 {c.Neural.Upscale.Value}  神经渲染 {c.Neural.Render.Value}  XeSS 帧生成 {c.Neural.Generate.Value} ×{c.Neural.Multiplier.Value}");
            s.AppendLine(c.Neural.SessionInfo());
            s.AppendLine("云性能 " + (c.CloudReport ?? "未采样"));
            s.AppendLine("本次拂晓最近的警告和错误（最多 20 条）");
            lock (warnings) foreach (var line in warnings) s.AppendLine(line);
            return MenuText.Report(s.ToString());
        }

        internal static string Redact(string text)
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(home)) text = text.Replace(home, "%USERPROFILE%");
            return text;
        }

        string Export()
        {
            string name = "Dawn-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".txt";
            string hardware = $"游戏 {Application.version}  Unity {Application.unityVersion}\n" +
                $"{SystemInfo.graphicsDeviceName}  {SystemInfo.graphicsMemorySize} MB  {SystemInfo.graphicsDeviceType}  {Screen.width}×{Screen.height}\n";
            File.WriteAllText(Path.Combine(Paths.BepInExRootPath,name), Redact(hardware + Summary()), Encoding.UTF8);
            return MenuText.T("已保存至 BepInEx/") + name;
        }
    }
}

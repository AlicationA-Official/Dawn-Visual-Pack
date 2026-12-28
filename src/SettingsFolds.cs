using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace DawnVisualPack
{
    // Configuration Manager owns the plugin header, filtering and every setting
    // drawer. Only replace the category header and skip rows of closed sections.
    internal static class SettingsFolds
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly HashSet<string> Expanded = new HashSet<string>(StringComparer.Ordinal);
        static Harmony _patch;
        static bool _matched;
        static GUIStyle _button, _skinButton;

        internal static void Install(ManualLogSource log)
        {
            try
            {
                if (_patch != null || !Chainloader.PluginInfos.TryGetValue("com.bepis.bepinex.configurationmanager", out var menu)
                    || menu.Instance == null) return;
                var draw = menu.Instance.GetType().GetMethod("DrawSinglePlugin", Instance);
                if (draw != null && draw.GetParameters().Length == 1 && draw.ReturnType == typeof(void))
                {
                    _patch = new Harmony(VisualPackPlugin.Guid + ".settings");
                    _patch.Patch(draw, transpiler: new HarmonyMethod(typeof(SettingsFolds), nameof(InsertFolds)));
                }
                if (_matched)
                {
                    log?.LogInfo("已启用拂晓 F1 折叠分组。");
                    var drawer = draw.DeclaringType.Assembly.GetType("ConfigurationManager.SettingFieldDrawer");
                    var option = drawer?.GetMethod("ObjectToGuiContent", BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public);
                    if (option?.ReturnType == typeof(GUIContent))
                        _patch.Patch(option, postfix: new HarmonyMethod(typeof(SettingsFolds), nameof(TranslateOption)));
                }
                else
                {
                    log?.LogWarning("当前配置管理器的分类布局不兼容，保留普通列表。");
                    Shutdown(log);
                }
            }
            catch (Exception ex)
            {
                log?.LogWarning("无法启用 F1 折叠分组，保留普通列表。" + ex.Message);
                Shutdown(log);
            }
        }

        static void TranslateOption(object __0, GUIContent __result)
        {
            var label = MenuText.Option(__0);
            if (label != null && __result != null) __result.text = label;
        }

        internal static void Refresh(ManualLogSource log)
        {
            try
            {
                if (!Chainloader.PluginInfos.TryGetValue("com.bepis.bepinex.configurationmanager", out var menu)
                    || menu.Instance == null) return;
                menu.Instance.GetType().GetMethod("BuildSettingList",Instance)?.Invoke(menu.Instance,null);
            }
            catch (Exception ex) { log?.LogWarning("Reopen F1 to refresh language. " + ex.Message); }
        }

        static bool General(string category) => category == PluginConfig.CatGeneral ||
            category == MenuText.T(PluginConfig.CatGeneral);

        internal static void Shutdown(ManualLogSource log)
        {
            try { _patch?.UnpatchSelf(); }
            catch (Exception ex) { log?.LogWarning("移除 F1 折叠分组失败。" + ex.Message); }
            _patch = null;
            _matched = false;
            _button = _skinButton = null;
            Expanded.Clear();
        }

        // The switch added below falls through to the original UI for -1.
        const int Original = -1, Show = 0, Skip = 1;

        static int Route(BepInPlugin info, string search, string category)
        {
            if (info?.GUID != VisualPackPlugin.Guid || !string.IsNullOrEmpty(search) ||
                string.IsNullOrEmpty(category)) return Original;
            return General(category) || Expanded.Contains(category) ? Show : Skip;
        }

        static void Toggle(string category, ref int height)
        {
            if (!Expanded.Add(category)) Expanded.Remove(category);
            height = 0; // Invalidate CM's scroll culling cache for this plugin only.
        }

        static int Draw(BepInPlugin info, string search, string category, ref int height)
        {
            int route = Route(info, search, category);
            if (route == Original || General(category)) return route;

            if (_button == null || _skinButton != GUI.skin.button)
            {
                _skinButton = GUI.skin.button;
                _button = new GUIStyle(_skinButton) { alignment = TextAnchor.MiddleLeft, stretchWidth = true };
            }
            if (GUILayout.Button((route == Show ? "  [-]   " : "  [+]   ") + category, _button))
            {
                GUI.FocusControl(null);
                Toggle(category, ref height);
            }
            // Finish the input event with the layout it started with.
            return route;
        }

        static IEnumerable<CodeInstruction> InsertFolds(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = new List<CodeInstruction>(instructions);
            // Match CM's actual category loop. On a different layout keep its
            // original list. Both targets are outside the inner settings try/finally.
            var data = original.GetParameters()[0].ParameterType;
            var info = data.GetField("Info", Instance);
            var height = data.GetField("Height", Instance);
            var search = original.DeclaringType.GetField("_searchString", Instance);
            int header = code.FindIndex(i => i.operand is MethodInfo m && m.Name == "DrawCategoryHeader");
            if (data.IsValueType || info?.FieldType != typeof(BepInPlugin) || height?.FieldType != typeof(int) ||
                search?.FieldType != typeof(string) || header < 2 || header + 2 >= code.Count ||
                !(code[header - 1].operand is FieldInfo name) || name.Name != "Name" || name.FieldType != typeof(string) ||
                !(code[header + 2].operand is FieldInfo settings) || settings.Name != "Settings" ||
                name.DeclaringType != settings.DeclaringType || name.DeclaringType.IsValueType) return code;

            int start = code.FindIndex(i => i.operand is FieldInfo f && f.DeclaringType == name.DeclaringType && f.Name == name.Name) - 1;
            if (start < 4 || start + 3 >= header || code[start].labels.Count != 0 || code[start].blocks.Count != 0 ||
                (code[start].opcode != OpCodes.Ldloc_S && code[start].opcode != OpCodes.Ldloc) ||
                !(code[start + 2].operand is MethodInfo empty) || empty.Name != nameof(string.IsNullOrEmpty) ||
                !(code[start + 3].operand is Label show) || !code[header + 1].labels.Contains(show) ||
                (code[start - 4].opcode != OpCodes.Br && code[start - 4].opcode != OpCodes.Br_S) ||
                !(code[start - 4].operand is Label skip)) return code;
            int next = code.FindIndex(i => i.labels.Contains(skip));
            if (next <= header + 2 || code[next - 1].opcode != OpCodes.Endfinally ||
                next + 1 >= code.Count || !(code[next + 1].operand is MethodInfo move) || move.Name != "MoveNext") return code;

            code.InsertRange(start, new[] {
                new CodeInstruction(OpCodes.Ldarg_1), new CodeInstruction(OpCodes.Ldfld, info),
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldfld, search),
                new CodeInstruction(code[start].opcode, code[start].operand), new CodeInstruction(OpCodes.Ldfld, name),
                new CodeInstruction(OpCodes.Ldarg_1), new CodeInstruction(OpCodes.Ldflda, height),
                new CodeInstruction(OpCodes.Call, typeof(SettingsFolds).GetMethod(nameof(Draw), BindingFlags.Static | BindingFlags.NonPublic)),
                new CodeInstruction(OpCodes.Switch, new[] { show, skip })
            });
            _matched = true;
            return code;
        }
    }
}

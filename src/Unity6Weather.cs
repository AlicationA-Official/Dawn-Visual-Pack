using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Logging;
using HarmonyLib;
using BoscaliSummer.Features.Weather.Domain;
using BoscaliSummer.Features.Weather.Runtime;

namespace DawnVisualPack
{
    // Host simulation and weather data only. No rendering dependencies on a headless server.
    internal sealed class Unity6Weather
    {
        static Unity6Weather active;
        Harmony hooks;

        internal void Install(ManualLogSource log)
        {
            active = this;
            hooks = new Harmony(VisualPackPlugin.Guid + ".unity6weather");
            HarmonyMethod Hook(string name) => new HarmonyMethod(typeof(Unity6Weather), name);
            try
            {
                hooks.Patch(AccessTools.Method(typeof(LevelInfo), "UpdateSimulation", Type.EmptyTypes),
                    transpiler: Hook(nameof(KeepTimeAndAdvection)));
                log.LogInfo("拂晓天气已接管任务天气变化，保留原版时间、月相和云层平移。");
            }
            catch (Exception e) { log.LogWarning("原版天气变化仍在运行，拂晓美化包继续写入天气目标。" + e); }
            void Patch(Type type, string target, string handler, int kind = 0)
            {
                try
                {
                    var patch = new HarmonyMethod(typeof(WeatherProfiles), handler);
                    hooks.Patch(AccessTools.Method(type, target), prefix: kind == 1 ? patch : null,
                        postfix: kind == 0 ? patch : null, transpiler: kind == 2 ? patch : null);
                }
                catch (Exception e) { log.LogWarning("天气接口未接入 " + target + " " + e); }
            }
            Patch(typeof(WeatherField), "Sample", nameof(WeatherProfiles.TimedSample), 1);
            Patch(typeof(WeatherField), "Sample", nameof(WeatherProfiles.AfterSample));
            Patch(typeof(NativeWeather), "Client", nameof(WeatherProfiles.SharedTargets), 1);
            Patch(typeof(WeatherScenarios), "Apply", nameof(WeatherProfiles.MovingFront));
            Patch(typeof(WeatherManager), "ApplySmoothModulation", nameof(WeatherProfiles.BeforeEase), 1);
            Patch(typeof(WeatherManager), "UpdateRainSystems", nameof(WeatherProfiles.Lightning), 2);
        }

        internal static bool Ready(WeatherManager manager) => manager != null && manager.IsEnabled &&
            manager.IsCaptured && manager.targetsReady && manager.Field != null;

        static bool OwnWeather(LevelInfo current)
        {
            if (active == null || current != LevelInfo.i) return false;
            var manager = WeatherManager.Live;
            return Ready(manager) && manager.CanCommand;
        }

        // Only skip the host's competing wind/conditions interpolators. Match
        // the exact boundaries in 0.35 and refuse an unknown simulation layout.
        internal static IEnumerable<CodeInstruction> KeepTimeAndAdvection(IEnumerable<CodeInstruction> instructions,
            ILGenerator generator)
        {
            var code = new List<CodeInstruction>(instructions);
            int Field(string name) => code.FindIndex(i => i.opcode == OpCodes.Ldfld &&
                i.operand is FieldInfo f && f.DeclaringType == typeof(LevelInfo) && f.Name == name);
            int start = Field("windRandomRange") - 1;
            int end = Field("volumetricCloudOffset") - 2;
            if (start < 1 || end <= start || code[start].opcode != OpCodes.Ldarg_0 ||
                code[end].opcode != OpCodes.Ldarg_0 || code[end + 1].opcode != OpCodes.Ldarg_0 ||
                !(code[end - 1].operand is MethodInfo setter) || setter.Name != "set_NetworkcloudHeight" ||
                !code.GetRange(start, end - start).Exists(i => (i.operand as MethodInfo)?.Name == "RandomWeather"))
                throw new InvalidOperationException("Unrecognized LevelInfo.UpdateSimulation");
            var target = generator.DefineLabel();
            code[end].labels.Add(target);
            var entry = new CodeInstruction(OpCodes.Ldarg_0);
            entry.labels.AddRange(code[start].labels);
            code[start].labels.Clear();
            code.InsertRange(start, new[] {
                entry, new CodeInstruction(OpCodes.Call, typeof(Unity6Weather).GetMethod(nameof(OwnWeather),
                    BindingFlags.NonPublic | BindingFlags.Static)),
                new CodeInstruction(OpCodes.Brtrue, target)
            });
            return code;
        }

        internal void Shutdown()
        {
            if (active == this) active = null;
            hooks?.UnpatchSelf();
            hooks = null;
        }
    }
}

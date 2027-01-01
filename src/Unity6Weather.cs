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
                MissionWind.Install(hooks,log);
                hooks.Patch(AccessTools.Method(typeof(LevelInfo), "UpdateSimulation", Type.EmptyTypes),
                    transpiler: Hook(nameof(KeepTimeAndAdvection)));
                log.LogInfo("拂晓天气已接管天气轮换和风速，保留原版随机风向、时间、月相和云层平移。");
            }
            catch (Exception e)
            {
                hooks.UnpatchSelf();
                MissionWind.Clear();
                log.LogWarning("原版风场联动未能完整接入，已撤销本次风场接管。" + e);
            }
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
            if (!UnityEngine.Application.isBatchMode)
            {
                try
                {
                    var resolve = AccessTools.Method(typeof(BoscaliSummer.Features.Weather.Visuals.CanopyGlassResolver), "Resolve");
                    hooks.Patch(resolve, transpiler: new HarmonyMethod(typeof(CanopyRainFilter), nameof(CanopyRainFilter.FilterPanes)));
                }
                catch (Exception e) { log.LogWarning("座舱雨滴未能排除仪表玻璃。" + e); }
            }
        }

        internal static bool Ready(WeatherManager manager) => manager != null && manager.IsEnabled &&
            manager.IsCaptured && manager.targetsReady && manager.Field != null;

        static bool OwnWeather(LevelInfo current)
        {
            if (active == null || current != LevelInfo.i) return false;
            var manager = WeatherManager.Live;
            return Ready(manager) && manager.CanCommand;
        }

        // Preserve the native random timer, heading selection and LerpAngle.
        // Ignore only the speed chosen by RandomWind while we own the weather.
        static void InterpolatedSpeed(LevelInfo level,float speed)
        {
            if (!OwnWeather(level)) level.NetworkwindSpeed = speed;
        }

        internal static IEnumerable<CodeInstruction> KeepTimeAndAdvection(IEnumerable<CodeInstruction> instructions,
            ILGenerator generator)
        {
            var code = new List<CodeInstruction>(instructions);
            int Field(string name) => code.FindIndex(i => i.opcode == OpCodes.Ldfld &&
                i.operand is FieldInfo f && f.DeclaringType == typeof(LevelInfo) && f.Name == name);
            int start = Field("conditionsRandomRange") - 1;
            int speed = code.FindIndex(i=>i.operand is MethodInfo m && m.Name=="set_NetworkwindSpeed");
            int end = Field("volumetricCloudOffset") - 2;
            if (speed<1 || speed>=start || end <= start || code[start].opcode != OpCodes.Ldarg_0 ||
                !code.GetRange(0,speed).Exists(i=>i.operand is MethodInfo m && m.Name=="RandomWind") ||
                !code.GetRange(speed,start-speed).Exists(i=>i.operand is MethodInfo m && m.Name=="UpdateWindHeading") ||
                code[end].opcode != OpCodes.Ldarg_0 || code[end + 1].opcode != OpCodes.Ldarg_0 ||
                !(code[end - 1].operand is MethodInfo setter) || setter.Name != "set_NetworkcloudHeight" ||
                !code.GetRange(start, end - start).Exists(i => (i.operand as MethodInfo)?.Name == "RandomWeather"))
                throw new InvalidOperationException("Unrecognized LevelInfo.UpdateSimulation");
            code[speed].opcode=OpCodes.Call;
            code[speed].operand=typeof(Unity6Weather).GetMethod(nameof(InterpolatedSpeed),BindingFlags.NonPublic|BindingFlags.Static);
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
            MissionWind.Clear();
            hooks = null;
        }
    }
}

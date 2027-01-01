using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace DawnVisualPack
{
    // Only installed on graphics clients. No changes to the game's files.
    internal sealed class NativePerformance : IDisposable
    {
        static PluginConfig config;
        static readonly ConditionalWeakTable<ParticleSystem, ParticleSystemRenderer> replaced = new();
        readonly Harmony hooks = new Harmony(VisualPackPlugin.Guid + ".visualbudget");
        readonly ManualLogSource log;

        internal NativePerformance(PluginConfig settings, ManualLogSource logger)
        {
            config = settings;
            log = logger;
            try
            {
                var bounds = AccessTools.FieldRefAccess<RoadPathfinding.Road, Bounds>("bounds");
                Unity6.VisualWork.ReadBounds = road => bounds(road);
            }
            catch (Exception e) { log.LogWarning("从道路节点计算边界。" + e.Message); }
            try
            {
                var type = typeof(VaporEmitter).Assembly.GetType("NuclearOption.Effects.DetailRenderer", true);
                var target = AccessTools.Method(type, "WindowMoved", new[] {typeof(GlobalPosition)});
                if (target.ReturnType != typeof(bool) ||
                    AccessTools.Field(type,"windowIndex")?.FieldType != typeof(Vector2Int) ||
                    AccessTools.Field(type,"windowSnapping")?.FieldType != typeof(int) ||
                    AccessTools.Field(type,"windowSize")?.FieldType != typeof(int))
                    throw new MissingMemberException("DetailRenderer window");
                hooks.Patch(target, prefix: new HarmonyMethod(typeof(NativePerformance), nameof(CheckWindow)));
                log.LogInfo("植被窗口边界复用已接入。");
            }
            catch (Exception e) { log.LogWarning("保留原版植被刷新。" + e); }
            try
            {
                var emit = AccessTools.Method(typeof(VaporEmitter), "Emit",
                    new[] {typeof(float),typeof(float),typeof(Vector3),typeof(float),typeof(float)});
                if (emit.GetParameters()[4].Name != "detail") throw new MissingMemberException("VaporEmitter detail");
                hooks.Patch(emit, transpiler: new HarmonyMethod(typeof(NativePerformance), nameof(FilterVapor)));
                log.LogInfo("原版水汽曲线与粒子优化已接入。");
            }
            catch (Exception e) { log.LogWarning("保留原版水汽模拟。" + e); }
            try
            {
                hooks.Patch(AccessTools.DeclaredMethod(typeof(VaporEffect),"FixedUpdate"),
                    transpiler: new HarmonyMethod(typeof(NativePerformance), nameof(ShareMotion)));
                log.LogInfo("水汽发射器共用本次物理更新的速度和高度。");
            }
            catch (Exception e) { log.LogWarning("保留逐发射器运动采样。" + e.Message); }
        }

        // DetailRenderer already reserves two snap widths at the window edge.
        // Allow a quarter cell of jitter, without intercepting dirty, blast or rebase flags.
        internal static bool Reuse(float x, float z, int ix, int iz, int snap, int size)
        {
            if (snap <= 0 || snap > size / 8) return false;
            double dx = x / (double)snap - ix, dz = z / (double)snap - iz;
            return dx >= -.25 && dz >= -.25 && dx < 1.25 && dz < 1.25;
        }

        static readonly WeakReference<object> lastRenderer = new(null);
        static int previousSnap, previousSize;
        static bool CheckWindow(object __instance, GlobalPosition __0, Vector2Int ___windowIndex, int ___windowSnapping,
            int ___windowSize, ref bool __result)
        {
            if (config?.TerrainReuse.Value != true) return true;
            // Always allow native initialization, including at a negative grid edge.
            if (!lastRenderer.TryGetTarget(out var renderer) || !ReferenceEquals(renderer,__instance) ||
                previousSnap != ___windowSnapping || previousSize != ___windowSize)
            {
                lastRenderer.SetTarget(__instance);
                previousSnap = ___windowSnapping;
                previousSize = ___windowSize;
                return true;
            }
            if (!Reuse(__0.x, __0.z, ___windowIndex.x,
                ___windowIndex.y, ___windowSnapping, ___windowSize)) return true;
            __result = false;
            return false;
        }

        internal static void Own(ParticleSystem system, ParticleSystemRenderer renderer, bool hide)
        {
            if (ReferenceEquals(system,null)) return;
            replaced.Remove(system);
            if (hide && renderer) replaced.Add(system, renderer);
        }

        // The original still advances opacity, emit timers and all random draws.
        static void EmitVisible(ParticleSystem system, ParticleSystem.EmitParams args, int count)
        {
            if (config?.VaporBudget.Value == true && !ReferenceEquals(system,null) &&
                replaced.TryGetValue(system, out var owner) && owner && owner.forceRenderingOff) return;
            system.Emit(args,count);
        }

        static bool BudgetEnabled() => config?.VaporBudget.Value == true;

        // Retain the original velocity and height expressions for the first emitter.
        // Locals belong to this FixedUpdate only, including for nested calls.
        static IEnumerable<CodeInstruction> ShareMotion(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            int emit = code.FindIndex(c => c.operand is MethodInfo m && m.DeclaringType == typeof(VaporEmitter) && m.Name=="Emit");
            int first = emit - 12;
            string Member(int i) => (code[first+i].operand as MemberInfo)?.Name;
            if (first < 1 || Member(-1)!="airspeed" || code[first].opcode != OpCodes.Ldarg_0 ||
                Member(1)!="aircraft" || Member(2)!="get_rb" || Member(3)!="get_linearVelocity" ||
                code[first+4].opcode!=OpCodes.Ldarg_0 || Member(5)!="aircraft" || Member(6)!="get_transform" ||
                Member(7)!="GlobalPosition" || Member(8)!="y" || Member(11)!="displayDetail" ||
                code.Skip(first).Take(9).Any(c=>c.labels.Count!=0 || c.blocks.Count!=0))
                throw new InvalidOperationException("VaporEffect motion layout");
            var cached = generator.DeclareLocal(typeof(bool));
            var velocity = generator.DeclareLocal(typeof(Vector3));
            var altitude = generator.DeclareLocal(typeof(float));
            var read = generator.DefineLabel();
            var join = new CodeInstruction(OpCodes.Ldloc,velocity);
            join.labels.Add(read);
            code.InsertRange(first+9,new[] {
                new CodeInstruction(OpCodes.Stloc,altitude), new CodeInstruction(OpCodes.Stloc,velocity),
                new CodeInstruction(OpCodes.Call,typeof(NativePerformance).GetMethod(nameof(BudgetEnabled),
                    BindingFlags.NonPublic | BindingFlags.Static)),
                new CodeInstruction(OpCodes.Stloc,cached), join, new CodeInstruction(OpCodes.Ldloc,altitude)
            });
            code.InsertRange(first,new[] { new CodeInstruction(OpCodes.Ldloc,cached), new CodeInstruction(OpCodes.Brtrue,read) });
            code.InsertRange(0,new[] { new CodeInstruction(OpCodes.Ldc_I4_0), new CodeInstruction(OpCodes.Stloc,cached) });
            return code;
        }

        static bool NeedsCurve(bool transonic, float detail) =>
            transonic && (config?.VaporBudget.Value != true || detail > .5f);

        static IEnumerable<CodeInstruction> FilterVapor(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            const BindingFlags helpers = BindingFlags.Static | BindingFlags.NonPublic;
            var transonic = code.Single(c => c.opcode == OpCodes.Ldfld && c.operand is FieldInfo f &&
                f.DeclaringType == typeof(VaporEmitter) && f.Name == "transonic" && f.FieldType == typeof(bool));
            int i = code.IndexOf(transonic);
            var particleEmit = typeof(ParticleSystem).GetMethod("Emit",new[] {typeof(ParticleSystem.EmitParams),typeof(int)});
            var emit = code.Single(c => c.opcode == OpCodes.Callvirt && particleEmit != null && Equals(c.operand,particleEmit));
            int curve = code.FindIndex(c => c.operand is MethodInfo m && m.Name == "Evaluate" &&
                m.DeclaringType == typeof(AnimationCurve));
            if (code[i+1].opcode != OpCodes.Brfalse_S && code[i+1].opcode != OpCodes.Brfalse ||
                curve < i + 4 || !code.Take(curve).Skip(i).Any(c => c.opcode == OpCodes.Ldc_R4 &&
                Equals(c.operand,.5f))) throw new InvalidOperationException("Vapor curve layout");
            code.Insert(i+1, new CodeInstruction(OpCodes.Ldarg_S, (byte)5));
            code.Insert(i+2, new CodeInstruction(OpCodes.Call, typeof(NativePerformance).GetMethod(nameof(NeedsCurve),helpers)));
            emit.opcode = OpCodes.Call;
            emit.operand = typeof(NativePerformance).GetMethod(nameof(EmitVisible),helpers);
            return code;
        }

        public void Dispose()
        {
            config = null;
            lastRenderer.SetTarget(null);
            Unity6.VisualWork.Reset();
            Unity6.VisualWork.ReadBounds = null;
            try { hooks.UnpatchSelf(); }
            catch (Exception e) { log.LogWarning("视觉优化补丁卸载失败。" + e); }
        }
    }
}

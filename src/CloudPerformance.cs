using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NuclearOption.Effects.VolumetricClouds;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using Quality = NuclearOption.Effects.VolumetricClouds.VolumetricCloudQualitySettings;

namespace DawnVisualPack
{
    internal sealed partial class CloudRenderer
    {
        // Distance to the nearest boundary of the native cloud layer, in the same
        // floating-origin space as the game. Do not increase a coarse preset's step.
        internal static float StepScale(CloudBudget mode, bool main, float height, float thickness,
            float step, float rain)
        {
            if (!main || !(thickness > 0 && thickness < 100000 && step > 0 && step < 60) ||
                !(Math.Abs(height) < 100000 && rain >= 0 && rain <= 1)) return 1;
            float extra = mode == CloudBudget.性能 ? 0.35f : mode == CloudBudget.均衡 ? 0.18f : 0;
            float gap = Math.Max(-height, height - thickness);
            float t = Math.Clamp((gap - 250f) / 1750f, 0f, 1f);
            float factor = 1f + extra * t * t * (3f - 2f * t) * (1f - 0.65f * rain);
            // Keep at least 20 vertical samples where the preset allows it.
            return Math.Max(1f, Math.Min(factor, Math.Min(60f, thickness / 20f) / step));
        }

        // Share the same distance ramp for depth and color. Small auxiliary
        // targets use a slightly coarser budget, except through a zoom lens.
        internal static float ViewStep(CloudBudget mode, bool main, bool auxiliary,
            float fov, int width, int height, float relativeY, float thickness, float step, float rain)
        {
            if (mode == CloudBudget.原版 || !(fov > 0 && fov < 180)) return 1;
            if (!main && (!auxiliary || width < 1 || height < 1 || Math.Max(width,height) > 1280 || fov < 35)) return 1;
            float baseScale = StepScale(mode, true, relativeY, thickness, step, rain);
            if (baseScale <= 1) return 1;
            float zoom = Math.Clamp((fov - 20f) / 35f, 0f, 1f);
            float gain = main ? 1f + .25f * zoom : 1f + .55f * zoom;
            return Math.Min(1f + (baseScale - 1f) * gain, Math.Min(60f, thickness / 20f) / step);
        }

        // Only use a coarser depth grid on distant clouds in small performance
        // views. Retain the native grid for zoom, close passes and stock modes.
        internal static int ViewSpacing(int original, CloudEdgeMode mode, bool main, bool small, float scale, CloudBudget march)
        {
            if (main) return Spacing(original, mode, true);
            if (!small || march != CloudBudget.性能 || mode == CloudEdgeMode.原版 || mode == CloudEdgeMode.兼容 ||
                original < 1 || original >= 8 || !(scale >= 1.2f)) return original;
            return Math.Min(8,original+2);
        }

        internal static float ShadowPeriod(CloudBudget mode, float original, bool main, bool stable)
        {
            if (!main || !stable || !(original > 0 && original < 0.5f)) return original;
            float extra = mode == CloudBudget.性能 ? 0.20f : mode == CloudBudget.均衡 ? 0.10f : 0f;
            return Math.Min(0.50f, original + Math.Min(extra, original));
        }

        // Render Graph can defer execution. Bind a value snapshot to the pooled
        // pass data, never to the last camera or a mutable quality asset.
        struct Work
        {
            internal float scale;
            internal CloudMetrics.View view;
            internal CloudMetrics.Channel channel;
        }
        readonly Dictionary<object, Work> pending = new Dictionary<object, Work>(16);
        Work recording;
        UniversalCameraData depthView;
        int inputGrid, outputGrid;
        float executingScale = 1, shadowHold;
        bool marchReady, shadowReady, failedView, failedShadow, failedStats;
        CloudMetrics metrics;
        CloudMetrics.View shadowView;
        CloudMetrics.Sample shadowSample;
        bool scheduled;

        void InstallCloudPerformance(Type feature)
        {
            var pass = AccessTools.Inner(feature, "CloudPass");
            void Patch(Type type, string target, string prefix = null, string postfix = null, string transform = null)
            {
                HarmonyMethod H(string name) => name == null ? null : new HarmonyMethod(typeof(CloudRenderer), name);
                var method = AccessTools.DeclaredMethod(type, target);
                if (method == null || method.IsStatic) throw new MissingMethodException(target);
                hooks.Patch(method, prefix: H(prefix), postfix: H(postfix), transpiler: H(transform));
            }

            try
            {
                Patch(pass, "RecordRenderGraph", nameof(StartGraph));
                foreach (string name in new[] { "CloudDepth", "Raymarch" })
                {
                    bool depth = name == "CloudDepth";
                    Patch(pass, "Record" + name + "Pass", transform: nameof(TagGraphPass));
                    Patch(pass, "Execute" + name, depth ? nameof(BeginCompute) : nameof(BeginRaster),
                        nameof(EndGraphPass), depth ? nameof(ScaleStep) : null);
                }
                Patch(pass, "PrepareRaymarchProperties", transform: nameof(ScaleStep));
                marchReady = true; // only enable when BOTH RayStep inputs are patched
            }
            catch (Exception e) { log.LogWarning("原版云步进接口不匹配，保留原步长。" + e.Message); }
            foreach (string name in new[] { "HazeMask", "Composite" })
            {
                try
                {
                    Patch(pass, "Record" + name + "Pass", transform: nameof(TagGraphPass));
                    Patch(pass, "Execute" + name, name == "HazeMask" ? nameof(BeginCompute) : nameof(BeginRaster),
                        nameof(EndGraphPass));
                }
                catch (Exception e) { log.LogWarning("云通道诊断不可用 " + name + " " + e.Message); }
            }
            try
            {
                Patch(feature, "OnCameraPreCull", transform: nameof(ShadowGate));
                shadowReady = true;
            }
            catch (Exception e) { log.LogWarning("云影检查接口不匹配，保留原刷新间隔。" + e.Message); }
            foreach (string name in new[] { "DispatchShadow", "RefreshShadowCameraHole" })
            {
                try { Patch(feature, name, transform: nameof(ShadowMarkers)); }
                catch (Exception e) { log.LogWarning("云影诊断不可用 " + name + " " + e.Message); }
            }
            log.LogInfo($"原版云接口已检查，步进同步 {marchReady}，云影刷新 {shadowReady}。");
        }

        void UpdatePerformance(SkyFrame next, bool changed)
        {
            depthView = null;
            pending.Clear();
            recording = default;
            shadowView = null;
            executingScale = 1;
            float now = Time.unscaledTime;
            if (changed) shadowHold = now + 4f;
            else if (Math.Abs(next.Signal.Cover - frame.Signal.Cover) > 0.001f ||
                Math.Abs(next.Signal.Rain - frame.Signal.Rain) > 0.001f ||
                Math.Abs(next.Signal.Depth - frame.Signal.Depth) > 5f)
                shadowHold = Math.Max(shadowHold, now + 0.6f);
            if (!config.CloudDiagnostics.Value)
            {
                failedStats = false;
                StopMetrics();
                return;
            }
            if (failedStats) return;
            try
            {
                metrics ??= new CloudMetrics(config, log);
                metrics.Tick(now, changed);
            }
            catch (Exception e) { FailMetrics(e); }
        }

        void FailMetrics(Exception e)
        {
            failedStats = true;
            StopMetrics();
            config.CloudReport = "统计中断，请查看模组日志。重新打开诊断可重试。";
            log.LogWarning("云诊断已停止，云层继续渲染。" + e.Message);
        }

        void StopMetrics()
        {
            metrics?.Dispose();
            metrics = null;
            config.CloudReport = null;
        }

        void ResetPerformance()
        {
            depthView = null;
            pending.Clear();
            recording = default;
            shadowView = null;
            shadowSample = default;
            executingScale = 1;
            failedStats = false;
            StopMetrics();
        }

        static void StartGraph(ContextContainer __1, VolumetricCloudFeature ___owner,
            Vector3 ___cloudOrigin, VolumetricCloudWeatherState ___weather)
        {
            var o = active;
            if (o == null) return;
            o.recording = default;
            o.depthView = null;
            if (NeuralBridge.WantsCloudMotion)
            {
                try
                {
                    if (o.frame.IsCurrent && o.qualityField.GetValue(___owner) is Quality budget)
                        CloudMotionSources.Capture(__1, o.frame.Level,
                            ___cloudOrigin, ___weather, budget.renderDistance);
                }
                catch (Exception ex) { NeuralBridge.CloudFailure(ex); }
            }
            if (o.failedView || (o.metrics == null && (!o.marchReady || o.config.CloudMarch.Value == CloudBudget.原版))) return;
            try
            {
                if (!o.frame.IsCurrent) return;
                var data = __1.Get<UniversalCameraData>();
                var camera = data.camera;
                if (!camera || !(o.qualityField.GetValue(___owner) is Quality q)) return;
                bool main = data.renderType == CameraRenderType.Base && MainCameraView.Matches(camera);
                var target = data.cameraTargetDescriptor;
                bool auxiliary = !main && o.config.AuxiliaryClouds.Value && data.renderType == CameraRenderType.Base &&
                    camera.cameraType == CameraType.Game && camera.targetTexture && !camera.orthographic &&
                    !camera.stereoEnabled && camera != CameraStateManager.i?.mainCamera;
                float scale = o.marchReady ? ViewStep(o.config.CloudMarch.Value, main, auxiliary,
                    camera.fieldOfView, target.width, target.height,
                    camera.transform.position.y - ___cloudOrigin.y, ___weather.thickness,
                    q.rayStep, o.frame.Signal.Rain) : 1;
                o.recording.scale = scale;
                o.inputGrid = q.cloudDepthPixelSize;
                o.outputGrid = o.spacingFailed || !o.depthReady ? o.inputGrid :
                    ViewSpacing(o.inputGrid, o.config.CloudEdges.Value, main, auxiliary && scale > 1,
                        scale, o.config.CloudMarch.Value);
                o.depthView = data;
                if (o.metrics != null)
                {
                    try
                    {
                        int spacing = o.outputGrid;
                        var view = o.metrics.For(camera, main);
                        view.Graph(target.width, target.height, q, spacing, scale);
                        o.recording.view = view;
                    }
                    catch (Exception e) { o.FailMetrics(e); }
                }
            }
            catch (Exception e)
            {
                o.failedView = true;
                o.log.LogWarning("无法取得云层视图，恢复原步长。" + e.Message);
            }
        }

        static void Tag(object data, int channel)
        {
            var o = active;
            if (o == null) return;
            var work = o.recording;
            work.channel = (CloudMetrics.Channel)channel;
            if (work.view == null && (work.scale <= 1 ||
                (work.channel != CloudMetrics.Channel.Depth && work.channel != CloudMetrics.Channel.March)))
            {
                if (o.pending.Count != 0) o.pending.Remove(data);
                return;
            }
            o.pending[data] = work;
        }

        static CloudMetrics.Sample BeginGraphPass(object data, IBaseCommandBuffer cmd)
        {
            var o = active;
            if (o == null) return default;
            o.executingScale = 1;
            if (o.pending.Count == 0 || !o.pending.TryGetValue(data, out var work)) return default;
            if (work.channel == CloudMetrics.Channel.Depth || work.channel == CloudMetrics.Channel.March)
                o.executingScale = work.scale;
            return work.view == null ? default : work.view.Begin(work.channel, cmd, null);
        }

        static void BeginCompute(object __0, ComputeGraphContext __1, out CloudMetrics.Sample __state)
            => __state = BeginGraphPass(__0, __1.cmd);
        static void BeginRaster(object __0, RasterGraphContext __1, out CloudMetrics.Sample __state)
            => __state = BeginGraphPass(__0, __1.cmd);
        static void EndGraphPass(CloudMetrics.Sample __state)
        {
            if (active != null) active.executingScale = 1;
            __state.End();
        }

        static float AdjustStep(float original) => active == null ? original : original * active.executingScale;

        static float CheckShadow(float original, VolumetricCloudFeature feature, in CameraData data,
            bool recentDisruption, int disruptions)
        {
            var o = active;
            if (o == null) return original;
            o.scheduled = false;
            o.shadowView = null;
            if (!o.shadowReady || o.failedShadow) return original;
            try
            {
                if (!o.frame.IsCurrent) return original;
                var camera = data.camera;
                bool main = data.renderType == CameraRenderType.Base && MainCameraView.Matches(camera);
                bool stable = Time.unscaledTime >= o.shadowHold && !recentDisruption && disruptions == 0;
                float period = ShadowPeriod(o.config.CloudShadow.Value, original, main, stable);
                if (o.metrics != null && camera)
                {
                    try
                    {
                        var view = o.metrics.For(camera, main);
                        view.Shadow((Quality)o.qualityField.GetValue(feature), period);
                        o.shadowView = view;
                    }
                    catch (Exception e) { o.FailMetrics(e); }
                }
                return period;
            }
            catch (Exception e)
            {
                o.failedShadow = true;
                o.log.LogWarning("云影检查已恢复原版。" + e.Message);
                return original;
            }
        }

        static void TimerCheck()
        {
            if (active == null) return;
            active.scheduled = true;
            if (active.shadowView != null) active.shadowView.checks++;
        }

        static void StartShadow(CommandBuffer cmd, int channel)
        {
            var o = active;
            if (o == null) return;
            var v = o.shadowView;
            o.shadowSample = default;
            if (v == null) return;
            if (channel == (int)CloudMetrics.Channel.Full && !o.scheduled) v.forced++;
            o.shadowSample = v.Begin((CloudMetrics.Channel)channel, null, cmd);
        }

        static void EndShadow()
        {
            if (active == null) return;
            active.shadowSample.End();
            active.shadowSample = default;
        }

        static CodeInstruction Invoke(string name) => new CodeInstruction(OpCodes.Call,
            typeof(CloudRenderer).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic));

        static int One(List<CodeInstruction> code, Predicate<CodeInstruction> test)
        {
            int i = code.FindIndex(test);
            if (i < 0 || code.FindLastIndex(test) != i) throw new InvalidOperationException("云渲染接口已变化");
            return i;
        }

        static IEnumerable<CodeInstruction> TagGraphPass(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var channel = original.Name switch {
                "RecordHazeMaskPass" => CloudMetrics.Channel.Haze,
                "RecordCloudDepthPass" => CloudMetrics.Channel.Depth,
                "RecordRaymarchPass" => CloudMetrics.Channel.March,
                "RecordCompositePass" => CloudMetrics.Channel.Composite,
                _ => throw new MissingMethodException(original.Name)
            };
            var code = new List<CodeInstruction>(instructions);
            int i = One(code, c => c.opcode == OpCodes.Stfld && c.operand is FieldInfo f &&
                f.Name == "pass" && f.FieldType == original.DeclaringType && f.DeclaringType.IsClass);
            if (i < 2 || code[i-1].opcode != OpCodes.Ldarg_0 || code[i-1].labels.Count != 0)
                throw new InvalidOperationException("无法关联云通道");
            // The stack already contains the graph's passData immediately before ldarg.0.
            code.InsertRange(i-1, new[] { new CodeInstruction(OpCodes.Dup),
                new CodeInstruction(OpCodes.Ldc_I4, (int)channel), Invoke(nameof(Tag)) });
            return code;
        }

        static IEnumerable<CodeInstruction> ScaleStep(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            int i = One(code, c => c.opcode == OpCodes.Ldfld && c.operand is FieldInfo f &&
                f.DeclaringType == typeof(Quality) && f.Name == nameof(Quality.rayStep) && f.FieldType == typeof(float));
            if (!((code[i+1].operand as MethodInfo)?.Name is "SetComputeFloatParam" or "SetFloat"))
                throw new InvalidOperationException("步长用途已变化");
            code.Insert(i+1, Invoke(nameof(AdjustStep)));
            return code;
        }

        static IEnumerable<CodeInstruction> ShadowGate(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = new List<CodeInstruction>(instructions);
            FieldInfo Find(string name, Type type)
            {
                var f = typeof(VolumetricCloudFeature).GetField(name,
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                return f != null && !f.IsStatic && f.FieldType == type ? f : throw new MissingFieldException(name);
            }
            int i = One(code, c => c.opcode == OpCodes.Ldfld && c.operand is FieldInfo f &&
                f.DeclaringType == typeof(Quality) && f.Name == nameof(Quality.shadowUpdateInterval) && f.FieldType == typeof(float));
            var last = Find("lastShadowConditions", typeof(float));
            int timer = One(code, c => c.opcode == OpCodes.Ldfld && last.Equals(c.operand));
            var args = original.GetParameters();
            if (args.Length != 2 || args[1].ParameterType != typeof(CameraData).MakeByRefType() ||
                timer <= i || code[i+1].opcode != OpCodes.Clt_Un ||
                !code.Exists(c => c.opcode == OpCodes.Ldobj && Equals(c.operand, typeof(CameraData))))
                throw new InvalidOperationException("云影计时条件已变化");
            // The original forced-refresh branches skip the lastShadowConditions read.
            code.Insert(timer+1, Invoke(nameof(TimerCheck)));
            code.InsertRange(i+1, new[] {
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_2),
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldfld, Find("shadowHadDisruptions", typeof(bool))),
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldfld, Find("disruptionCount", typeof(int))),
                Invoke(nameof(CheckShadow)) });
            return code;
        }

        static IEnumerable<CodeInstruction> ShadowMarkers(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = new List<CodeInstruction>(instructions);
            int start = One(code, c => c.opcode == OpCodes.Call && c.operand is MethodInfo m &&
                m.DeclaringType == typeof(CommandBufferPool) && m.Name == "Get" && m.ReturnType == typeof(CommandBuffer));
            int end = One(code, c => c.opcode == OpCodes.Call && c.operand is MethodInfo m &&
                m.DeclaringType == typeof(Graphics) && m.Name == "ExecuteCommandBuffer");
            if (start >= end || code[end].labels.Count != 0) throw new InvalidOperationException("云影指令顺序已变化");
            int id = (int)(original.Name == "DispatchShadow" ? CloudMetrics.Channel.Full : CloudMetrics.Channel.Hole);
            code.Insert(end, Invoke(nameof(EndShadow)));
            code.InsertRange(start+1, new[] { new CodeInstruction(OpCodes.Dup),
                new CodeInstruction(OpCodes.Ldc_I4, id), Invoke(nameof(StartShadow)) });
            return code;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace DawnVisualPack
{
    internal sealed partial class NeuralBridge
    {
        // Scope resolution and jitter to the main display stack. No pipeline asset
        // writes, no references to URP's compatibility-mode render targets.
        const BindingFlags Internal = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        static readonly FieldInfo GraphEnabled = typeof(UniversalRenderPipeline).GetField("useRenderGraph", Internal);
        static readonly FieldInfo Scaling = typeof(UniversalCameraData).GetField("imageScalingMode", Internal);
        static readonly FieldInfo Filter = typeof(UniversalCameraData).GetField("upscalingFilter", Internal);
        object noScaling, linear;
        GraphPass inputs, before, after, resolve;
        CockpitPass cockpit;
        Camera selected;
        int selectedFrame = -1, requestedFrame = -1, missedFrames;
        bool loggedInputs, loggedOutput, loggedCockpit, loggedSkip;
        bool requestedGeometry;
        static MethodInfo[] PipelineTargets()
        {
            var pipeline = typeof(UniversalRenderPipeline);
            var taa = pipeline.Assembly.GetType("UnityEngine.Rendering.Universal.TemporalAA", true);
            return new[] {
                pipeline.GetMethod("InitializeStackedCameraData", Internal, null,
                    new[] { typeof(Camera), typeof(UniversalAdditionalCameraData), typeof(UniversalCameraData) }, null),
                pipeline.GetMethod("CreateCameraData", Internal, null,
                    new[] { typeof(ContextContainer), typeof(Camera), typeof(UniversalAdditionalCameraData) }, null),
                taa.GetMethod("CalculateJitterMatrix", Internal),
                typeof(ScriptableRenderer).GetMethod("AddRenderPasses", Internal, null,
                    new[] { typeof(RenderingData).MakeByRefType() }, null)
            };
        }

        internal static void ValidatePipeline()
        {
            var targets = PipelineTargets();
            if (Array.Exists(targets, t => t == null) || targets[1].ReturnType != typeof(UniversalCameraData) ||
                targets[2].ReturnType != typeof(Matrix4x4) || targets[2].GetParameters()[0].ParameterType != typeof(UniversalCameraData) ||
                GraphEnabled?.FieldType != typeof(bool) || !GraphEnabled.IsStatic || Scaling == null || Filter == null ||
                !Enum.IsDefined(Scaling.FieldType, "None") || !Enum.IsDefined(Filter.FieldType, "Linear"))
                throw new InvalidOperationException("当前游戏的 Unity 6 渲染接口不匹配。");
        }

        void InstallPipeline()
        {
            noScaling = Enum.Parse(Scaling.FieldType, "None");
            linear = Enum.Parse(Filter.FieldType, "Linear");
            inputs = new GraphPass(Stage.World, RenderPassEvent.BeforeRenderingPostProcessing);
            before = new GraphPass(Stage.BeforeCockpit, (RenderPassEvent)((int)RenderPassEvent.BeforeRenderingOpaques - 1));
            after = new GraphPass(Stage.AfterCockpit, RenderPassEvent.BeforeRenderingPostProcessing);
            cockpit = new CockpitPass();
            // At 600 URP keeps the scene in an intermediate target, then reads
            // resourceData.cameraColor for its final display blit and overlay UI.
            resolve = new GraphPass(Stage.Resolve, RenderPassEvent.AfterRenderingPostProcessing);
            var targets = PipelineTargets();
            var handlers = new[] { nameof(ScaleStack), nameof(PrepareCamera), nameof(Jitter), nameof(Enqueue) };
            for (int i = 0; i < targets.Length; i++)
                patches.Patch(targets[i], postfix: new HarmonyMethod(typeof(NeuralBridge), handlers[i]));
        }

        static bool MainView(Camera camera) => MainCameraView.Matches(camera) &&
            camera.pixelWidth >= 32 && camera.pixelHeight >= 32;

        static void ScaleStack(Camera __0, UniversalCameraData __2)
        {
            var p = self;
            if (!Active || !MainView(__0)) return;
            if (!(bool)GraphEnabled.GetValue(null))
            {
                p.Fail("未启用 Render Graph，保留原版渲染。");
                return;
            }
            int now = Time.frameCount;
            if (p.selectedFrame != now)
            {
                if (p.selectedFrame == now - 1 && p.resolved != now - 1)
                {
                    if (++p.missedFrames >= 8)
                    {
                        p.Fail("连续 8 帧未取得完整主相机画面，已恢复游戏渲染。");
                        return;
                    }
                }
                else p.missedFrames = 0;
                p.selectedFrame = now;
                p.selected = __0;
            }
            // CreateCameraData computes scaledWidth/Height immediately after this call.
            // The graph resolve is the sole upscale, including for stacked cameras.
            __2.renderScale = 1f / p.renderRatio;
            Scaling.SetValue(__2, p.noScaling);
            Filter.SetValue(__2, p.linear);
            __2.antialiasing = AntialiasingMode.None;
        }

        static bool Selected(Camera c) => Active && self.selectedFrame == Time.frameCount && c == self.selected;

        static void PrepareCamera(Camera __1, UniversalCameraData __result)
        {
            if (!Selected(__1)) return;
            __result.cameraTargetDescriptor.msaaSamples = 1;
            __result.cameraTargetDescriptor.bindMS = false;
        }

        static void Jitter(UniversalCameraData __0, ref Matrix4x4 __result)
        {
            if (!Selected(__0.camera) && !Selected(__0.baseCamera)) return;
            __0.antialiasing = AntialiasingMode.None;
            if (__0.renderType != CameraRenderType.Base)
            {
                __result = Matrix4x4.identity;
                return;
            }
            var d = __0.cameraTargetDescriptor;
            var j = self.WorldSample(__0.camera);
            __result = Matrix4x4.Translate(new Vector3(2 * j.x / Mathf.Max(1, d.width), 2 * j.y / Mathf.Max(1, d.height), 0));
        }

        static void Enqueue(ScriptableRenderer __instance, ref RenderingData __0)
        {
            if (!Active || !(__instance is UniversalRenderer)) return;
            var data = __0.cameraData;
            bool world = data.renderType == CameraRenderType.Base;
            if (!Selected(world ? data.camera : data.baseCamera) || data.camera.targetTexture) return;
            var p = self;
            data.antialiasing = AntialiasingMode.None;
            if (world)
            {
                if (p.requestedFrame == Time.frameCount) return;
                p.requestedFrame = Time.frameCount;
                p.requestedGeometry = false;
                __instance.EnqueuePass(p.inputs);
            }
            else if (p.baseFrame == Time.frameCount)
            {
                var manager = CameraStateManager.i;
                if ((manager && manager.cockpitCamRender == data.camera) || data.camera.name == "cockpitRenderer")
                {
                    __instance.EnqueuePass(p.before);
                    __instance.EnqueuePass(p.after);
                    if (p.NativePanelEnabled) __instance.EnqueuePass(p.cockpit);
                }
            }
            if (data.resolveFinalTarget) __instance.EnqueuePass(p.resolve);
        }

        enum Stage { World, BeforeCockpit, AfterCockpit, Resolve }

        sealed class GraphPass : ScriptableRenderPass
        {
            readonly Stage stage;
            readonly string label;
            public GraphPass(Stage stage, RenderPassEvent at)
            {
                this.stage = stage;
                label = "Boscali Neural / " + stage;
                renderPassEvent = at;
                requiresIntermediateTexture = true;
                if (stage == Stage.World || stage == Stage.AfterCockpit)
                    ConfigureInput(ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Motion);
            }

            sealed class Data
            {
                public NeuralBridge owner;
                public Camera camera;
                public Stage stage;
                public int frame;
                public TextureHandle source, depth, motion, destination;
                public CloudMotionInput cloud;
                public bool hasCloud;
                public Matrix4x4 view, projection;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer context)
            {
                var p = self;
                if (!Active || p.resolved == Time.frameCount) return;
                var camera = context.Get<UniversalCameraData>();
                var resources = context.Get<UniversalResourceData>();
                bool world = stage == Stage.World, final = stage == Stage.Resolve;
                if (!Selected(camera.renderType == CameraRenderType.Base ? camera.camera : camera.baseCamera)) return;
                if (final && !camera.resolveFinalTarget) return;
                bool geometry = world || stage == Stage.AfterCockpit;
                if ((!world && (resources.isActiveTargetBackBuffer || !resources.activeColorTexture.IsValid())) ||
                    (geometry && (!resources.cameraDepthTexture.IsValid() || !resources.motionVectorColor.IsValid())))
                {
                    if (!p.loggedSkip)
                    {
                        p.loggedSkip = true;
                        p.log.LogWarning("渲染输入未就绪，跳过本帧。阶段 " + stage + "，相机 " + camera.camera.name);
                    }
                    return;
                }
                var desc = camera.cameraTargetDescriptor;
                if (world)
                {
                    if (desc.width < 16 || desc.height < 16) return;
                    try { p.Targets(desc.width, desc.height, camera.camera.pixelWidth, camera.camera.pixelHeight); }
                    catch (Exception e) { p.Fail(e.Message); return; }
                    p.requestedGeometry = true;
                }
                if (!p.requestedGeometry || !p.output || p.requestedFrame != Time.frameCount) return;
                if (!world && !final && p.baseFrame != Time.frameCount) return;
                TextureHandle destination = default;
                if (final)
                {
                    destination = graph.CreateTexture(new TextureDesc(p.output.width, p.output.height) {
                        name = "Boscali DLSS display", format = GraphicsFormat.R16G16B16A16_SFloat,
                        msaaSamples = MSAASamples.None, filterMode = FilterMode.Bilinear,
                        wrapMode = TextureWrapMode.Clamp, clearBuffer = false
                    });
                }
                CloudMotionInput cloud = default;
                bool hasCloud = world && p.ResolveCloud(graph, context, camera.camera, out cloud);
                using (var builder = graph.AddUnsafePass<Data>(label, out var d))
                {
                    d.owner = p;
                    d.frame = Time.frameCount;
                    d.camera = camera.camera;
                    d.stage = stage;
                    d.cloud = cloud;
                    d.hasCloud = false;
                    if (world)
                    {
                        if (hasCloud)
                        {
                            try
                            {
                                builder.UseTexture(cloud.Texture, AccessFlags.Read);
                                d.hasCloud = true;
                            }
                            catch (Exception e) { CloudFailure(e); }
                        }
                        // The plugin consumes a non-jittered, top-left DXGI projection.
                        d.projection = GL.GetGPUProjectionMatrix(camera.camera.projectionMatrix, false);
                        d.view = camera.GetViewMatrix();
                        d.view.SetColumn(3, new Vector4(0, 0, 0, 1));
                    }
                    else
                    {
                        d.source = resources.activeColorTexture;
                        builder.UseTexture(d.source, AccessFlags.Read);
                    }
                    if (geometry)
                    {
                        d.depth = resources.cameraDepthTexture;
                        d.motion = resources.motionVectorColor;
                        builder.UseTexture(d.depth, AccessFlags.Read);
                        builder.UseTexture(d.motion, AccessFlags.Read);
                    }
                    if (final)
                    {
                        d.destination = destination;
                        builder.UseTexture(destination, AccessFlags.Write);
                    }
                    builder.AllowGlobalStateModification(true);
                    builder.AllowPassCulling(false);
                    builder.SetRenderFunc(static (Data data, UnsafeGraphContext ctx) =>
                        RecordCommands(data, CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd)));
                }
                if (final) resources.cameraColor = destination;
            }

            static void RecordCommands(Data d, CommandBuffer cmd)
            {
                var p = d.owner;
                bool valid = Active && self == p && d.frame == Time.frameCount && d.camera;
                if (d.stage == Stage.Resolve)
                {
                    RTHandle src = d.source, dst = d.destination;
                    try
                    {
                        if (valid && p.BuildScene(cmd, src, dst))
                        {
                            if (!p.loggedOutput)
                            {
                                p.loggedOutput = true;
                                p.log.LogInfo($"Render Graph 已提交场景 {p.color.width}×{p.color.height} → {p.output.width}×{p.output.height}，最终相机 {d.camera.name}。");
                            }
                            return;
                        }
                    }
                    catch (Exception ex) { p.Fail(ex.Message); }
                    cmd.Blit(src.nameID, dst.nameID);
                    return;
                }
                if (!valid) return;
                if (d.stage == Stage.BeforeCockpit)
                {
                    RTHandle source = d.source;
                    cmd.Blit(source.nameID, p.beforeCockpit, FlipY, TopLeft);
                    p.cockpitStart = d.frame;
                    return;
                }
                RTHandle depth = d.depth, motion = d.motion;
                if (depth == null || motion == null || !depth.rt || !motion.rt) return;
                if (d.stage == Stage.World)
                {
                    cmd.Blit(depth.rt, p.depth, FlipY, TopLeft);
                    cmd.Blit(motion.rt, p.motion, FlipY, TopLeft);
                    if (d.hasCloud) p.CaptureCloud(cmd, d.cloud, d.camera, d.frame);
                    p.baseCamera = d.camera;
                    p.projection = d.projection;
                    p.viewRotation = d.view;
                    p.baseFrame = d.frame;
                    if (!p.loggedInputs)
                    {
                        p.loggedInputs = true;
                        p.log.LogInfo($"Render Graph 主相机 {d.camera.name}，深度 {depth.rt.graphicsFormat}，运动矢量 {motion.rt.graphicsFormat}。");
                    }
                }
                else if (p.cockpitStart == d.frame)
                {
                    RTHandle source = d.source;
                    cmd.Blit(source.nameID, p.afterCockpit, FlipY, TopLeft);
                    cmd.Blit(depth.rt, p.cockpitDepth, FlipY, TopLeft);
                    cmd.Blit(motion.rt, p.cockpitMotion, FlipY, TopLeft);
                    p.cockpitNear = d.camera.nearClipPlane;
                    p.cockpitFar = d.camera.farClipPlane;
                    p.cockpitFrame = d.frame;
                }
            }
        }

        // Render a second coverage and instrument pass only on the cockpit
        // overlay. Both lists are created and declared during graph recording.
        sealed class CockpitPass : ScriptableRenderPass
        {
            readonly List<ShaderTagId> tags = new List<ShaderTagId> {
                new ShaderTagId("UniversalForward"), new ShaderTagId("UniversalForwardOnly"),
                new ShaderTagId("SRPDefaultUnlit")
            };
            sealed class Data
            {
                public NeuralBridge owner;
                public RendererListHandle solid, glass;
                public TextureHandle color, depth;
            }

            internal CockpitPass()
            {
                requiresIntermediateTexture = true;
                renderPassEvent = (RenderPassEvent)((int)RenderPassEvent.BeforeRenderingPostProcessing + 1);
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer context)
            {
                var p = self;
                if (!Active || p.baseFrame != Time.frameCount || !p.nativeDraw) return;
                var camera = context.Get<UniversalCameraData>();
                var render = context.Get<UniversalRenderingData>();
                var lights = context.Get<UniversalLightData>();
                var resources = context.Get<UniversalResourceData>();
                if (!resources.activeColorTexture.IsValid() || !resources.activeDepthTexture.IsValid()) return;
                RendererListHandle ListFor(bool transparent)
                {
                    var draw = RenderingUtils.CreateDrawingSettings(tags, render, camera, lights,
                        transparent ? SortingCriteria.CommonTransparent : SortingCriteria.CommonOpaque);
                    var filter = new FilteringSettings(transparent ? RenderQueueRange.transparent : RenderQueueRange.opaque,
                        camera.camera.cullingMask);
                    return graph.CreateRendererList(new RendererListParams(render.cullResults, draw, filter));
                }

                var solid = ListFor(false);
                var glass = ListFor(true);
                using (var builder = graph.AddUnsafePass<Data>("Boscali Neural / native instruments", out var d))
                {
                    d.owner = p;
                    d.solid = solid;
                    d.glass = glass;
                    d.color = resources.activeColorTexture;
                    d.depth = resources.activeDepthTexture;
                    builder.UseTexture(d.color, AccessFlags.Read);
                    builder.UseTexture(d.depth, AccessFlags.Read);
                    builder.UseRendererList(solid);
                    builder.UseRendererList(glass);
                    builder.AllowGlobalStateModification(true);
                    builder.AllowPassCulling(false);
                    builder.SetRenderFunc(static (Data pass, UnsafeGraphContext ctx) =>
                    {
                        var owner = pass.owner;
                        if (!Active || self != owner || owner.cockpitFrame != Time.frameCount) return;
                        var cmd = CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd);
                        int w = owner.output.width, h = owner.output.height;
                        cmd.SetRenderTarget(owner.nativeDraw);
                        cmd.SetViewport(new Rect(0, 0, w, h));
                        cmd.SetGlobalVector("_ScaledScreenParams", new Vector4(w, h, 1f + 1f / w, 1f + 1f / h));
                        cmd.ClearRenderTarget(true, true, Color.clear);
                        cmd.DrawRendererList(pass.solid);
                        cmd.Blit(owner.nativeDraw, owner.coverage, FlipY, TopLeft);
                        cmd.SetRenderTarget(owner.nativeDraw);
                        cmd.SetViewport(new Rect(0, 0, w, h));
                        cmd.DrawRendererList(pass.glass);
                        cmd.Blit(owner.nativeDraw, owner.nativeCockpit, FlipY, TopLeft);
                        RTHandle color = pass.color, depth = pass.depth;
                        cmd.SetRenderTarget(color.nameID, depth.nameID);
                        w = owner.color.width; h = owner.color.height;
                        cmd.SetViewport(new Rect(0, 0, w, h));
                        cmd.SetGlobalVector("_ScaledScreenParams", new Vector4(w, h, 1f + 1f / w, 1f + 1f / h));
                        owner.nativeFrame = Time.frameCount;
                        if (!owner.loggedCockpit)
                        {
                            owner.loggedCockpit = true;
                            owner.log.LogInfo("Render Graph 已提交原生分辨率座舱和遮罩。");
                        }
                    });
                }
            }
        }
    }
}

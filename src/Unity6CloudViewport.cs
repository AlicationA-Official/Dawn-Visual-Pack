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

namespace DawnVisualPack
{
    internal sealed partial class CloudRenderer
    {
        // The composite accounts for unused RTHandle space, but HeatDistortion
        // samples _VC_CloudTexture directly at normalized particle coordinates.
        // Keep a scaled RTHandle: CloudPass.GetViewports and sun shafts both
        // call GetScaledSize(viewport), which ignores fixed-size descriptors.
        sealed class CloudExtent
        {
            internal readonly Vector2Int size;
            internal readonly ScaleFunc resolve;

            CloudExtent(Vector2Int size)
            {
                this.size = size;
                resolve = Resolve;
            }

            // The graph can ask for either the maximum allocation or the live
            // viewport. Both must describe the same cloud image for this view.
            Vector2Int Resolve(Vector2Int reference) => size;

            internal static CloudExtent ForView(CloudExtent previous, int width, int height,
                int outputWidth, int outputHeight, Vector2 scale)
            {
                if (width < 1 || height < 1 || width > outputWidth || height > outputHeight ||
                    (width == outputWidth && height == outputHeight) ||
                    !(scale.x > 0 && scale.x <= 1 && scale.y > 0 && scale.y <= 1)) return null;
                // Same rounding as RTHandle.GetScaledSize for Vector2 scales.
                var size = new Vector2Int(Math.Max(1, (int)Math.Round(width * scale.x)),
                    Math.Max(1, (int)Math.Round(height * scale.y)));
                // Unity includes the delegate target in the pool key. Never
                // mutate a target still referenced by an earlier frame.
                return previous != null && previous.size == size ? previous : new CloudExtent(size);
            }
        }

        CloudExtent cloudExtent;
        bool viewportFailed, viewportReported, depthReady;

        void InstallCloudViewport(Type feature)
        {
            try
            {
                var pass = AccessTools.Inner(feature, "CloudPass");
                var record = AccessTools.DeclaredMethod(pass, "RecordRenderGraph",
                    new[] { typeof(RenderGraph), typeof(ContextContainer) });
                if (record == null || record.IsStatic) throw new MissingMethodException("CloudPass.RecordRenderGraph");
                hooks.Patch(record, transpiler: new HarmonyMethod(typeof(CloudRenderer), nameof(CloudTextures)));
            }
            catch (Exception e) { depthReady = false; log.LogWarning("原版云视图接口未接入，保留游戏分配。" + e.Message); }
        }

        // Patch the two descriptors independently so a game update can disable just one correction.
        internal static IEnumerable<CodeInstruction> CloudTextures(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            try { code = SizeCloudTexture(code); }
            catch (Exception e) { active?.log.LogWarning("保留原版云颜色纹理尺寸。" + e.Message); }
            try { BindMotionInput(code); }
            catch (Exception e) { active?.log.LogWarning("未能识别原版云图，保留游戏运动矢量。" + e.Message); }
            try
            {
                var adjusted = SizeCloudDepth(code);
                if (active != null) active.depthReady = true;
                return adjusted;
            }
            catch (Exception e) { active?.log.LogWarning("保留原版云深度间距。" + e.Message); return code; }
        }

        // The game only publishes _VC_CloudTexture when cloud depth is on.
        // Keep the color handle passed from raymarch to composite in this view.
        static void BindMotionInput(List<CodeInstruction> code)
        {
            int march = One(code, c => (c.operand as MethodInfo)?.Name == "RecordRaymarchPass");
            int composite = One(code, c => (c.operand as MethodInfo)?.Name == "RecordCompositePass");
            int load = march + 3;
            var args = ((MethodInfo)code[composite].operand).GetParameters();
            if (load >= composite || args.Length < 2 || args[0].ParameterType != typeof(RenderGraph) ||
                args[1].ParameterType != typeof(TextureHandle) || args[1].Name != "cloudTexture" ||
                code[march+1].opcode != OpCodes.Ldarg_0 || code[march+2].opcode != OpCodes.Ldarg_1 ||
                !code[load].IsLdloc() || code[load+1].labels.Count != 0)
                throw new InvalidOperationException("原版云合成参数已变化");
            code.InsertRange(load+1, new[] { new CodeInstruction(OpCodes.Dup),
                new CodeInstruction(OpCodes.Ldarg_2), Invoke(nameof(KeepCloudTexture)) });
        }

        static void KeepCloudTexture(TextureHandle texture, ContextContainer context)
        {
            if (!NeuralBridge.WantsCloudMotion) return;
            try { CloudMotionSources.Bind(texture, context); }
            catch (Exception ex) { NeuralBridge.CloudFailure(ex); }
        }

        internal static List<CodeInstruction> SizeCloudDepth(List<CodeInstruction> code)
        {
            // Two divisions, one each for width and height. Do not alter resolution on an unknown layout.
            var reads = new List<int>(2);
            for (int i = 0; i + 3 < code.Count; i++)
            {
                if (code[i].opcode != OpCodes.Ldfld || !(code[i].operand is FieldInfo field) ||
                    field.DeclaringType != typeof(VolumetricCloudQualitySettings) ||
                    field.Name != nameof(VolumetricCloudQualitySettings.cloudDepthPixelSize)) continue;
                if (field.FieldType != typeof(int) || code[i+1].opcode != OpCodes.Conv_R4 ||
                    code[i+2].opcode != OpCodes.Div || (code[i+3].operand as MethodInfo)?.Name != "CeilToInt")
                    throw new InvalidOperationException("Unknown cloud depth calculation");
                reads.Add(i);
            }
            if (reads.Count != 2) throw new InvalidOperationException("Expected two cloud depth dimensions");
            var adjust = typeof(CloudRenderer).GetMethod(nameof(DepthSpacing), BindingFlags.Static | BindingFlags.NonPublic);
            for (int i = reads.Count - 1; i >= 0; i--)
            {
                code.Insert(reads[i] + 1, new CodeInstruction(OpCodes.Ldarg_2));
                code.Insert(reads[i] + 2, new CodeInstruction(OpCodes.Call, adjust));
            }
            return code;
        }

        internal static int Spacing(int original, CloudEdgeMode mode, bool main) => !main ? original : mode switch
        {
            CloudEdgeMode.均衡 => Math.Min(original, 8),
            CloudEdgeMode.精细 => Math.Min(original, 6),
            CloudEdgeMode.超精细 => Math.Min(original, 4),
            _ => original
        };

        bool spacingFailed;
        (int, int) lastMain;
        bool reportedAux;

        static int DepthSpacing(int original, ContextContainer context)
        {
            var owner = active;
            if (owner == null || owner.spacingFailed || !owner.frame.IsCurrent) return original;
            var mode = owner.config.CloudEdges.Value;
            if (mode == CloudEdgeMode.原版 || mode == CloudEdgeMode.兼容) return original;
            try
            {
                var view = context.Get<UniversalCameraData>();
                // Both dimensions are recorded synchronously inside StartGraph's view.
                if (ReferenceEquals(view,owner.depthView) && owner.inputGrid == original)
                    return owner.outputGrid;
                bool main = view.renderType == CameraRenderType.Base && MainCameraView.Matches(view.camera);
                int spacing = Spacing(original, mode, main);
                if (main && owner.lastMain != (original, spacing))
                {
                    owner.lastMain = (original, spacing);
                    owner.log.LogInfo($"云深度间距 主视图 {original} → {spacing}。");
                }
                else if (!main && !owner.reportedAux)
                {
                    owner.reportedAux = true;
                    owner.log.LogInfo($"云深度间距 辅助视图沿用游戏设置，首次采样间距 {original}。");
                }
                return spacing;
            }
            catch (Exception e)
            {
                owner.spacingFailed = true;
                owner.log.LogWarning("视图识别失败，保留原版云深度间距。" + e.Message);
                return original;
            }
        }

        internal static List<CodeInstruction> SizeCloudTexture(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            var ctor = typeof(TextureDesc).GetConstructor(new[] { typeof(Vector2), typeof(bool), typeof(bool) });
            int match = -1;
            for (int i = 0; i + 3 < code.Count; ++i)
            {
                if (ctor == null || code[i].opcode != OpCodes.Call || !ctor.Equals(code[i].operand) ||
                    code[i+2].opcode != OpCodes.Ldstr || !Equals(code[i+2].operand, "_VolumetricCloudTexture") ||
                    code[i+3].opcode != OpCodes.Stfld || (code[i+3].operand as FieldInfo)?.Name != "name") continue;
                if (match >= 0) throw new InvalidOperationException("Ambiguous cloud texture descriptor.");
                match = i;
            }
            if (match < 0) throw new InvalidOperationException("Cloud texture descriptor not found.");
            // Preserve the branch labels on the first instruction. The existing
            // ref, scale and two flags are followed by the camera frame data.
            code[match].opcode = OpCodes.Ldarg_2;
            code[match].operand = null;
            code.Insert(match + 1, new CodeInstruction(OpCodes.Call, typeof(CloudRenderer)
                .GetMethod(nameof(CreateCloudTexture), BindingFlags.NonPublic | BindingFlags.Static)));
            return code;
        }

        static void CreateCloudTexture(ref TextureDesc desc, Vector2 scale, bool dynamicScale,
            bool xrReady, ContextContainer frame)
        {
            desc = new TextureDesc(scale, dynamicScale, xrReady);
            var owner = active;
            if (owner == null || owner.viewportFailed || dynamicScale || xrReady) return;
            try
            {
                var view = frame.Get<UniversalCameraData>();
                var camera = view.camera;
                if (view.renderType != CameraRenderType.Base || !MainCameraView.Matches(camera)) return;
                var target = view.cameraTargetDescriptor;
                var extent = CloudExtent.ForView(owner.cloudExtent, target.width, target.height,
                    camera.pixelWidth, camera.pixelHeight, scale);
                if (extent == null) return;
                owner.cloudExtent = extent;
                desc = new TextureDesc(extent.resolve, dynamicScale, xrReady);
                if (!owner.viewportReported)
                {
                    owner.viewportReported = true;
                    owner.log.LogInfo($"热浪云纹理校正已启用，场景 {target.width}×{target.height}，云纹理 {extent.size.x}×{extent.size.y}。");
                }
            }
            catch (Exception e)
            {
                owner.viewportFailed = true;
                desc = new TextureDesc(scale, dynamicScale, xrReady);
                owner.log.LogWarning("热浪云纹理校正已回退原版。" + e.Message);
            }
        }
    }
}

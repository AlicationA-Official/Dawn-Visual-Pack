using System.Collections.Generic;
using System.Reflection;
using NuclearOption.SavedMission;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

[assembly: AssemblyVersion("0.3.0.0")]

namespace DawnVisualPack.Unity6
{
    // Shared by the weather core and the Unity 6 renderer. Limit the initial
    // slope of large jumps and ease into the target without overshooting it.
    public static class CloudTransition
    {
        public static float Step(float value, float target, float dt, float limit)
        {
            if (!(dt > 0f) || !float.IsFinite(target)) return value;
            if (!float.IsFinite(value)) return target;
            dt = System.Math.Min(dt, 0.25f);
            float error = target - value;
            float step = error * (float)(1.0 - System.Math.Exp(-dt / 10.0));
            return value + System.Math.Clamp(step, -dt * limit, dt * limit);
        }

        public static float Cover(float value, float target, float dt) => Step(value, target, dt, .025f);
        public static float Height(float value, float target, float dt) => Step(value, target, dt, 20f);
    }

    public static class GameApi
    {
        static readonly FieldInfo NightVolume = typeof(NightVision).GetField("postProcessing",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        public static Volume VolumeOf(NightVision night) => NightVolume?.GetValue(night) as Volume;
        public static bool NightEnabled(NightVision night)
        {
            var volume = VolumeOf(night);
            return volume != null && volume.enabled;
        }

        public static bool SelectNight(bool selected)
        {
            var night = NightVision.i;
            if (night == null || VolumeOf(night) == null) return false;
            if (NightEnabled(night) != selected) NightVision.Toggle();
            return NightEnabled(night) == selected;
        }

        public static Texture SkyTexture(LevelInfo level)
        {
            var sky = RenderSettings.customReflectionTexture;
            return sky != null ? sky : ReflectionProbe.defaultTexture;
        }

        // Preserve null entries and cargo-only slots so indices still match hardpoints.
        public static List<WeaponMount> Weapons(Loadout loadout)
        {
            var mounts = loadout?.mounts;
            if (mounts == null) return null;
            var result = new List<WeaponMount>(mounts.Count);
            for (int i = 0; i < mounts.Count; ++i) result.Add(mounts[i].WeaponMount);
            return result;
        }
    }

    // Values are scoped to one camera and one graph pass. Never cache a graph
    // resource in a feature or read the renderer's legacy target in graph mode.
    public sealed class Frame
    {
        public Camera camera;
        public RenderTextureDescriptor cameraTargetDescriptor;
        public Matrix4x4 projection;
        internal ShaftLight sunlight;
        public float ShaftStrength => sunlight.Strength;
        public float ShaftReach => sunlight.Reach;
        public float ShaftGlow => sunlight.Glow;
        public float ShaftBlur => sunlight.Blur;
        public float ShaftOcclusion => sunlight.Occlusion;
        public Frame renderer => this;
        public RTHandle cameraColorTargetHandle { get; internal set; }
        public RTHandle cameraDepthTargetHandle { get; internal set; }
        public Matrix4x4 GetProjectionMatrix(int eye) => projection;
    }

    public abstract class VisualPass : ScriptableRenderPass
    {
        readonly bool sunShafts;
        protected VisualPass()
        {
            requiresIntermediateTexture = true;
            sunShafts = GetType().Name == "SunShaftsPass";
        }
        bool NeedsNativeMask => sunShafts && LevelInfo.i != null && LevelInfo.i.useVolumetricClouds;
        public abstract void Draw(CommandBuffer cmd, Frame frame);

        sealed class PassData
        {
            public VisualPass pass;
            public readonly Frame frame = new Frame();
            public TextureHandle color, depth, clouds;
            public bool nativeMask;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer data)
        {
            var resources = data.Get<UniversalResourceData>();
            var camera = data.Get<UniversalCameraData>();
            var color = resources.activeColorTexture;
            var depth = resources.activeDepthTexture;
            if (!color.IsValid() || !depth.IsValid()) return;
            bool native = NeedsNativeMask;
            TextureHandle cloud = default;
            if (sunShafts && ShaftLight.Current.Strength <= 0f) return;
            if (native && !NativeSunMask.Resolve(graph, out cloud)) return;
            using (var builder = graph.AddUnsafePass<PassData>("拂晓美化包 / " + GetType().Name, out var pass))
            {
                pass.pass = this;
                pass.color = color;
                pass.depth = depth;
                pass.nativeMask = native;
                pass.clouds = cloud;
                pass.frame.sunlight = ShaftLight.Current;
                if (native) builder.UseTexture(cloud, AccessFlags.Read);
                pass.frame.camera = camera.camera;
                pass.frame.cameraTargetDescriptor = camera.cameraTargetDescriptor;
                pass.frame.projection = camera.GetProjectionMatrix();
                builder.UseTexture(color, AccessFlags.ReadWrite);
                builder.UseTexture(depth, AccessFlags.Read);
                var sampledDepth = resources.cameraDepthTexture;
                if (sampledDepth.IsValid() && !sampledDepth.Equals(depth))
                    builder.UseTexture(sampledDepth, AccessFlags.Read);
                builder.AllowGlobalStateModification(true);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (PassData p, UnsafeGraphContext context) =>
                {
                    p.frame.cameraColorTargetHandle = p.color;
                    p.frame.cameraDepthTargetHandle = p.depth;
                    var cmd = CommandBufferHelpers.GetNativeCommandBuffer(context.cmd);
                    if (p.nativeMask) NativeSunMask.Draw(p.pass, cmd, p.frame, p.clouds);
                    else p.pass.Draw(cmd, p.frame);
                });
            }
        }

#pragma warning disable CS0618, CS0672
        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            // There is no camera-scoped native cloud export in the legacy path.
            if (NeedsNativeMask) return;
            ref var camera = ref renderingData.cameraData;
            var cmd = CommandBufferPool.Get(GetType().Name);
            try
            {
                Draw(cmd, new Frame {
                    sunlight = ShaftLight.Current,
                    camera = camera.camera, cameraTargetDescriptor = camera.cameraTargetDescriptor,
                    projection = camera.GetProjectionMatrix(),
                    cameraColorTargetHandle = camera.renderer.cameraColorTargetHandle,
                    cameraDepthTargetHandle = camera.renderer.cameraDepthTargetHandle
                });
                context.ExecuteCommandBuffer(cmd);
            }
            finally { CommandBufferPool.Release(cmd); }
        }
#pragma warning restore CS0618, CS0672
    }
}

using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace DawnVisualPack.Unity6
{
    // Store values, never graph resources, across camera recordings.
    public struct ShaftLight
    {
        public static ShaftLight Current = Tune(1f, 0.78f, 0.5f, 1f, false, 0f, 0f, 0f);
        public float Strength, Reach, Glow, Blur, Occlusion;

        static float Unit(float n) => float.IsNaN(n) ? 0f : Math.Max(0f, Math.Min(n, 1f));
        static float Smooth(float t) { t = Unit(t); return t*t*(3f - 2f*t); }

        public static ShaftLight Tune(float gain, float reach, float softness, float occlusion,
            bool native, float cover, float rain, float fog)
        {
            // The low-spec cloud pass already supplies weather-specific transmission.
            // For native clouds use the smoothed weather signal only for the envelope.
            // The per-pixel opening is taken from the current raymarch texture.
            float weather = 1f;
            if (native)
            {
                float broken = Smooth((cover - 0.05f) / 0.4f);
                float overcast = Smooth((cover - 0.60f) / 0.32f);
                weather = (0.38f + 0.62f * broken) * (1f - 0.94f * overcast)
                    * (1f - 0.85f * Unit(rain)) * (1f - 0.9f * Unit(fog));
            }
            return new ShaftLight {
                Strength = 0.22f * (2f * Unit(gain * 0.5f)) * weather,
                Reach = Math.Max(0.05f, Unit(reach)),
                Glow = 0.20f + 0.24f * Unit(softness),
                Blur = 0.10f + 0.30f * Unit(softness),
                Occlusion = Unit(occlusion)
            };
        }
    }

    internal static class NativeSunMask
    {
        static readonly int Cloud = Shader.PropertyToID("_VC_CloudTexture");
        static readonly int Cover = Shader.PropertyToID("_BoscaliCloudCover");
        static readonly int Valid = Shader.PropertyToID("_BoscaliCloudCoverFrame");
        static readonly int Cropped = Shader.PropertyToID("_BSV_ShaftViewport");
        static readonly Func<RenderGraph,int,TextureHandle> Lookup = FindLookup();
        static bool reportedReady, reportedMissing;

        // The game exports its RGBA raymarch result after the cloud composite.
        // GetGlobal resolves the handle in this graph, unlike Shader.GetGlobalTexture
        // which can still point to an earlier camera during graph recording.
        static Func<RenderGraph,int,TextureHandle> FindLookup()
        {
            try
            {
                var method = typeof(RenderGraph).GetMethod("GetGlobal",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, new[] { typeof(int) }, null);
                if (method == null || method.ReturnType != typeof(TextureHandle)) return null;
                return (Func<RenderGraph,int,TextureHandle>)Delegate.CreateDelegate(
                    typeof(Func<RenderGraph,int,TextureHandle>), method);
            }
            catch (Exception e) { Missing(e.Message); return null; }
        }

        static void Missing(string reason)
        {
            if (reportedMissing) return;
            reportedMissing = true;
            Debug.LogWarning("[拂晓光束] 缺少本帧原版云层遮罩，已跳过附加光束。" + reason);
        }

        internal static bool Resolve(RenderGraph graph, out TextureHandle texture)
        {
            texture = default;
            try
            {
                if (Lookup != null) texture = Lookup(graph, Cloud);
                if (texture.IsValid()) return true;
                Missing(Lookup == null ? "渲染图接口不可用。" : "相机未提供云层纹理。");
            }
            catch (Exception e) { Missing(e.Message); }
            return false;
        }

        internal static void Draw(VisualPass pass, CommandBuffer cmd, Frame frame, RTHandle texture)
        {
            if (texture == null || texture.rt == null) { Missing("无有效纹理。"); return; }
            var size = texture.GetScaledSize(texture.rtHandleProperties.currentViewportSize);
            int width = texture.rt.width, height = texture.rt.height;
            if (size.x < 1 || size.y < 1 || size.x > width || size.y > height)
            {
                Missing("云层视口超出纹理。");
                return;
            }

            // Native output alpha is 1 - transmittance. This is exactly the
            // opacity expected by SunShafts, not the cloud depth in metres.
            bool crop = size.x != width || size.y != height;
            if (crop)
            {
                // RTHandles may retain a larger allocation after a resolution change.
                // Crop in GPU memory only; never sample the unused border.
                cmd.GetTemporaryRT(Cropped, Math.Max(1, frame.cameraTargetDescriptor.width / 4),
                    Math.Max(1, frame.cameraTargetDescriptor.height / 4), 0, FilterMode.Bilinear,
                    RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                cmd.Blit(texture.nameID, new RenderTargetIdentifier(Cropped),
                    new Vector2((float)size.x / width, (float)size.y / height), Vector2.zero);
                cmd.SetRenderTarget(frame.cameraColorTargetHandle.nameID, frame.cameraDepthTargetHandle.nameID);
            }
            cmd.SetGlobalTexture(Cover, crop ? new RenderTargetIdentifier(Cropped) : texture.nameID);
            cmd.SetGlobalFloat(Valid, 1f);
            try
            {
                pass.Draw(cmd, frame);
                if (!reportedReady)
                {
                    reportedReady = true;
                    Debug.Log($"[拂晓光束] 已绑定原版云层透明度 {size.x}×{size.y}，视口裁剪 {crop}。");
                }
            }
            finally
            {
                cmd.SetGlobalFloat(Valid, 0f);
                cmd.SetGlobalTexture(Cover, Texture2D.blackTexture);
                if (crop) cmd.ReleaseTemporaryRT(Cropped);
            }
        }
    }
}

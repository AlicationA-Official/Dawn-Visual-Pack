// Adapted from Talon-One-Fighter-Squadron/nuclear-option-frame-generation v0.5.2,
// src/Plugin.cs (MIT, copyright 2026 Talon-One-Fighter-Squadron).
// Only the URP inputs and the native upscaler path are used. OptiScaler owns presentation.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Experimental.Rendering;
using Quality = DawnVisualPack.NeuralSettings.Resolution;

namespace DawnVisualPack
{
    [DefaultExecutionOrder(-31000)]
    internal sealed partial class NeuralBridge : MonoBehaviour
    {
        const string Native = "NuclearDLSSBridge";
        [DllImport(Native, CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern IntPtr Setup(string lib, string logs, out int first);
        [DllImport(Native)]
        static extern IntPtr Pack(ref Frame f);
        [DllImport(Native, CharSet = CharSet.Ansi, ExactSpelling = true)]
        static extern void Status(out int state, out int max, out int dyn, out int frames, out int sr, StringBuilder text, int length);
        [DllImport(Native)]
        static extern int GetAdapterFeatures();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern IntPtr GetModuleHandleW(string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true)]
        static extern IntPtr GetProcAddress(IntPtr module, string name);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate int ReadStats(out double seconds, out double avg, out double low, out double worst, out uint spikes);
        ReadStats readStats;
        [StructLayout(LayoutKind.Sequential)]
        struct Frame
        {
            public int index, mode, generated, reset, w, h, ow, oh;
            public float jx, jy, near, far, fov, aspect;
            // Unity stores columns contiguously. These bytes represent the transposed,
            // row-vector matrices required by Streamline.
            public Matrix4x4 proj, inverse, clipToPrev, prevToClip;
            public Vector3 pos, up, right, forward;
            public IntPtr color, depth, motion, output, hudless, final;
            public IntPtr prevColor, beforeCockpit, afterCockpit, cockpitDepth, cockpitMotion, mergedDepth, backwardMotion, ui;
            public float cockpitNear, cockpitFar, deltaJitterX, deltaJitterY;
            public int hasCockpit, flags;
            public IntPtr nativeCockpit, detailed, coverage, worldInput, worldMotion;
            public float frameTimeMs;
        }

        static NeuralBridge self;
        NeuralSettings settings;
        ManualLogSource log;
        Quality ActiveQuality;
        int activeFeatures;
        float renderRatio;
        bool NativePanelEnabled, pauseNight, paused, sizeReady, failed;
        readonly NeuralEvidence evidence = new NeuralEvidence();
        int submittedAt = -1, lastEvaluation;
        float lastProgress;
        float nextStatus;
        int optimalW, optimalH, lastFlags;
        Harmony patches;
        IntPtr callback;
        int first, baseFrame = -1, resolved = -1, previousFrame = -2, previousId, previousMode = -1;
        readonly StringBuilder statusText = new StringBuilder(512);
        Camera baseCamera;
        Matrix4x4 projection, viewRotation, previousProjection, previousViewRotation;
        Vector2 previousJitter, frameJitter;
        int sampleFrame = -1, sampleCamera;
        int cockpitFrame = -1, cockpitStart = -1;
        float cockpitNear, cockpitFar, previousFov;
        int nativeFrame = -1;
        RenderTexture nativeDraw, nativeCockpit, detailed, coverage, worldInput, worldMotion;
        Vector3 prevPos, prevForward;
        RenderTexture color, depth, motion, output;
        static readonly Vector2 FlipY = new Vector2(1, -1), TopLeft = new Vector2(0, 1);
        RenderTexture prevColor, beforeCockpit, afterCockpit, cockpitDepth, cockpitMotion, mergedDepth, backwardMotion;
        Frame frame, geometry;
        IntPtr colorPtr, depthPtr, motionPtr, outputPtr;
        static bool Active => self != null && self.sizeReady && !self.failed && !self.paused;

        internal static void Install(GameObject root, NeuralSettings options, ManualLogSource logger)
        {
            if (!options.HasProfile)
                return;
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D12 || SystemInfo.graphicsDeviceVendorID != 0x10de)
            {
                options.Status = "此版本需要 NVIDIA 显卡和 DirectX 12";
                options.CloudStatus = "当前图形接口不支持";
                logger.LogWarning($"渲染增强未启动，当前接口 {SystemInfo.graphicsDeviceType}。请用 DirectX 12 启动。");
                return;
            }

            if (options.ToIni() != (string)AppDomain.CurrentDomain.GetData(NeuralSettings.ProfileKey))
            {
                options.Status = "配置已改变，请重启游戏";
                return;
            }

            var component = root.AddComponent<NeuralBridge>();
            component.settings = options;
            component.log = logger;
            component.activeFeatures = options.Effective;
            component.ActiveQuality = options.EffectiveQuality;
            component.renderRatio = component.ActiveQuality switch
            {
                Quality.质量 => 1.5f,
                Quality.平衡 => 1.7f,
                Quality.性能 => 2f,
                _ => 1f
            };
            component.NativePanelEnabled = options.Cockpit.Value;
            component.pauseNight = options.PauseNight.Value;
            self = component;
            try
            {
                component.Initialize();
            }
            catch (Exception ex)
            {
                component.Fail(ex.GetBaseException().Message);
                Destroy(component);
            }
        }

        void Initialize()
        {
            if (Marshal.SizeOf(typeof(Frame)) != 544) throw new InvalidOperationException("原生帧数据尺寸不匹配");
            ValidatePipeline();
            string dir = Path.Combine(NeuralSettings.Folder, "OptiScaler");
            var module = GetModuleHandleW("OptiScaler.dll");
            var stats = module == IntPtr.Zero ? IntPtr.Zero : GetProcAddress(module, "Bsv061ReadFrameStats");
            if (stats != IntPtr.Zero)
                readStats = (ReadStats)Marshal.GetDelegateForFunctionPointer(stats, typeof(ReadStats));
            callback = Setup(dir, NeuralSettings.Folder, out first);
            if (callback == IntPtr.Zero)
                throw new InvalidOperationException("无法访问 Unity DirectX 12 接口");
            patches = new Harmony(VisualPackPlugin.Guid + ".neural");
            InstallPipeline();
            Issue(0, IntPtr.Zero);
            log.LogInfo("Unity 6 Render Graph 已接入，等待 DirectX 12 画面。");
        }

        void Fail(string reason)
        {
            failed = true;
            settings.Status = "渲染已暂停 " + reason;
            log.LogWarning(settings.Status);
        }

        void Update()
        {
            if (failed || callback == IntPtr.Zero)
                return;
            try
            {
                Status(out int state, out _, out _, out _, out int evaluations, statusText, statusText.Capacity);
                if (state < 0)
                {
                    Fail(statusText.ToString());
                    return;
                }

                if (state != 1)
                    return;
                if ((GetAdapterFeatures() & 32) == 0)
                {
                    Fail("无法初始化时序超分输入 " + statusText);
                    return;
                }

                bool night = pauseNight && NightVision.i && Unity6.GameApi.NightEnabled(NightVision.i);
                if (night != paused)
                {
                    previousFrame = -2;
                    paused = night;
                    baseFrame = resolved = submittedAt = -1;
                    lastProgress = Time.unscaledTime;
                    log.LogInfo(night ? "进入夜视，暂停渲染增强。" : "退出夜视，重建渲染历史。");
                }

                optimalW = (int)(Screen.width / renderRatio);
                optimalH = (int)(Screen.height / renderRatio);
                sizeReady = optimalW >= 16 && optimalH >= 16;
                if (evaluations != lastEvaluation || !Active || submittedAt < Time.frameCount - 1)
                {
                    lastProgress = Time.unscaledTime;
                    lastEvaluation = evaluations;
                }
                else if (Time.unscaledTime - lastProgress > 6f && !paused)
                {
                    Fail("原生渲染连续 6 秒没有完成新帧，已恢复游戏分辨率。");
                    return;
                }
                if (Time.unscaledTime >= nextStatus)
                {
                    nextStatus = Time.unscaledTime + 2;
                    ReportMotion();
                    evidence.Poll(NeuralSettings.Folder, Time.unscaledTime);
                    if (paused) settings.Status = "夜视中，暂停增强";
                    else if (resolved < Time.frameCount - 3 || evaluations == 0) settings.Status = "等待游戏主相机输入";
                    else
                    {
                        string mode = (activeFeatures & NeuralCheck.SR) == 0 ? "超分关闭 · 原生抗锯齿" :
                            ActiveQuality == Quality.原生抗锯齿 ? "原生抗锯齿" : "超分辨率 · " + ActiveQuality;
                        settings.Status = $"{mode} · 已处理 {evaluations} 帧 · {color.width}×{color.height} → {output.width}×{output.height}\n" +
                            evidence.Describe(Time.unscaledTime, Loaded("nvngx_dlssnr.dll"), Loaded("libxess_fg.dll"), activeFeatures);
                        if (readStats != null && readStats(out var secs, out var avg, out var low, out var worst, out var spikes) != 0)
                            settings.Status += $"\n上个统计周期（{secs:F0} 秒，插帧前）\n平均帧时间 {avg:F1} 毫秒 · 1% 低帧率 {low:F1} 帧/秒" +
                                $"\n最长帧时间 {worst:F1} 毫秒 · 超过 50 毫秒 {spikes} 次";
                        if (!motionReported || motionFailed || capturedAt >= Time.frameCount - 2 || !settings.CloudMotion.Value)
                            evidence.Remember(evaluations, settings.Status, settings.CloudStatus);
                    }
                }
            }
            catch (Exception ex)
            {
                Fail(ex.Message);
            }
        }

        static bool Loaded(string file) => GetModuleHandleW(file) != IntPtr.Zero;
        void OnDestroy()
        {
            evidence.SaveLastScene(NeuralSettings.Folder);
            sizeReady = false;
            if (self == this)
                self = null;
            patches?.UnpatchSelf();
            Release();
        }

        static float Halton(int n, int b)
        {
            float x = 0, s = 1;
            while (n > 0)
            {
                s /= b;
                x += s * (n % b);
                n /= b;
            }

            return x;
        }

        Vector2 WorldSample(Camera camera)
        {
            int frame = Time.frameCount;
            if (sampleFrame == frame && sampleCamera == camera.GetInstanceID())
                return frameJitter;
            sampleCamera = camera.GetInstanceID();
            sampleFrame = frame;
            float scale = Screen.width / (float)Mathf.Max(1, optimalW);
            int phases = Mathf.Max(8, Mathf.CeilToInt(8 * scale * scale));
            int i = (frame % phases) + 1;
            frameJitter = new Vector2(Halton(i, 2) - 0.5f, Halton(i, 3) - 0.5f);
            return frameJitter;
        }

        static RenderTexture Tex(int w, int h, GraphicsFormat format, string name, bool uav = false)
        {
            var d = new RenderTextureDescriptor(w, h, format, 0)
            {
                msaaSamples = 1,
                enableRandomWrite = uav
            };
            var t = new RenderTexture(d)
            {
                name = "Nuclear DLSS " + name,
                filterMode = FilterMode.Bilinear
            };
            if (!t.Create())
                throw new InvalidOperationException("Allocating " + name);
            return t;
        }

        void Targets(int w, int h, int ow, int oh)
        {
            if (color && color.width == w && color.height == h && output.width == ow && output.height == oh)
            {
                if (!nativeDraw && NativePanelEnabled)
                    CreatePanelTargets(w, h, ow, oh);
                return;
            }

            Release();
            color = Tex(w, h, GraphicsFormat.R16G16B16A16_SFloat, "scene");
            depth = Tex(w, h, GraphicsFormat.R32_SFloat, "depth");
            motion = Tex(w, h, GraphicsFormat.R16G16_SFloat, "velocity");
            output = Tex(ow, oh, GraphicsFormat.R16G16B16A16_SFloat, "resolve", true);
            colorPtr = color.GetNativeTexturePtr();
            depthPtr = depth.GetNativeTexturePtr();
            motionPtr = motion.GetNativeTexturePtr();
            outputPtr = output.GetNativeTexturePtr();
            var rgba = GraphicsFormat.R16G16B16A16_SFloat;
            var rg = GraphicsFormat.R16G16_SFloat;
            var r = GraphicsFormat.R32_SFloat;
            prevColor = Tex(w, h, rgba, "previous color");
            beforeCockpit = Tex(w, h, rgba, "world before cockpit");
            afterCockpit = Tex(w, h, rgba, "world with cockpit");
            cockpitDepth = Tex(w, h, r, "cockpit depth");
            cockpitMotion = Tex(w, h, rg, "cockpit velocity");
            mergedDepth = Tex(w, h, r, "composed depth", true);
            backwardMotion = Tex(w, h, rg, "composed velocity", true);
            geometry = new Frame
            {
                prevColor = prevColor.GetNativeTexturePtr(),
                beforeCockpit = beforeCockpit.GetNativeTexturePtr(),
                afterCockpit = afterCockpit.GetNativeTexturePtr(),
                cockpitDepth = cockpitDepth.GetNativeTexturePtr(),
                cockpitMotion = cockpitMotion.GetNativeTexturePtr(),
                mergedDepth = mergedDepth.GetNativeTexturePtr(),
                backwardMotion = backwardMotion.GetNativeTexturePtr()
            };
            if (NativePanelEnabled)
                CreatePanelTargets(w, h, ow, oh);
            previousFrame = -2;
        }

        void CreatePanelTargets(int w, int h, int ow, int oh)
        {
            var rgba = GraphicsFormat.R16G16B16A16_SFloat;
            var cockpitDesc = new RenderTextureDescriptor(ow, oh, rgba, 24)
            {
                msaaSamples = 2
            };
            cockpitDesc.msaaSamples = SystemInfo.GetRenderTextureSupportedMSAASampleCount(cockpitDesc);
            nativeDraw = new RenderTexture(cockpitDesc)
            {
                name = "Nuclear DLSS native instrument geometry"
            };
            if (!nativeDraw.Create())
                throw new InvalidOperationException("Allocating native cockpit color and depth");
            nativeCockpit = Tex(ow, oh, rgba, "native cockpit foreground");
            detailed = Tex(ow, oh, rgba, "native cockpit composite", true);
            coverage = Tex(ow, oh, GraphicsFormat.R8G8B8A8_UNorm, "solid cockpit coverage");
            worldInput = Tex(w, h, rgba, "world color without cockpit", true);
            worldMotion = Tex(w, h, GraphicsFormat.R16G16_SFloat, "world backward motion", true);
            geometry.nativeCockpit = nativeCockpit.GetNativeTexturePtr();
            geometry.detailed = detailed.GetNativeTexturePtr();
            geometry.coverage = coverage.GetNativeTexturePtr();
            geometry.worldInput = worldInput.GetNativeTexturePtr();
            geometry.worldMotion = worldMotion.GetNativeTexturePtr();
        }

        void Release()
        {
            ReleaseMotion();
            foreach (var t in new[]
            {
                color,
                depth,
                motion,
                output,
                prevColor,
                beforeCockpit,
                afterCockpit,
                cockpitDepth,
                cockpitMotion,
                mergedDepth,
                backwardMotion,
                nativeDraw,
                nativeCockpit,
                detailed,
                coverage,
                worldInput,
                worldMotion
            }

            )
                if (t)
                    Destroy(t);
            color = depth = motion = output = null;
            nativeDraw = nativeCockpit = detailed = coverage = worldInput = worldMotion = null;
        }

        // The final camera has finished its own post processing. The unmanaged
        // bridge takes private, persistent textures only, never graph handles.
        bool BuildScene(CommandBuffer cmd, RTHandle source, RTHandle destination)
        {
            var p = this;
            int index = Time.frameCount;
            if (!Active || p.baseFrame != index || p.resolved == index || !baseCamera || !color) return false;
            var cam = p.baseCamera;
            var tr = cam.transform;
            var q = p.ActiveQuality;
            bool reset = p.previousFrame != index - 1 || cam.GetInstanceID() != p.previousId || (int)q != p.previousMode || Vector3.Distance(tr.position, p.prevPos) > 100 || Vector3.Dot(tr.forward, p.prevForward) < 0.7f || Mathf.Abs(cam.fieldOfView - p.previousFov) > 3;
            // Bit 16 requests the FidelityFX entry point, which OptiScaler routes to DLSS.
            int flags = 16 | (QualitySettings.vSyncCount > 0 ? 4 : 0);
            if (p.nativeFrame == index)
                flags |= 8;
            reset |= (flags & 27) != (p.lastFlags & 27);
            // Relative translation avoids subtracting two large world-space projection matrices near a floating-origin shift.
            var delta = reset ? Matrix4x4.identity : p.previousProjection * p.previousViewRotation * Matrix4x4.Translate(tr.position - p.prevPos) * p.viewRotation.inverse * p.projection.inverse;
            var j = p.sampleFrame == index && p.sampleCamera == cam.GetInstanceID() ? p.frameJitter : Vector2.zero;
            p.lastFlags = flags;
            p.frame = new Frame
            {
                index = index,
                mode = (int)q,
                generated = 0,
                reset = reset ? 1 : 0,
                flags = flags,
                w = p.color.width,
                h = p.color.height,
                ow = p.output.width,
                oh = p.output.height,
                // The projected image moves right/down by (+x,-y) in the top-left DXGI texture.
                // History UV lookup below maps in the opposite direction.
                jx = j.x,
                jy = -j.y,
                near = cam.nearClipPlane,
                far = cam.farClipPlane,
                fov = cam.fieldOfView * Mathf.Deg2Rad,
                aspect = cam.aspect,
                proj = p.projection,
                inverse = p.projection.inverse,
                clipToPrev = delta,
                prevToClip = delta.inverse,
                pos = tr.position,
                up = tr.up,
                right = tr.right,
                forward = tr.forward,
                color = p.colorPtr,
                depth = p.depthPtr,
                motion = p.motionPtr,
                output = p.outputPtr,
                prevColor = p.geometry.prevColor,
                beforeCockpit = p.geometry.beforeCockpit,
                afterCockpit = p.geometry.afterCockpit,
                cockpitDepth = p.geometry.cockpitDepth,
                cockpitMotion = p.geometry.cockpitMotion,
                mergedDepth = p.geometry.mergedDepth,
                backwardMotion = p.geometry.backwardMotion,
                cockpitNear = p.cockpitNear,
                cockpitFar = p.cockpitFar,
                hasCockpit = p.cockpitFrame == index ? 1 : 0,
                nativeCockpit = p.nativeFrame == index ? p.geometry.nativeCockpit : IntPtr.Zero,
                detailed = p.geometry.detailed,
                coverage = p.geometry.coverage,
                worldInput = p.geometry.worldInput,
                worldMotion = p.geometry.worldMotion,
                deltaJitterX = -j.x - p.previousJitter.x,
                deltaJitterY = j.y - p.previousJitter.y,
                frameTimeMs = Time.unscaledDeltaTime * 1000f
            };
            // Normalize the URP intermediates to the DXGI scanout orientation before NGX sees them.
            cmd.Blit(source.nameID, p.color, FlipY, TopLeft);
            cmd.Blit(source.nameID, p.output, FlipY, TopLeft); // Fallback on an NGX error.
            p.PrepareMotion(cmd, tr.position, reset, ref p.frame);
            var packet = Pack(ref p.frame);
            if (packet == IntPtr.Zero)
            {
                p.Fail("无法分配渲染帧");
                return false;
            }

            cmd.IssuePluginEventAndData(p.callback, p.first + 1, packet);
            cmd.CopyTexture(p.color, p.prevColor);
            var scene = p.nativeFrame == index ? p.detailed : p.output;
            cmd.Blit(scene, destination.nameID, FlipY, TopLeft);
            p.prevPos = tr.position;
            p.prevForward = tr.forward;
            p.previousProjection = p.projection;
            p.previousViewRotation = p.viewRotation;
            p.previousFov = cam.fieldOfView;
            p.previousJitter = new Vector2(-j.x, j.y);
            p.previousFrame = index;
            p.previousId = cam.GetInstanceID();
            p.previousMode = (int)q;
            if (p.submittedAt != index - 1) p.lastProgress = Time.unscaledTime;
            p.resolved = p.submittedAt = index;
            return true;
        }

        void Issue(int op, IntPtr data)
        {
            var cmd = CommandBufferPool.Get("Nuclear Option DLSS");
            cmd.IssuePluginEventAndData(callback, first + op, data);
            Graphics.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }
    }
}

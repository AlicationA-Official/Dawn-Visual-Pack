using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace DawnVisualPack
{
    internal sealed partial class NeuralBridge
    {
        // Independent of NuclearDLSSBridge.Frame. This stage can be absent on a
        // main-DLL-only installation without disabling any existing render feature.
        const string CloudPlugin = "DawnCloudMotion";
        [StructLayout(LayoutKind.Sequential)]
        internal struct CloudPacket
        {
            internal Matrix4x4 RayFromClip, PreviousClip;
            internal Vector4 ShiftBottom, Layer, Jitter, Options;
            internal IntPtr Depth, Motion, Cloud, History, LastDepth, Corrected;
        }
        [DllImport(CloudPlugin)] static extern IntPtr DawnMotionSetup(int bytes, out int id);
        [DllImport(CloudPlugin)] static extern IntPtr DawnMotionPack(ref CloudPacket packet);
        [DllImport(CloudPlugin)] static extern void DawnMotionDiscard(IntPtr packet);
        [DllImport(CloudPlugin)] static extern int DawnMotionStats(out int count, out int dropped);

        IntPtr cloudCallback;
        int cloudEvent, capturedAt = -1, historyAt = -1, countAtStart, droppedAtStart;
        bool motionFailed, motionReported, missingReported;
        CloudLayerMotion captured, lastLayer;
        CloudPacket handles;
        RenderTexture cloudA, cloudB, lastDepth, corrected;
        ICloudMotionSource lastSource;
        int capturedWidth, capturedHeight, cloudCamera;
        internal static bool WantsCloudMotion => Active && self.settings.CloudMotion.Value && !self.motionFailed;

        void MotionFailure(string reason)
        {
            if (motionFailed) return;
            motionFailed = true;
            historyAt = capturedAt = -1;
            settings.CloudStatus = "已退回游戏运动矢量。" + reason;
            log.LogWarning("阶段 4 云层运动 · " + settings.CloudStatus);
        }

        internal static void CloudFailure(Exception error)
        {
            if (self != null) self.MotionFailure(error.GetBaseException().Message);
        }

        bool ResolveCloud(RenderGraph graph, ContextContainer context, Camera camera, out CloudMotionInput input)
        {
            input = default;
            if (!WantsCloudMotion) return false;
            try
            {
                if (!CloudMotionSources.Resolve(graph, context, camera, out input))
                {
                    if (!missingReported && LevelInfo.i && LevelInfo.i.useVolumetricClouds)
                    {
                        missingReported = true;
                        log.LogInfo("阶段 4 云层运动 · 等待主视图的原版云纹理，暂用游戏矢量。");
                    }
                    return false;
                }
                if (cloudCallback == IntPtr.Zero)
                {
                    cloudCallback = DawnMotionSetup(Marshal.SizeOf(typeof(CloudPacket)), out cloudEvent);
                    if (cloudCallback == IntPtr.Zero) { MotionFailure("无法取得 DX12 图形接口。"); return false; }
                    int error = DawnMotionStats(out countAtStart, out droppedAtStart);
                    if (error != 0) { MotionFailure($"图形接口错误 0x{error:X8}"); return false; }
                }
                return true;
            }
            catch (Exception e) { CloudFailure(e); return false; }
        }

        void ReleaseMotion()
        {
            if (cloudA) Destroy(cloudA);
            if (cloudB) Destroy(cloudB);
            if (lastDepth) Destroy(lastDepth);
            if (corrected) Destroy(corrected);
            cloudA = cloudB = lastDepth = corrected = null;
            capturedAt = historyAt = -1;
            lastSource = null;
            handles = default;
        }

        void AllocateMotion()
        {
            int w=color.width, h=color.height;
            cloudA = Tex((w+2)/3, (h+2)/3, GraphicsFormat.R16G16B16A16_SFloat, "cloud current");
            cloudB = Tex(cloudA.width, cloudA.height, cloudA.graphicsFormat, "cloud previous");
            lastDepth = Tex(w, h, GraphicsFormat.R32_SFloat, "cloud previous depth");
            corrected = Tex(w, h, GraphicsFormat.R16G16_SFloat, "cloud protected velocity", true);
            handles = new CloudPacket {
                Depth = depthPtr, Motion = motionPtr,
                Cloud = cloudA.GetNativeTexturePtr(), History = cloudB.GetNativeTexturePtr(),
                LastDepth = lastDepth.GetNativeTexturePtr(), Corrected = corrected.GetNativeTexturePtr()
            };
        }

        void CaptureCloud(CommandBuffer cmd, CloudMotionInput input, Camera camera, int index)
        {
            if (!WantsCloudMotion || cloudCallback == IntPtr.Zero) return;
            try
            {
                RTHandle rt = input.Texture;
                if (rt == null || !rt.rt) return;
                var size = rt.useScaling ? rt.GetScaledSize(rt.rtHandleProperties.currentViewportSize)
                                         : new Vector2Int(rt.rt.width, rt.rt.height);
                if (size.x < 1 || size.y < 1 || size.x > rt.rt.width || size.y > rt.rt.height) return;
                if (!cloudA) AllocateMotion();
                int cameraId = camera.GetInstanceID();
                if (size.x != capturedWidth || size.y != capturedHeight || cameraId != cloudCamera ||
                    !ReferenceEquals(lastSource, CloudMotionSources.Override)) historyAt = -1;
                lastSource = CloudMotionSources.Override;
                cloudCamera = cameraId;
                capturedWidth = size.x;
                capturedHeight = size.y;
                float sx=(float)size.x/rt.rt.width, sy=(float)size.y/rt.rt.height;
                cmd.Blit(rt.rt, cloudA, new Vector2(sx,-sy), new Vector2(0,sy));
                captured = input.Layer;
                capturedAt = index;
            }
            catch (Exception e) { ReleaseMotion(); CloudFailure(e); }
        }

        // Record only after world/cockpit capture and just before the real bridge
        // event. Only the private world velocity pointer can change.
        void PrepareMotion(CommandBuffer cmd, Vector3 eye, bool reset, ref Frame f)
        {
            if (!WantsCloudMotion || capturedAt != f.index || cloudCallback == IntPtr.Zero) return;
            IntPtr packet = IntPtr.Zero;
            try
            {
                if (!reset && historyAt == f.index-1 && captured.Continuous(lastLayer))
                {
                    var delta = captured.Travel(lastLayer, eye-prevPos);
                    var data = handles;
                    data.RayFromClip = viewRotation.inverse * f.inverse;
                    data.PreviousClip = previousProjection * previousViewRotation;
                    data.ShiftBottom = new Vector4(delta.x, delta.y, delta.z, captured.Origin.y-eye.y);
                    data.Layer = new Vector4(captured.Thickness, captured.Range, f.w, f.h);
                    data.Jitter = new Vector4(f.jx, f.jy, f.deltaJitterX, f.deltaJitterY);
                    data.Options = new Vector4(captured.Direct ? 1 : 0,0,0,0);
                    packet = DawnMotionPack(ref data);
                    if (packet == IntPtr.Zero)
                    {
                        int hr = DawnMotionStats(out _,out _);
                        MotionFailure($"无法提交计算 0x{hr:X8}");
                        return;
                    }
                    // Even if the optional GPU event skips, the output is valid.
                    cmd.CopyTexture(motion,corrected);
                    cmd.IssuePluginEventAndData(cloudCallback,cloudEvent,packet);
                    packet = IntPtr.Zero;
                    f.motion = handles.Corrected;
                }
                cmd.CopyTexture(depth,lastDepth);
                (cloudA,cloudB) = (cloudB,cloudA);
                (handles.Cloud,handles.History) = (handles.History,handles.Cloud);
                historyAt = f.index;
                lastLayer = captured;
            }
            catch (Exception e)
            {
                f.motion = motionPtr;
                if (packet != IntPtr.Zero) DawnMotionDiscard(packet);
                CloudFailure(e);
            }
        }

        void ReportMotion()
        {
            if (!settings.CloudMotion.Value)
            {
                settings.CloudStatus = "已关闭";
                if (cloudA) ReleaseMotion();
                return;
            }
            if (motionFailed) return;
            if (paused || capturedAt < 0 || capturedAt < Time.frameCount-2)
            {
                settings.CloudStatus = paused ? "夜视暂停" : "等待主视图云层";
                return;
            }
            try
            {
                int error = DawnMotionStats(out int count,out int skipped);
                if (error != 0) { MotionFailure($"计算错误 0x{error:X8}"); return; }
                count -= countAtStart;
                skipped -= droppedAtStart;
                settings.CloudStatus = (captured.Direct ? "直接矢量" : "原版云估算") +
                    $" · 已提交 {count} 帧 · 跳过 {skipped} 帧";
                if (!motionReported && count>0)
                {
                    motionReported = true;
                    log.LogInfo("阶段 4 云层运动 · 轮廓保护已提交，" + settings.CloudStatus);
                }
            }
            catch (Exception e) { CloudFailure(e); }
        }
    }
}

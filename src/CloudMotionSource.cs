using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using NuclearOption.Effects.VolumetricClouds;

namespace DawnVisualPack
{
    // Resolve only while recording the current main camera graph. A voxel pass can
    // supply its own signed RGBA16F field instead of the layer reprojection model.
    internal interface ICloudMotionSource
    {
        bool TryResolve(RenderGraph graph, Camera camera, out CloudMotionInput input);
    }

    internal struct CloudMotionInput
    {
        // Same orientation and viewport as the Unity camera texture. In direct mode:
        // RG = unjittered previous UV - current UV (top-left origin), B = confidence,
        // A = opacity. Change Epoch on any discontinuity, including origin rebases.
        internal TextureHandle Texture;
        internal CloudLayerMotion Layer;

        internal static CloudMotionInput FromVelocity(TextureHandle velocity, int epoch) =>
            new CloudMotionInput { Texture = velocity, Layer = new CloudLayerMotion { Direct = true, Epoch = epoch } };
    }

    // No graph handles or textures may survive in the temporal state.
    internal struct CloudLayerMotion
    {
        internal int Epoch;
        internal bool Direct;
        internal Vector3 Origin;
        internal Vector2 Drift;
        internal float Thickness, Range;

        internal bool Continuous(CloudLayerMotion last)
        {
            if (Direct != last.Direct || Epoch != last.Epoch) return false;
            if (Direct) return true;
            return Thickness >= 1 && Thickness < 100000 && Range > 60 && Range < 1000000 &&
                Math.Abs(Thickness-last.Thickness) <= Math.Max(30, Thickness*.06f) &&
                (Origin-last.Origin).sqrMagnitude < 10000f && (Drift-last.Drift).sqrMagnitude < 2500f;
        }

        internal Vector3 Travel(CloudLayerMotion last, Vector3 eyeDelta) => Direct ? Vector3.zero :
            eyeDelta - (Origin-last.Origin) - new Vector3(Drift.x-last.Drift.x, 0, Drift.y-last.Drift.y);
    }

    internal static class CloudMotionSources
    {
        // A registered renderer owns the whole camera result. Never fill its gaps
        // with stale native cloud textures. Set to null before detaching it.
        internal static ICloudMotionSource Override { get; set; }
        // This item is owned and reset by the camera's graph, including when
        // multiple cameras record passes before any of them executes.
        sealed class NativeView : ContextItem
        {
            public int Frame = -1, Camera;
            public CloudMotionInput Input;
            public override void Reset() { Frame = -1; Camera = 0; Input = default; }
        }

        internal static void Capture(ContextContainer context, LevelInfo level, Vector3 origin,
            VolumetricCloudWeatherState weather, float range)
        {
            if (Override != null) return;
            var data = context.Get<UniversalCameraData>();
            if (data.renderType != CameraRenderType.Base || !MainCameraView.Matches(data.camera)) return;
            var settings = level.volumetricCloudSettings;
            if (!settings || settings.generation == null) return;
            var view = context.GetOrCreate<NativeView>();
            view.Input.Texture = default;
            view.Input.Layer = new CloudLayerMotion {
                Epoch = settings.GetInstanceID(), Origin = origin, Thickness = weather.thickness,
                Drift = level.volumetricCloudOffset * settings.generation.shapeAdvectionMultiplier, Range = range
            };
            view.Camera = data.camera.GetInstanceID();
            view.Frame = Time.frameCount;
        }

        internal static void Bind(TextureHandle texture, ContextContainer context)
        {
            if (context.Contains<NativeView>()) context.Get<NativeView>().Input.Texture = texture;
        }

        internal static bool Resolve(RenderGraph graph, ContextContainer context, Camera camera, out CloudMotionInput input)
        {
            input = default;
            if (Override != null) return Override.TryResolve(graph, camera, out input) && input.Texture.IsValid();
            if (!context.Contains<NativeView>()) return false;
            var view = context.Get<NativeView>();
            if (view.Frame != Time.frameCount || view.Camera != camera.GetInstanceID()) return false;
            input = view.Input;
            return input.Texture.IsValid();
        }
    }
}

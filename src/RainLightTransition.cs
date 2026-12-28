using System;
using UnityEngine;

namespace DawnVisualPack
{
    internal static class RainLightTransition
    {
        const float TimeConstant = 0.65f;

        internal static float BlendScalar(float previous, float target) =>
            Step(previous, target, Time.deltaTime);

        internal static Color BlendColour(Color previous, Color baseline, Color target)
        {
            Color neutral = PreserveHue(baseline, target);
            float elapsed = Time.deltaTime;
            return new Color(Step(previous.r, neutral.r, elapsed), Step(previous.g, neutral.g, elapsed),
                Step(previous.b, neutral.b, elapsed), Step(previous.a, neutral.a, elapsed));
        }

        internal static float Step(float previous, float target, float elapsed)
        {
            if (!(elapsed > 0f)) return previous;
            float delta = target - previous;
            if (MathF.Abs(delta) <= MathF.Max(1e-7f, MathF.Abs(target) * 0.0001f)) return target;
            float factor = 1f - MathF.Exp(-MathF.Min(elapsed, 0.1f) / TimeConstant);
            return previous + delta * factor;
        }

        internal static Color PreserveHue(Color baseline, Color target)
        {
            if (baseline.Equals(target)) return baseline;
            float sourceLuma = Luma(baseline);
            float targetLuma = Luma(target);
            if (sourceLuma <= 0.00001f)
                return new Color(targetLuma, targetLuma, targetLuma, baseline.a);

            float exposure = targetLuma / sourceLuma;
            float chroma = Chroma(baseline) * exposure;
            // Reproduce the original brightness and any desaturation, while keeping
            // the channel relationships of the native sky and ambient colours.
            float retained = chroma > 0.00001f ? MathF.Min(1f, Chroma(target) / chroma) : 0f;
            return new Color(
                targetLuma + (baseline.r * exposure - targetLuma) * retained,
                targetLuma + (baseline.g * exposure - targetLuma) * retained,
                targetLuma + (baseline.b * exposure - targetLuma) * retained, baseline.a);
        }

        static float Luma(Color value) => 0.2126f * value.r + 0.7152f * value.g + 0.0722f * value.b;

        static float Chroma(Color value) =>
            MathF.Max(value.r, MathF.Max(value.g, value.b)) - MathF.Min(value.r, MathF.Min(value.g, value.b));
    }
}

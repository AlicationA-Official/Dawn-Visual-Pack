using System;
using BoscaliSummer.Features.Command.Domain;
using UnityEngine;

namespace DawnVisualPack
{
    internal sealed class TerrainGridSight
    {
        internal const int Directions = 1080;
        const int StepMetres = 64;
        const int DownslopeSamples = 5;
        const float MarginMetres = 2f;
        const float Turn = 2f * MathF.PI;
        const int MaxSamples = (TerrainGridGeometry.MaxRange + 1_000 + StepMetres - 1) / StepMetres + DownslopeSamples + 1;

        float[] _slopes;
        int _stride;
        readonly int[] _lastSample = new int[Directions];
        readonly float[] _heights = new float[MaxSamples];
        readonly float[] _directionX = new float[Directions];
        readonly float[] _directionZ = new float[Directions];
        readonly Vector3[] _ridge = new Vector3[Directions];
        readonly bool[] _hasRidge = new bool[Directions];

        internal TerrainGridSight()
        {
            for (int i = 0; i < Directions; i++)
            {
                float angle = Turn * i / Directions;
                _directionX[i] = MathF.Cos(angle);
                _directionZ[i] = MathF.Sin(angle);
            }
        }

        internal void Scan(TerrainHeightField field, Vector3 eye, Vector3 plane, float radius, bool outline)
        {
            float toPlaneX = plane.x - eye.x;
            float toPlaneZ = plane.z - eye.z;
            // A detached camera can see farther along a ray than the scan radius.
            // Round to blocks to keep small camera movements in the same allocation.
            float reach = Math.Min(TerrainGridGeometry.MaxRange + 1000f,
                radius + MathF.Sqrt(toPlaneX * toPlaneX + toPlaneZ * toPlaneZ));
            int required = (int)MathF.Ceiling(reach / StepMetres) + DownslopeSamples + 1;
            int stride = Math.Min(MaxSamples, (required + 31) / 32 * 32);
            if (_stride != stride)
            {
                _slopes = new float[Directions * stride];
                _stride = stride;
            }
            float circle = radius * radius - toPlaneX * toPlaneX - toPlaneZ * toPlaneZ;
            for (int i = 0; i < Directions; i++)
            {
                _hasRidge[i] = false;
                _lastSample[i] = 0;
                float along = toPlaneX * _directionX[i] + toPlaneZ * _directionZ[i];
                float intersection = along * along + circle;
                if (intersection <= 0f) continue;

                float halfChord = MathF.Sqrt(intersection);
                float near = Math.Max(0f, along - halfChord);
                float far = along + halfChord;
                if (far <= 0f) continue;

                int start = i * _stride;
                int count = Math.Min(_stride - 1, (int)MathF.Ceiling(far / StepMetres) + (outline ? DownslopeSamples : 0));
                _lastSample[i] = count;
                float horizon = float.NegativeInfinity;
                _slopes[start] = horizon;
                float dx = _directionX[i] * StepMetres;
                float dz = _directionZ[i] * StepMetres;
                float bestSlope = float.NegativeInfinity;
                for (int sample = 1; sample <= count; sample++)
                {
                    float ground = field.Sample(eye.x + dx * sample, eye.z + dz * sample);
                    horizon = Math.Max(horizon, (ground - eye.y) / (sample * StepMetres));
                    _slopes[start + sample] = horizon;
                    if (!outline) continue;

                    _heights[sample] = ground;
                    int crest = sample - DownslopeSamples;
                    float distance = crest * StepMetres;
                    if (crest <= 1 || distance <= near || distance >= far) continue;
                    float height = _heights[crest];
                    float before = _heights[crest - 1];
                    float after = _heights[crest + 1];
                    if (height < field.SeaLevel + 20f || height - ground < 12f ||
                        height < after || height < before) continue;

                    float slope = (height - eye.y) / distance;
                    if (slope <= bestSlope || (height - eye.y + MarginMetres) / distance < _slopes[start + crest - 1])
                        continue;
                    bestSlope = slope;
                    // A peak can fall between the sampled distances. Refine the position
                    // within this interval to reduce steps along otherwise smooth ridges.
                    float curvature = 2f * height - before - after;
                    float shift = curvature > 0.01f ? 0.5f * (after - before) / curvature : 0f;
                    float refined = Math.Clamp(crest + shift, near / StepMetres, far / StepMetres);
                    float refinedX = dx * refined;
                    float refinedZ = dz * refined;
                    _ridge[i] = new Vector3(refinedX, field.Sample(eye.x + refinedX, eye.z + refinedZ) - eye.y, refinedZ);
                    _hasRidge[i] = true;
                }
            }
        }

        internal bool TryRidge(int direction, out Vector3 offset)
        {
            offset = _ridge[direction];
            return _hasRidge[direction];
        }

        // Exclude the last terrain sample before the endpoint to avoid rejecting
        // a grid point for small differences between adjacent angular rays.
        internal float Coverage(float dx, float dy, float dz)
        {
            float distance = MathF.Sqrt(dx * dx + dz * dz);
            int sample = (int)((distance - StepMetres) / StepMetres);
            if (sample <= 0) return 1f;

            float direction = MathF.Atan2(dz, dx);
            if (direction < 0f) direction += Turn;
            float ray = direction * (Directions / Turn);
            int a = (int)ray;
            float t = ray - a;
            if (a == Directions) a = 0;
            int b = (a + 1) % Directions;
            if (_lastSample[a] == 0 && _lastSample[b] == 0) return 1f;
            float left = _slopes[a * _stride + Math.Min(sample, _lastSample[a])];
            float right = _slopes[b * _stride + Math.Min(sample, _lastSample[b])];
            if (_lastSample[a] == 0) left = right;
            if (_lastSample[b] == 0) right = left;
            float horizon = left + (right - left) * t;
            // Fade only at the occlusion boundary. Obvious back slopes are still
            // excluded, but a sample near the horizon no longer drops out abruptly.
            float clearance = dy - horizon * distance;
            float fadeBand = Math.Clamp(distance * 0.0025f, 6f, 22f);
            float weight = Math.Clamp((clearance + fadeBand) / (fadeBand + MarginMetres), 0f, 1f);
            return weight * weight * (3f - 2f * weight);
        }
    }
}

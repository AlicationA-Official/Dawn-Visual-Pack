using System;
using System.Diagnostics;
using BoscaliSummer.Features.Command.Domain;
using UnityEngine;

namespace DawnVisualPack
{
    // Unbaked maps use the same global X/Z convention as TerrainHeightField. Probe
    // static colliders between builds only. No physics calls on the mesh worker.
    internal sealed class LiveTerrainGrid
    {
        const int Step = TerrainGridGeometry.CellMetres;
        readonly int half, side;
        readonly float[] height;
        readonly bool[] land, known;
        readonly Vector2 extent;
        readonly Func<float, float, float> probe;
        int lastX, lastZ, lastRadius = -1, cursor;
        bool complete;
        internal readonly TerrainHeightField Field;
        internal int Samples, DrySamples;

        internal LiveTerrainGrid(Vector2 size, Func<float, float, float> sampler)
        {
            if (!(size.x > 0 && size.y > 0 && size.x <= 480000 && size.y <= 480000))
                throw new ArgumentException("地图尺寸无效。");
            extent = size * 0.5f;
            half = (int)MathF.Ceiling(Math.Max(extent.x, extent.y) / Step);
            side = half * 2 + 1;
            height = new float[side * side];
            land = new bool[height.Length];
            known = new bool[height.Length];
            Field = new TerrainHeightField(height, land, side, Step, 0f, Step);
            probe = sampler ?? Ground;
        }

        static float Ground(float x, float z)
        {
            const float top = 12000f;
            Vector3 origin = new GlobalPosition(x, top, z).ToLocalPosition();
            return Physics.Raycast(origin, Vector3.down, out RaycastHit hit, top + 100f,
                PhysicsLayers.StaticsMask, QueryTriggerInteraction.Ignore) ? top - hit.distance : 0f;
        }

        // Complete a padded square before exposing it. This includes the five
        // extra samples beyond the cylinder used to confirm a downslope.
        internal bool Fill(float x, float z, float range, int budget, long ticks)
        {
            int cx = (int)MathF.Round(x / Step), cz = (int)MathF.Round(z / Step);
            int radius = TerrainGridGeometry.HalfCells(range) + 3;
            if (lastX != cx || lastZ != cz || lastRadius != radius)
            {
                lastX = cx; lastZ = cz; lastRadius = radius;
                complete = false;
                cursor = 0;
            }
            if (complete) return true;
            int width = 2 * radius + 1;
            long start = Stopwatch.GetTimestamp();
            while (cursor < width * width)
            {
                int gx = cx + cursor % width - radius, gz = cz + cursor / width - radius;
                cursor++;
                if (gx < -half || gx > half || gz < -half || gz > half) continue;
                int index = (gz + half) * side + gx + half;
                if (known[index]) continue;
                float wx = gx * Step, wz = gz * Step;
                if (Math.Abs(wx) > extent.x || Math.Abs(wz) > extent.y) continue;
                float y = probe(wx, wz);
                if (y > 0 && y < 12000f)
                {
                    height[index] = y;
                    land[index] = true;
                    DrySamples++;
                }
                known[index] = true;
                Samples++;
                if (--budget <= 0 || ((Samples & 15) == 0 && Stopwatch.GetTimestamp() - start >= ticks))
                    return false;
            }
            return complete = true;
        }
    }
}

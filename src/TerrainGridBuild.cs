using System;
using BoscaliSummer.Features.Command.Domain;
using UnityEngine;

namespace DawnVisualPack
{
    // One cache per map. Stable world-grid heights are sampled only on first use.
    internal sealed class TerrainGridSamples
    {
        readonly TerrainHeightField _field;
        readonly int _halfX, _halfZ, _columns;
        readonly float[] _height;

        internal int SampledCount { get; private set; }
        internal float SeaLevel => _field.SeaLevel;

        internal TerrainGridSamples(TerrainHeightField field)
        {
            _field = field;
            int intervals = field.Side - 1;
            _halfX = (int)MathF.Ceiling(0.5f * intervals * field.MetresPerSample / TerrainGridGeometry.CellMetres);
            _halfZ = (int)MathF.Ceiling(0.5f * intervals * field.MetresPerSampleZ / TerrainGridGeometry.CellMetres);
            _columns = 2 * _halfX + 1;
            _height = new float[_columns * (2 * _halfZ + 1)];
            Array.Fill(_height, float.NaN);
        }

        internal float At(int x, int z)
        {
            if (x < -_halfX || x > _halfX || z < -_halfZ || z > _halfZ) return _field.SeaLevel;
            int index = (z + _halfZ) * _columns + x + _halfX;
            float height = _height[index];
            if (!float.IsNaN(height)) return height;

            float worldX = x * TerrainGridGeometry.CellMetres;
            float worldZ = z * TerrainGridGeometry.CellMetres;
            height = _field.IsLand(worldX, worldZ) ? _field.Sample(worldX, worldZ) : _field.SeaLevel;
            _height[index] = height;
            SampledCount++;
            return height;
        }
    }

    internal struct TerrainGridView
    {
        internal Vector3 Aircraft, Eye;
        internal Color32 Colour;
        internal float Strength, PixelScale, Radius, Glow;
        internal bool Outline;

        internal bool ShouldRefresh(TerrainGridView previous, float seconds)
        {
            if (Radius != previous.Radius || Strength != previous.Strength || Glow != previous.Glow ||
                Outline != previous.Outline || !Colour.Equals(previous.Colour) ||
                Math.Abs(PixelScale - previous.PixelScale) > previous.PixelScale * 0.07f)
                return seconds >= 0.18f;

            if (seconds < (Radius < 2500f ? 0.35f : 0.70f)) return false;
            return Moved(Aircraft, previous.Aircraft) || Moved(Eye, previous.Eye);

            static bool Moved(Vector3 now, Vector3 then)
            {
                Vector3 shift = now - then;
                return Math.Abs(shift.y) >= 35f || shift.x * shift.x + shift.z * shift.z >= 140f * 140f;
            }
        }
    }

    internal sealed class TerrainGridBuild
    {
        readonly TerrainHeightField _field;
        readonly TerrainGridSamples _samples;
        TerrainGridGeometry _geometry;
        readonly TerrainGridSight _sight = new TerrainGridSight();
        int[] _packedIndex;
        internal GhostVertex[] Vertices;
        internal uint[] Indices;
        internal int VertexCount { get; private set; }
        internal int IndexCount { get; private set; }
        internal Vector3 Anchor { get; private set; }

        internal TerrainGridBuild(TerrainHeightField field)
        {
            _field = field;
            _samples = new TerrainGridSamples(field);
        }

        // Only the worker modifies these arrays. Unity copies the completed data on the main
        // thread before it starts the next job, keeping the displayed mesh intact during builds.
        internal Exception Build(TerrainGridView view)
        {
            try
            {
                int cellX = (int)MathF.Round(view.Aircraft.x / TerrainGridGeometry.CellMetres);
                int cellZ = (int)MathF.Round(view.Aircraft.z / TerrainGridGeometry.CellMetres);
                Anchor = new Vector3(cellX * TerrainGridGeometry.CellMetres, 0f, cellZ * TerrainGridGeometry.CellMetres);
                int halfCells = TerrainGridGeometry.HalfCells(view.Radius);
                if (_geometry == null || _geometry.CapacityHalfCells != halfCells)
                {
                    _geometry = new TerrainGridGeometry(halfCells);
                    _packedIndex = new int[_geometry.Vertices.Length];
                    Vertices = new GhostVertex[_geometry.Vertices.Length];
                    Indices = new uint[_geometry.Indices.Length];
                }
                _geometry.Sample(_samples, cellX, cellZ, halfCells);
                _sight.Scan(_field, view.Eye, view.Aircraft, view.Radius, view.Outline);
                IndexCount = _geometry.Paint(cellX, cellZ, view.Aircraft - Anchor, view.Eye - Anchor,
                    view.Colour, view.Strength, _samples.SeaLevel, view.PixelScale, view.Radius, view.Glow, _sight);

                Array.Fill(_packedIndex, -1, 0, _geometry.VertexCount);
                VertexCount = 0;
                for (int i = 0; i < IndexCount; i++)
                {
                    int vertex = (int)_geometry.Indices[i];
                    int packed = _packedIndex[vertex];
                    if (packed < 0)
                    {
                        packed = VertexCount++;
                        _packedIndex[vertex] = packed;
                        Vertices[packed] = _geometry.Vertices[vertex];
                    }
                    Indices[i] = (uint)packed;
                }
                return null;
            }
            catch (Exception error)
            {
                return error;
            }
        }
    }
}

using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using BoscaliSummer.Features.Command.Domain;
using UnityEngine;

namespace DawnVisualPack
{
    // Retain the original terrain sampler, minimum clearance, and distant line thinning.
    // Both sets of ribbons share a single mesh and index buffer.
    internal sealed class TerrainGridGeometry
    {
        internal const string DefaultColour = "#26B5ED";
        internal const int MaxRange = 20_000;
        internal const int CellMetres = 240;
        readonly Vector3[] _centres;
        readonly bool[] _visible;
        readonly bool[] _ridge = new bool[TerrainGridSight.Directions];
        readonly bool[] _ridgeLinks = new bool[TerrainGridSight.Directions];
        readonly Vector3[] _ridgePoints = new Vector3[TerrainGridSight.Directions];
        internal readonly GhostVertex[] Vertices;
        internal readonly uint[] Indices;
        internal readonly int CapacityHalfCells;

        internal TerrainGridGeometry(int halfCells)
        {
            CapacityHalfCells = halfCells;
            int side = 2 * halfCells + 1;
            int nodes = side * side;
            _centres = new Vector3[nodes];
            _visible = new bool[nodes];
            Vertices = new GhostVertex[nodes * 8 + TerrainGridSight.Directions * 4];
            Indices = new uint[18 * (2 * side * (side - 1) + TerrainGridSight.Directions)];
        }
        TerrainGridSamples _lastSamples;
        int _lastX, _lastZ;
        int _side, _nodes, _halfCells;
        internal int VertexCount => _nodes * 8 + TerrainGridSight.Directions * 4;

        internal static int HalfCells(float radius) => (int)MathF.Ceiling(radius / CellMetres + 0.5f);

        internal static bool TryColour(string value, out Color32 colour)
        {
            var text = (value ?? "").Trim();
            if (text.StartsWith("#", StringComparison.Ordinal)) text = text.Substring(1);
            if (text.Length == 6 &&
                uint.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint rgb))
            {
                colour = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
                return true;
            }
            colour = default;
            return false;
        }

        internal static TerrainHeightField ReadHeightField(Stream stream, Vector2 mapSize)
        {
            const int samples = 513;
            using (var buffered = new BufferedStream(new DeflateStream(stream, CompressionMode.Decompress), 16384))
            using (var reader = new BinaryReader(buffered))
            {
                uint magic = reader.ReadUInt32();
                int version = reader.ReadUInt16();
                int side = reader.ReadUInt16();
                float width = reader.ReadSingle();
                float length = reader.ReadSingle();
                if (magic != 0x50414D42 || (version != 1 && version != 2) || side != samples ||
                    !(width > 0f) || !(length > 0f) ||
                    !(Math.Abs(width - mapSize.x) <= 1f) || !(Math.Abs(length - mapSize.y) <= 1f))
                    throw new InvalidDataException("地形高度数据与当前地图不匹配。");

                float encodedSea = version == 2 ? reader.ReadSingle() : -200f;
                if (float.IsInfinity(encodedSea) || float.IsNaN(encodedSea))
                    throw new InvalidDataException("地形高度数据的海平面无效。");

                var heights = new float[side * side];
                var land = new bool[heights.Length];
                for (int i = 0; i < heights.Length; i++)
                {
                    int value = reader.ReadUInt16();
                    land[i] = value != 0;
                    heights[i] = land[i] ? encodedSea + (value - 1) * 0.25f : encodedSea;
                }
                if (buffered.ReadByte() != -1) throw new InvalidDataException("地形高度数据长度不正确。");
                ReliefHoles.FillRaised(heights, land, side, encodedSea, 5f);
                for (int i = 0; i < heights.Length; i++) land[i] &= heights[i] > 0f;
                return new TerrainHeightField(heights, land, side, width / (side - 1), 0f, length / (side - 1));
            }
        }

        int BuildIndices(bool glow, Vector3 eye, TerrainGridSight sight)
        {
            int next = 0;
            for (int z = 0; z < _side; z++)
                for (int x = 0; x < _side; x++)
                {
                    int node = z * _side + x;
                    if (!_visible[node]) continue;
                    if (x + 1 < _side) GridSegment(node, node + 1, 0);
                    if (z + 1 < _side) GridSegment(node, node + _side, _nodes);
                }
            for (int ray = 0; ray < _ridge.Length; ray++)
            {
                int following = (ray + 1) % _ridge.Length;
                if (_ridgeLinks[ray])
                    Segment((_nodes * 2 + ray) * 4, (_nodes * 2 + following) * 4);
            }
            return next;

            void GridSegment(int a, int b, int offset)
            {
                if (!_visible[b]) return;
                int first = (offset + a) * 4;
                int second = (offset + b) * 4;
                if (Vertices[first + 1].A == 0 && Vertices[second + 1].A == 0) return;
                var midpoint = (_centres[a] + _centres[b]) * 0.5f - eye;
                float coverage = sight.Coverage(midpoint.x, midpoint.y, midpoint.z);
                if (coverage < 1f)
                {
                    FadeRibbon(first, coverage);
                    FadeRibbon(second, coverage);
                }
                if (coverage > 0f) Segment(first, second);
            }

            void FadeRibbon(int first, float coverage)
            {
                Vertices[first + 1].A = (byte)(Vertices[first + 1].A * coverage + 0.5f);
                Vertices[first + 2].A = (byte)(Vertices[first + 2].A * coverage + 0.5f);
            }

            void Segment(int a, int b)
            {
                if (Vertices[a + 1].A == 0 && Vertices[b + 1].A == 0) return;
                Strip(a + 1, b + 1);
                if (glow)
                {
                    Strip(a, b);
                    Strip(a + 2, b + 2);
                }
            }

            void Strip(int a, int b)
            {
                Indices[next++] = (uint)a;
                Indices[next++] = (uint)b;
                Indices[next++] = (uint)(a + 1);
                Indices[next++] = (uint)(a + 1);
                Indices[next++] = (uint)b;
                Indices[next++] = (uint)(b + 1);
            }
        }

        internal void Sample(TerrainGridSamples samples, int cellX, int cellZ, int halfCells)
        {
            if (_nodes != 0 && _lastSamples == samples && _lastX == cellX && _lastZ == cellZ && _halfCells == halfCells)
                return;
            _lastSamples = samples;
            _lastX = cellX;
            _lastZ = cellZ;
            _halfCells = halfCells;
            _side = _halfCells * 2 + 1;
            _nodes = _side * _side;
            for (int z = 0; z < _side; z++)
                for (int x = 0; x < _side; x++)
                {
                    float localX = (x - _halfCells) * CellMetres;
                    float localZ = (z - _halfCells) * CellMetres;
                    float height = samples.At(cellX + x - _halfCells, cellZ + z - _halfCells);
                    _centres[z * _side + x] = new Vector3(localX, height, localZ);
                }
        }

        internal int Paint(int cellX, int cellZ, Vector3 plane, Vector3 eye, Color32 colour,
            float strength, float seaLevel, float halfPixelsToWorld, float range, float glow, TerrainGridSight sight)
        {
            if (strength <= 0f) return 0;
            float limit = range * range;
            float wing = 1f + 2.8f * glow;
            for (int z = 0; z < _side; z++)
            {
                int rowOffset = z * _side;
                int previousRow = Math.Max(0, z - 1) * _side;
                int nextRow = Math.Min(_side - 1, z + 1) * _side;
                for (int x = 0; x < _side; x++)
                {
                    int i = rowOffset + x;
                    Vector3 point = _centres[i];
                    float dx = point.x - plane.x;
                    float dy = point.y - plane.y;
                    float dz = point.z - plane.z;
                    float horizontal2 = dx * dx + dz * dz;
                    float ex = eye.x - point.x;
                    float ey = eye.y - point.y;
                    float ez = eye.z - point.z;
                    float coverage = horizontal2 < limit ? sight.Coverage(-ex, -ey, -ez) : 0f;
                    _visible[i] = coverage > 0f;
                    if (!_visible[i]) continue;

                    float metres = MathF.Sqrt(horizontal2);
                    float caution = Smooth((dy + 185f) / 70f);
                    bool sea = point.y <= seaLevel + 0.01f;
                    float fade = RangeFade(metres, range) * Smooth(MathF.Sqrt(horizontal2 + dy * dy) / 300f);
                    float alpha = 0.16f * strength * fade * coverage;
                    float horizon = TerrainGhostGrid.HorizonFactor(-dy, metres);
                    alpha *= horizon + (2f - horizon) * caution;
                    int rowNumber = cellZ + z - _halfCells;
                    int colNumber = cellX + x - _halfCells;
                    float rowAlpha = alpha * LineShare(rowNumber, metres, sea, caution);
                    float colAlpha = alpha * LineShare(colNumber, metres, sea, caution);
                    float halfWidth = Math.Min(60f, Math.Max(0.02f,
                        MathF.Sqrt(ex * ex + ey * ey + ez * ez) * halfPixelsToWorld));

                    int left = Math.Max(0, x - 1);
                    int right = Math.Min(_side - 1, x + 1);
                    float runX = (right - left) * CellMetres;
                    float riseX = _centres[rowOffset + right].y - _centres[rowOffset + left].y;
                    SetRibbon(i * 4, point, riseX * ez, -runX * ez, runX * ey - riseX * ex, halfWidth, wing, colour, rowAlpha);

                    float runZ = (nextRow - previousRow) / _side * CellMetres;
                    float riseZ = _centres[nextRow + x].y - _centres[previousRow + x].y;
                    SetRibbon((_nodes + i) * 4, point, riseZ * ez - runZ * ey, runZ * ex, -riseZ * ex,
                        halfWidth, wing, colour, colAlpha);
                }
            }
            PaintRidges(sight, plane, eye, colour, strength, halfPixelsToWorld, range, wing);
            return BuildIndices(glow > 0f, eye, sight);
        }

        void PaintRidges(TerrainGridSight sight, Vector3 plane, Vector3 eye, Color32 colour,
            float strength, float pixelScale, float range, float wing)
        {
            for (int i = 0; i < _ridge.Length; i++)
            {
                _ridge[i] = sight.TryRidge(i, out var offset);
                _ridgePoints[i] = eye + offset;
            }
            for (int i = 0; i < _ridge.Length; i++)
            {
                int next = Wrap(i + 1);
                var jump = _ridgePoints[next] - _ridgePoints[i];
                _ridgeLinks[i] = _ridge[i] && _ridge[next] && Math.Abs(jump.y) <= 75f && jump.sqrMagnitude <= 280f * 280f;
            }
            for (int i = 0; i < _ridge.Length; i++)
            {
                int vertex = (_nodes * 2 + i) * 4;
                // Clear alpha for vertices that no longer belong to a longer ridge run.
                Vertices[vertex + 1].A = 0;
                if (!_ridge[i]) continue;

                int before = 0, after = 0;
                while (before < 6 && _ridgeLinks[Wrap(i - before - 1)]) before++;
                while (after < 6 && _ridgeLinks[Wrap(i + after)]) after++;
                if (before + after < 6) continue;

                Vector3 point = _ridgePoints[i];
                float feather = Math.Min(1f, Math.Min(before, after) / 3f);
                if (before > 0 && after > 0)
                {
                    // Smooth height only: keep the outline on its own side of
                    // the ridge and inside the sampled horizontal range.
                    float mean = (_ridgePoints[Wrap(i - 1)].y + _ridgePoints[Wrap(i + 1)].y) * 0.5f;
                    point.y += Math.Clamp((mean - point.y) * 0.55f, -8f, 8f);
                }
                float dx = point.x - plane.x;
                float dz = point.z - plane.z;
                float fade = RangeFade(MathF.Sqrt(dx * dx + dz * dz), range);

                // An azimuthal contour runs across the view ray. Project the
                // vertical direction perpendicular to that ray for its ribbon.
                Vector3 offset = point - eye;
                float horizontal2 = offset.x * offset.x + offset.z * offset.z;
                float width = Math.Min(60f, Math.Max(0.02f, offset.magnitude * pixelScale * 1.1f));
                SetRibbon(vertex, point, -offset.x * offset.y, horizontal2, -offset.z * offset.y,
                    width, 1f + (wing - 1f) * 0.45f, colour, 0.42f * strength * fade * feather);
            }

            int Wrap(int direction) => (direction + _ridge.Length) % _ridge.Length;
        }

        void SetRibbon(int index, Vector3 position, float x, float y, float z, float halfWidth, float wing, Color32 colour, float alpha)
        {
            float length2 = x * x + y * y + z * z;
            float scale = alpha > 0f && length2 > 0.000001f ? halfWidth / MathF.Sqrt(length2) : 0f;
            x *= scale;
            y *= scale;
            z *= scale;
            colour.a = (byte)(Math.Min(1f, alpha) * 255f + 0.5f);
            Vertices[index + 1] = Vertex(position.x - x, position.y - y, position.z - z, colour);
            Vertices[index + 2] = Vertex(position.x + x, position.y + y, position.z + z, colour);
            if (wing > 1f)
            {
                colour.a = 0;
                Vertices[index] = Vertex(position.x - x * wing, position.y - y * wing, position.z - z * wing, colour);
                Vertices[index + 3] = Vertex(position.x + x * wing, position.y + y * wing, position.z + z * wing, colour);
            }
        }

        static GhostVertex Vertex(float x, float y, float z, Color32 colour) => new GhostVertex
        {
            X = x, Y = y, Z = z,
            R = colour.r, G = colour.g, B = colour.b, A = colour.a
        };

        static float LineShare(int line, float distance, bool sea, float caution)
        {
            if (sea) return line % 4 == 0 ? 0.3f : 0f;
            float share = TerrainGhostGrid.LineThinning(line, distance);
            return share + (1f - share) * caution;
        }

        static float RangeFade(float distance, float range) => 1f - Smooth((distance / range - 0.75f) / 0.25f);

        static float Smooth(float t)
        {
            t = Math.Clamp(t, 0f, 1f);
            return t * t * (3f - 2f * t);
        }
    }
}

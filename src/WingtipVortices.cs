using System;
using System.Collections.Generic;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace DawnVisualPack
{
    // Sample only the two verified game emitters. Their native simulation continues so
    // disabling the replacement can immediately hand the trails back to the game.
    internal sealed class WingtipVortices
    {
        const int MaxAircraft = 6, Capacity = 200, Sides = 10, Layers = 3;
        const float Reach = 2000f;
        readonly PluginConfig _config;
        readonly ManualLogSource _log;
        AccessTools.FieldRef<VaporEffect, VaporEmitter[]> _emitters;
        AccessTools.FieldRef<VaporEmitter, float> _opacity;
        readonly List<Pair> _pairs = new List<Pair>(MaxAircraft);
        readonly List<VaporEffect> _effects = new List<VaporEffect>();
        readonly Aircraft[] _near = new Aircraft[MaxAircraft];
        readonly float[] _dist = new float[MaxAircraft];
        readonly List<Vector3> _verts = new List<Vector3>();
        readonly List<Color32> _colors = new List<Color32>();
        readonly List<int> _indices = new List<int>();
        readonly Plane[] _planes = new Plane[6];
        readonly Vector3[] _normals = new Vector3[Sides];
        readonly float[] _edges = new float[Sides];
        readonly Dictionary<Aircraft,float> _retry = new();
        readonly Vector2[] _circle = new Vector2[Sides];
        Material _material;
        Mesh _mesh;
        float _nextScan;
        bool _failed;

        internal WingtipVortices(PluginConfig config, ManualLogSource log)
        {
            _config = config;
            _log = log;
        }

        struct Sample
        {
            public Vector3 L, R;
            public float Time, Left, Right;
            public Vector3 Point(bool left) => left ? L : R;
        }

        sealed class Pair
        {
            public Aircraft Plane;
            public VaporEffect Effect;
            public VaporEmitter L, R;
            public Transform LT, RT;
            public ParticleSystemRenderer LR, RR;
            public bool Hidden, Replace;
            public readonly Sample[] History = new Sample[Capacity];
            public int Start, Count;
            public float LastLive;
            public Sample At(int i) => History[(Start + i) % Capacity];

            public void ShowNative(bool show)
            {
                if (Hidden != show) return;
                Hidden = !show;
                NativePerformance.Own(L?.particles, LR, Hidden);
                NativePerformance.Own(R?.particles, RR, Hidden);
                if (LR != null) LR.forceRenderingOff = Hidden;
                if (RR != null) RR.forceRenderingOff = Hidden;
            }

            public bool Valid()
            {
                return Plane != null && !Plane.disabled && Effect != null && Effect.isActiveAndEnabled &&
                    LR != null && RR != null && LR.enabled && RR.enabled &&
                    (Hidden || (!LR.forceRenderingOff && !RR.forceRenderingOff)) &&
                    LT != null && RT != null && LT.gameObject.activeInHierarchy && RT.gameObject.activeInHierarchy &&
                    LT.IsChildOf(Plane.transform) && RT.IsChildOf(Plane.transform);
            }

            // One moving head between fixed samples keeps the water attached at high FPS.
            public void Record(Sample s, float life, float speed)
            {
                if (Count > 0 && Broken(At(Count - 1), s, speed)) Count = 0;
                if (s.Left > 0 || s.Right > 0) LastLive = s.Time;
                else if (Count == 0 || s.Time - LastLive > life) { Count = 0; return; }
                while (Count > 1 && s.Time - At(1).Time >= life)
                {
                    Start = (Start + 1) % Capacity;
                    Count--;
                }
                if (Count > 0 && s.Time == At(Count - 1).Time) return;
                if (Count > 1 && At(Count - 1).Time - At(Count - 2).Time < 1f / 60f)
                    Count--;
                if (Count == Capacity) { Start = (Start + 1) % Capacity; Count--; }
                History[(Start + Count++) % Capacity] = s;
            }

            static bool Broken(Sample a, Sample b, float speed)
            {
                float dt = b.Time - a.Time;
                float limit = 5f + (speed * 1.8f + 40f) * dt;
                return dt < 0 || dt > 0.2f || (b.L - a.L).sqrMagnitude > limit * limit ||
                    (b.R - a.R).sqrMagnitude > limit * limit;
            }
        }

        public void Reset()
        {
            foreach (var pair in _pairs) pair.ShowNative(true);
            _pairs.Clear();
            _retry.Clear();
            _effects.Clear();
            Array.Clear(_near, 0, MaxAircraft);
            _nextScan = 0;
            if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
            if (_material != null) UnityEngine.Object.Destroy(_material);
            _mesh = null;
            _material = null;
        }

        void Initialize()
        {
            _emitters = AccessTools.FieldRefAccess<VaporEffect, VaporEmitter[]>("emitters");
            _opacity = AccessTools.FieldRefAccess<VaporEmitter, float>("currentOpacity");
            var shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null || !shader.isSupported) throw new InvalidOperationException("缺少可用的顶点颜色着色器");
            _material = new Material(shader) { name = "Dawn Wingtip Mist", hideFlags = HideFlags.HideAndDontSave, renderQueue = 3100 };
            _material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            _material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            _material.SetInt("_Cull", (int)CullMode.Off);
            _material.SetInt("_ZWrite", 0);
            _material.SetInt("_ZTest", (int)CompareFunction.LessEqual);
            _mesh = new Mesh { name = "Dawn Wingtip Vortices", hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            PrepareCircle();
        }

        void PrepareCircle()
        {
            for (int i = 0; i < Sides; i++)
            {
                float a = 2f * Mathf.PI * i / Sides;
                _circle[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            }
        }

        Pair FindPair(Aircraft plane)
        {
            plane.GetComponentsInChildren<VaporEffect>(true, _effects);
            foreach (var effect in _effects)
            {
                if (effect == null || !effect.isActiveAndEnabled) continue;
                var emitters = _emitters(effect);
                if (emitters == null) continue;
                VaporEmitter l = null, r = null;
                foreach (var e in emitters)
                {
                    if (e == null || e.particles == null || e.emitTransforms == null ||
                        e.emitTransforms.Length != 1 || e.emitTransforms[0] == null) continue;
                    string name = e.particles.name;
                    if (name == "wingtipvortex_L") l = e;
                    if (name == "wingtipvortex_R") r = e;
                }
                if (l == null || r == null || l.emitTransforms[0] == r.emitTransforms[0]) continue;
                var pair = new Pair {
                    Plane = plane, Effect = effect, L = l, R = r,
                    LT = l.emitTransforms[0], RT = r.emitTransforms[0],
                    LR = l.particles.GetComponent<ParticleSystemRenderer>(),
                    RR = r.particles.GetComponent<ParticleSystemRenderer>()
                };
                if (pair.Valid()) return pair;
            }
            return null;
        }

        void Scan(Vector3 eye)
        {
            Array.Clear(_near, 0, MaxAircraft);
            foreach (var plane in Unity6.VisualWork.Nearby(UnitRegistry.allAircraft, eye))
            {
                if (plane == null || plane.disabled || !plane.gameObject.activeInHierarchy) continue;
                float d = (plane.transform.position - eye).sqrMagnitude;
                if (d > Reach * Reach) continue;
                int i = MaxAircraft - 1;
                if (_near[i] != null && _dist[i] <= d) continue;
                while (i > 0 && (_near[i - 1] == null || _dist[i - 1] > d))
                {
                    _near[i] = _near[i - 1];
                    _dist[i] = _dist[i - 1];
                    i--;
                }
                _near[i] = plane;
                _dist[i] = d;
            }
            for (int i = _pairs.Count - 1; i >= 0; i--)
            {
                var p = _pairs[i];
                if (p.Valid() && Array.IndexOf(_near, p.Plane) >= 0) continue;
                p.ShowNative(true);
                _pairs.RemoveAt(i);
            }
            foreach (var plane in _near)
            {
                if (plane == null) break;
                bool tracked = false;
                foreach (var p in _pairs) if (p.Plane == plane) { tracked = true; break; }
                if (tracked || (_retry.TryGetValue(plane, out float until) && Time.unscaledTime < until)) continue;
                var pair = FindPair(plane);
                if (pair != null) { _pairs.Add(pair); _retry.Remove(plane); }
                else
                {
                    if (_retry.Count >= 32) _retry.Clear();
                    _retry[plane] = Time.unscaledTime + 1.5f;
                }
            }
            _effects.Clear();
        }

        internal void Tick(Camera camera, float daylight, float humidity)
        {
            if (_failed) return;
            try
            {
                if (!_config.WingtipEnabled.Value || camera == null || !camera.isActiveAndEnabled ||
                    Datum.origin == null || UnitRegistry.allAircraft == null)
                {
                    if (_mesh != null || _pairs.Count != 0) Reset();
                    return;
                }
                if (_mesh == null) Initialize();
                float now = Time.time;
                var eye = camera.transform.position;
                if (Time.unscaledTime >= _nextScan)
                {
                    Scan(eye);
                    _nextScan = Time.unscaledTime + 0.35f;
                }

                _verts.Clear();
                _colors.Clear();
                _indices.Clear();
                float life = _config.WingtipLife.Value;
                float density = _config.WingtipDensity.Value * Mathf.Lerp(0.87f, 1.16f, humidity);
                float width = _config.WingtipWidth.Value;
                var origin = Datum.originPosition;
                var tint = Color.Lerp(new Color(0.17f, 0.21f, 0.27f), new Color(0.96f, 0.98f, 1f),
                    Mathf.InverseLerp(0.25f, 1f, daylight));
                int layer = -1;
                bool havePlanes = false;
                foreach (var pair in _pairs)
                {
                    pair.Replace = false;
                    if (!pair.Valid()) { pair.Count = 0; continue; }
                    int nativeLayer = pair.LR.gameObject.layer;
                    if ((camera.cullingMask & (1 << nativeLayer)) == 0) { pair.Count = 0; continue; }
                    // Once handed over, keep the old particles hidden through their
                    // entire lifetime, including gaps between two short turns.
                    pair.Replace = pair.Hidden;
                    float gain = 1f;
                    var pilots = pair.Plane.pilots;
                    if (_config.WingtipHighG.Value && pilots != null && pilots.Length > 0 && pilots[0] != null)
                        gain += 0.45f * Mathf.InverseLerp(3f, 8f, Mathf.Abs(pilots[0].gForce + pair.Plane.transform.up.y));
                    // Store positions relative to the game's floating origin across map rebases.
                    pair.Record(new Sample {
                        Time = now, L = pair.LT.position - origin, R = pair.RT.position - origin,
                        Left = Mathf.Clamp01(_opacity(pair.L)) * gain, Right = Mathf.Clamp01(_opacity(pair.R)) * gain
                    }, life, pair.Plane.speed);
                    if (pair.Count < 2) continue;
                    // Keep recording even behind the camera. A turn can bring the tail
                    // back before the aircraft itself becomes visible.
                    if (!camera.stereoEnabled)
                    {
                        if (!havePlanes) { GeometryUtility.CalculateFrustumPlanes(camera,_planes); havePlanes = true; }
                        var bounds = new Bounds(pair.At(0).L + origin, Vector3.zero);
                        for (int j = 0; j < pair.Count; j++)
                        {
                            var point = pair.At(j);
                            bounds.Encapsulate(point.L + origin);
                            bounds.Encapsulate(point.R + origin);
                        }
                        bounds.Expand(2f * (4f * width + .28f * life * life + 2f));
                        if (!GeometryUtility.TestPlanesAABB(_planes, bounds)) continue;
                    }
                    int before = _indices.Count;
                    Build(pair, true, now, eye - origin, width, life, density, tint);
                    Build(pair, false, now, eye - origin, width, life, density, tint);
                    if (_indices.Count > before) { pair.Replace = true; layer = nativeLayer; }
                }
                if (_indices.Count != 0)
                {
                    _mesh.Clear(false);
                    _mesh.SetVertices(_verts);
                    _mesh.SetColors(_colors);
                    _mesh.SetTriangles(_indices, 0);
                    Graphics.DrawMesh(_mesh, Matrix4x4.Translate(eye), _material, layer, camera, 0,
                        null, ShadowCastingMode.Off, false, null, LightProbeUsage.Off);
                }
                foreach (var pair in _pairs) pair.ShowNative(!pair.Replace);
            }
            catch (Exception ex)
            {
                _failed = true;
                Reset();
                _log?.LogWarning("翼尖涡流美化已回退到游戏原版。" + ex);
            }
        }

        // Three nested round shells with continuously attenuated silhouettes. Only the
        // drifting outer mist rotates around the dense, anchored filament.
        void Build(Pair pair, bool left, float now, Vector3 eye, float width, float life, float density, Color tint)
        {
            int previous = -1;
            float previousAlpha = 0;
            for (int i = 0; i < pair.Count; i++)
            {
                var s = pair.At(i);
                if ((left ? s.Left : s.Right) <= 0 &&
                    (i == 0 || (left ? pair.At(i-1).Left : pair.At(i-1).Right) <= 0) &&
                    (i+1 == pair.Count || (left ? pair.At(i+1).Left : pair.At(i+1).Right) <= 0))
                {
                    previous = -1;
                    continue;
                }
                float age = now - s.Time;
                float t = Mathf.Clamp01(age / life);
                Vector3 center = s.Point(left) - eye;
                Vector3 tangent = (pair.At(Math.Min(i + 1, pair.Count - 1)).Point(left) -
                                   pair.At(Math.Max(0, i - 1)).Point(left)).normalized;
                Vector3 up = Vector3.Cross(tangent, s.R - s.L).normalized;
                if (up.sqrMagnitude < 0.5f) { previous = -1; continue; }
                Vector3 side = Vector3.Cross(up, tangent);
                Vector3 view = center.normalized;
                float facing = Vector3.Dot(tangent, view);
                float sideFactor = 1f / Mathf.Max(0.025f, 1f - facing * facing);
                float fade = 1f - t * t * (3f - 2f * t);
                float alpha = (left ? s.Left : s.Right) * density * fade * (1f - 0.42f * facing * facing);
                float phase = (s.Time % 64f) * (2f * Mathf.PI * 3f) + age * 5f;
                float swirl = Mathf.Sin(phase);
                float radius = width * (0.115f + 0.31f * t + 0.26f * t * t) * (1f + 0.09f * t * swirl);
                Vector3 drift = (side * ((left ? -1f : 1f) * Mathf.Cos(phase)) + up * swirl) * (radius * t);
                center.y -= age * age * 0.28f;
                for (int n = 0; n < Sides; n++)
                {
                    _normals[n] = side * _circle[n].x + up * _circle[n].y;
                    _edges[n] = Mathf.Abs(Vector3.Dot(_normals[n],view));
                }
                int first = _verts.Count;
                for (int k = 0; k < Layers; k++)
                {
                    float r = radius * (k == 0 ? 0.42f : k == 1 ? 0.95f : 1.75f);
                    float opacity = alpha * (k == 0 ? 0.32f : k == 1 ? 0.155f : 0.063f);
                    Vector3 axis = center + drift * (k == 0 ? 0.12f : k == 1 ? 0.4f : 0.75f);
                    for (int n = 0; n < Sides; n++)
                    {
                        Vector3 normal = _normals[n];
                        _verts.Add(axis + normal * r);
                        float edge = _edges[n];
                        tint.a = Mathf.Clamp01(opacity * edge * edge * sideFactor);
                        _colors.Add(tint);
                        if (previous < 0 || (alpha <= 0 && previousAlpha <= 0)) continue;
                        int a = previous + k * Sides + n, b = first + k * Sides + n;
                        int step = n == Sides - 1 ? 1 - Sides : 1;
                        _indices.Add(a); _indices.Add(b); _indices.Add(b + step);
                        _indices.Add(a); _indices.Add(b + step); _indices.Add(a + step);
                    }
                }
                previous = first;
                previousAlpha = alpha;
            }
        }
    }
}

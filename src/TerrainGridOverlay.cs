using System;
using System.Threading.Tasks;
using BepInEx.Logging;
using BoscaliSummer.Core.Game;
using BoscaliSummer.Core.Lifecycle;
using BoscaliSummer.Features.Command.Domain;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace DawnVisualPack
{
    internal sealed class TerrainGridOverlay : MonoBehaviour, ISceneService
    {
        PluginConfig _config;
        ManualLogSource _log;
        MapSettings _map;
        TerrainHeightField _field;
        LiveTerrainGrid _live;
        bool _loggedMesh;
        TerrainGridBuild _builder, _building;
        Task<Exception> _pending;
        Mesh _mesh;
        Material _material;
        Bounds _bounds;
        bool _unsupportedMap;
        bool _shaderMissing;
        bool _requested;
        int _indexCount;
        float _nextLoad, _lastBuild;
        TerrainGridView _requestedView, _displayedView;
        Vector3 _displayedAnchor;
        Color32 _colour = new Color32(0x26, 0xB5, 0xED, 0xFF);
        string _lastColourText;

        internal void Configure(PluginConfig config, ManualLogSource logger)
        {
            _config = config;
            _log = logger;
        }

        void LateUpdate()
        {
            if (_config == null) return;
            var level = NetworkSceneSingleton<LevelInfo>.i;
            if (level == null) return;

            if (!GameplayUI.GameIsPaused && _config.TerrainGridKey.Pressed())
                _config.TerrainGridEnabled.Value = !_config.TerrainGridEnabled.Value;

            float opacity = _config.TerrainGridOpacity.Value;
            if (!_config.TerrainGridEnabled.Value || opacity <= 0f || _shaderMissing || !CockpitOverlayGate.Open()) return;
            if (!GameManager.GetLocalAircraft(out var plane) || plane == null || plane.disabled ||
                plane.speed < 30f || plane.radarAlt <= 2f) return;
            var cameras = SceneSingleton<CameraStateManager>.i;
            var main = cameras != null ? cameras.mainCamera : null;
            if (main == null || !TryLoad(level.LoadedMapSettings) || !Prepare()) return;

            string colourText = _config.TerrainGridColour.Value;
            if (_lastColourText != colourText)
            {
                _lastColourText = colourText;
                if (TerrainGridGeometry.TryColour(colourText, out var valid)) _colour = valid;
            }

            var global = plane.GlobalPosition();
            var aircraft = new Vector3(global.x, global.y, global.z);
            var eye = aircraft + (main.transform.position - global.ToLocalPosition());
            var current = new TerrainGridView
            {
                Aircraft = aircraft,
                Eye = eye,
                Colour = _colour,
                Strength = opacity,
                Radius = _config.TerrainGridRadius.Value * 1000f,
                Glow = _config.TerrainGridGlow.Value,
                Outline = _config.TerrainGridOutline.Value,
                PixelScale = _config.TerrainGridWidth.Value * Mathf.Tan(main.fieldOfView * (0.5f * Mathf.Deg2Rad)) /
                    Mathf.Max(1, main.pixelHeight)
            };

            RefreshMesh(current);
            if (_indexCount == 0) return;

            // A respawn or a jump to a distant camera must not show an old result.
            float drawTolerance = Math.Max(1_200f, current.Radius * 0.08f);
            if ((aircraft - _displayedView.Aircraft).sqrMagnitude > drawTolerance * drawTolerance ||
                (eye - _displayedView.Eye).sqrMagnitude > drawTolerance * drawTolerance) return;
            var anchor = new GlobalPosition(_displayedAnchor.x, _displayedAnchor.y, _displayedAnchor.z).ToLocalPosition();
            Draw(cameras, main, anchor, _displayedView.Radius, (eye - aircraft).magnitude);
        }

        void RefreshMesh(TerrainGridView current)
        {
            if (_pending != null)
            {
                if (!_pending.IsCompleted) return;
                var error = _pending.Result;
                _pending = null;
                var finished = _building;
                _building = null;
                if (finished == _builder)
                {
                    if (error != null)
                    {
                        _indexCount = 0;
                        _unsupportedMap = true;
                        _log.LogWarning("地形网格更新失败：" + error);
                        return;
                    }
                    _displayedView = _requestedView;
                    _displayedAnchor = finished.Anchor;
                    _indexCount = finished.IndexCount;
                    if (_indexCount > 0)
                    {
                        Upload(finished);
                        if (!_loggedMesh)
                        {
                            _loggedMesh = true;
                            _log.LogInfo($"地形网格已生成，半径 {_displayedView.Radius:F0} 米，{_indexCount / 3} 个三角形。");
                        }
                    }
                }
            }

            if (_unsupportedMap) return;
            float now = Time.unscaledTime;
            if (_live != null)
            {
                if (Datum.origin == null || PhysicsLayers.StaticsMask.value == 0) return;
                if (!_requested) current.Radius = Math.Min(current.Radius, 3000f);
                if (!_live.Fill(current.Aircraft.x, current.Aircraft.z, current.Radius, 320,
                    System.Diagnostics.Stopwatch.Frequency / 1000)) return;
                if (_requested && !current.ShouldRefresh(_requestedView, now - _lastBuild)) return;
                if (!_requested || current.Radius != _requestedView.Radius)
                    _log.LogInfo($"地形网格实地采样完成，半径 {current.Radius:F0} 米，累计 {_live.Samples} 点，陆地 {_live.DrySamples} 点。");
            }
            else if (_requested && !current.ShouldRefresh(_requestedView, now - _lastBuild)) return;
            var worker = _builder ?? (_builder = new TerrainGridBuild(_field));
            _building = worker;
            _requestedView = current;
            _lastBuild = now;
            _requested = true;
            _pending = Task.Run(() => worker.Build(current));
        }

        bool TryLoad(MapSettings map)
        {
            if (_map != map)
            {
                ResetForScene();
                _map = map;
            }
            if (_field != null) return true;
            if (_unsupportedMap || map == null || Time.unscaledTime < _nextLoad) return false;
            _nextLoad = Time.unscaledTime + 2f;

            var nativeMap = SceneSingleton<DynamicMap>.i;
            var imageObject = nativeMap == null ? null : nativeMap.mapImage;
            var image = imageObject == null ? null : imageObject.GetComponent<Image>();
            var sprite = map.MapImage != null ? map.MapImage : (image == null ? null : image.sprite);
            string asset = sprite == null ? null :
                MapAsset(sprite.texture == null ? null : sprite.texture.name) ?? MapAsset(sprite.name);
            if (asset != null)
            {
                try
                {
                    var stream = typeof(TerrainHeightField).Assembly.GetManifestResourceStream("BoscaliSummer.Command." + asset + ".bmap.deflate");
                    if (stream == null) throw new InvalidOperationException("缺少内置高度数据。");
                    _field = TerrainGridGeometry.ReadHeightField(stream, map.MapSize);
                    return true;
                }
                catch (Exception ex) { _log.LogWarning("地形网格改用实地采样，" + ex.Message); }
            }
            try
            {
                if (map.MapSize.x <= 0 || map.MapSize.y <= 0) return false;
                _live = new LiveTerrainGrid(map.MapSize, null);
                _field = _live.Field;
                _log.LogInfo($"地形网格采用实地采样，地图 {map.name}，间距 {TerrainGridGeometry.CellMetres} 米。");
                return true;
            }
            catch (Exception ex)
            {
                _unsupportedMap = true;
                _log.LogWarning("地形网格：" + ex.Message);
                return false;
            }
        }

        static string MapAsset(string name)
        {
            if (string.Equals(name, "terrain2_map", StringComparison.OrdinalIgnoreCase)) return "terrain2_map";
            if (string.Equals(name, "terrain_naval_map", StringComparison.OrdinalIgnoreCase)) return "terrain_naval_map";
            return null;
        }

        bool Prepare()
        {
            if (_mesh != null) return true;
            var shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null || !shader.isSupported)
            {
                _shaderMissing = true;
                _log.LogWarning("地形网格：无法使用线框着色器。");
                return false;
            }
            _material = new Material(shader) { name = "Dawn Terrain Grid", hideFlags = HideFlags.HideAndDontSave, renderQueue = 3500 };
            _material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            _material.SetInt("_DstBlend", (int)BlendMode.One);
            _material.SetInt("_Cull", (int)CullMode.Off);
            _material.SetInt("_ZWrite", 0);
            _material.SetInt("_ZTest", (int)CompareFunction.Always);
            _mesh = new Mesh { name = "Dawn Terrain Grid", hideFlags = HideFlags.HideAndDontSave };
            _mesh.MarkDynamic();
            const float extent = 2f * (TerrainGridGeometry.MaxRange + 240f);
            _bounds = new Bounds(Vector3.zero, new Vector3(extent, 30000f, extent));
            _mesh.subMeshCount = 1;
            return true;
        }

        void Upload(TerrainGridBuild result)
        {
            if (_mesh.vertexCount != result.Vertices.Length)
            {
                _mesh.Clear();
                _mesh.SetVertexBufferParams(result.Vertices.Length,
                    new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                    new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4));
                _mesh.SetIndexBufferParams(result.Indices.Length, IndexFormat.UInt32);
                _mesh.subMeshCount = 1;
            }
            _mesh.SetVertexBufferData(result.Vertices, 0, 0, result.VertexCount, 0,
                MeshUpdateFlags.DontRecalculateBounds);
            _mesh.SetIndexBufferData(result.Indices, 0, 0, _indexCount, MeshUpdateFlags.DontRecalculateBounds);
            _mesh.SetSubMesh(0, new SubMeshDescriptor(0, _indexCount, MeshTopology.Triangles)
            {
                firstVertex = 0, vertexCount = result.VertexCount, bounds = _bounds
            }, MeshUpdateFlags.DontRecalculateBounds);
            _mesh.bounds = _bounds;
        }

        void Draw(CameraStateManager cameras, Camera main, Vector3 anchor, float range, float cameraOffset)
        {
            Camera target = main;
            int layer = 0;
            var matrix = Matrix4x4.Translate(anchor);
            var cockpit = cameras.cockpitCamRender;
            if (cockpit != null && cockpit.isActiveAndEnabled && cameras.currentState == cameras.cockpitState)
            {
                int cockpitLayer = GhostCockpitMath.Layer(cockpit.cullingMask);
                if (cockpitLayer >= 0)
                {
                    GhostCockpitMath.Scales(cockpit.fieldOfView, main.fieldOfView, cockpit.farClipPlane, out float lateral, out float depth);
                    float rangeScale = 15000f / Math.Max(15000f, range + cameraOffset);
                    lateral *= rangeScale;
                    depth *= rangeScale;
                    matrix = cockpit.cameraToWorldMatrix * Matrix4x4.Scale(new Vector3(lateral, lateral, depth))
                        * main.worldToCameraMatrix * matrix;
                    target = cockpit;
                    layer = cockpitLayer;
                }
            }
            Graphics.DrawMesh(_mesh, matrix, _material, layer, target, 0, null, ShadowCastingMode.Off, false, null, LightProbeUsage.Off);
        }

        public void ResetForScene()
        {
            _map = null;
            _field = null;
            _live = null;
            _loggedMesh = false;
            _builder = null;
            _requested = false;
            _indexCount = 0;
            _unsupportedMap = false;
            _nextLoad = 0f;
        }

        void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_material != null) Destroy(_material);
        }
    }
}

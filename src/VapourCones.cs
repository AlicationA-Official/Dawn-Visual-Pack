using System;
using System.Collections.Generic;
using BepInEx.Logging;
using BoscaliSummer.Core.Fx;
using BoscaliSummer.Features.Immersion.Visuals;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DawnVisualPack
{
    // One owner for the replacement particles and the original renderers.
    // Native simulation continues, including its angle-of-attack and Mach curve.
    internal sealed class VapourCones
    {
        readonly PluginConfig _config;
        readonly ManualLogSource _log;
        readonly Vapour _driver = new Vapour();
        readonly List<VaporEffect> _effects = new List<VaporEffect>();
        readonly HashSet<Aircraft> _scanned = new HashSet<Aircraft>();
        readonly HashSet<ParticleSystemRenderer> _hidden = new HashSet<ParticleSystemRenderer>();
        AccessTools.FieldRef<VaporEffect, VaporEmitter[]> _emitters;
        AccessTools.FieldRef<VaporEmitter, bool> _transonic, _contrail;
        Material _material;
        Texture2D _mask;
        const int Resolution = 64;
        readonly Color32[] _pixels = new Color32[Resolution * Resolution];
        AnimationCurve _spread;
        Gradient _fade;
        int _tintId;
        bool _emissive, _failed;
        float _nextScan, _softness = -1f, _brightness = -1f, _density = -1f;

        internal VapourCones(PluginConfig config, ManualLogSource log)
        {
            _config = config;
            _log = log;
        }

        internal int Tracked => _driver.Tracked;

        internal static bool IsStockCone(string name, bool transonic, bool contrail) =>
            transonic && !contrail && string.Equals(name, "vaporCone", StringComparison.OrdinalIgnoreCase);

        void HideNative(Aircraft plane)
        {
            plane.GetComponentsInChildren<VaporEffect>(true, _effects);
            foreach (var fx in _effects)
            {
                if (!fx) continue;
                var entries = _emitters(fx);
                if (entries == null) continue;
                foreach (var e in entries)
                {
                    if (e == null || !e.particles || !IsStockCone(e.particles.name, _transonic(e), _contrail(e))) continue;
                    var renderer = e.particles.GetComponent<ParticleSystemRenderer>();
                    // Do not claim a renderer already suppressed by the game or another mod.
                    if (!renderer || renderer.forceRenderingOff) continue;
                    _hidden.Add(renderer);
                    renderer.forceRenderingOff = true;
                    NativePerformance.Own(e.particles, renderer, true);
                }
            }
            _effects.Clear();
        }

        void Scan()
        {
            _scanned.RemoveWhere(static plane => !plane || plane.disabled || !plane.gameObject.activeInHierarchy);
            _hidden.RemoveWhere(static renderer => !renderer);
            foreach (var plane in UnitRegistry.allAircraft)
                if (plane && !plane.disabled && plane.gameObject.activeInHierarchy && _scanned.Add(plane))
                    HideNative(plane);
            _nextScan = Time.unscaledTime + 0.5f;
        }

        void Initialize()
        {
            _emitters = AccessTools.FieldRefAccess<VaporEffect, VaporEmitter[]>("emitters");
            _transonic = AccessTools.FieldRefAccess<VaporEmitter, bool>("transonic");
            _contrail = AccessTools.FieldRefAccess<VaporEmitter, bool>("contrail");
            var puff = SmokeFx.Puff;
            if (!puff || !puff.shader || !puff.shader.isSupported)
                throw new InvalidOperationException("未找到可用的水汽材质。");

            // The source material also serves contrails and dust. Only this copy
            // receives the cone's white mask, HDR tint and faint emissive fill.
            _material = new Material(puff) { name = "Dawn Vapour Cone", hideFlags = HideFlags.HideAndDontSave };
            _mask = new Texture2D(Resolution, Resolution, TextureFormat.RGBA32, false) {
                name = "Dawn Vapour Falloff", hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            _material.SetTexture(_material.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex", _mask);
            _tintId = Shader.PropertyToID(_material.HasProperty("_BaseColor") ? "_BaseColor" : "_Color");
            _emissive = _material.HasProperty("_EmissionColor") && _material.HasProperty("_EmissionMap");
            if (_emissive)
            {
                _material.SetTexture("_EmissionMap", Texture2D.whiteTexture);
                _material.EnableKeyword("_EMISSION");
            }
            _spread = AnimationCurve.Linear(0f, 0.78f, 1f, 1.28f);
            _fade = new Gradient();
            _fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.13f),
                    new GradientAlphaKey(0.78f, 0.36f), new GradientAlphaKey(0.25f, 0.72f),
                    new GradientAlphaKey(0f, 1f) });
        }

        // Keep a defined leading edge. Broaden the transition as softness rises.
        internal static float Falloff(float radius, float softness)
        {
            float inner = 0.38f - 0.35f * softness;
            float outer = 0.66f + 0.34f * softness;
            float t = Mathf.Clamp01((radius - inner) / (outer - inner));
            return 0.52f * (1f - t * t * (3f - 2f * t));
        }

        void UpdateMask(float softness)
        {
            for (int y = 0; y < Resolution; y++)
            for (int x = 0; x < Resolution; x++)
            {
                float u = (x + 0.5f) * (2f / Resolution) - 1f;
                float v = (y + 0.5f) * (2f / Resolution) - 1f;
                float a = Falloff(Mathf.Sqrt(u * u + v * v), softness);
                a *= 0.84f + 0.16f * Mathf.PerlinNoise(x * 0.31f, y * 0.31f);
                _pixels[y * Resolution + x] = new Color32(255, 255, 255, (byte)(255f * a + 0.5f));
            }
            _mask.SetPixels32(_pixels);
            _mask.Apply(false, false);
            _softness = softness;
        }

        internal static float WhiteLevel(float daylight, float brightness) =>
            Mathf.Min(1f, 0.20f + 0.80f * daylight) * brightness;

        void UpdateLook(float daylight)
        {
            float softness = _config.ConeSoftness.Value;
            if (softness != _softness) UpdateMask(softness);
            float white = WhiteLevel(daylight, _config.ConeBrightness.Value);
            float density = _config.ConeDensity.Value;
            if (white == _brightness && density == _density) return;
            _material.SetColor(_tintId, new Color(white, white, white, density));
            if (_emissive)
            {
                float fill = 0.055f * white;
                _material.SetColor("_EmissionColor", new Color(fill, fill, fill, 1f));
            }
            _brightness = white;
            _density = density;
        }

        void Style(Aircraft plane, ParticleSystem cone)
        {
            var renderer = cone.GetComponent<ParticleSystemRenderer>();
            if (!renderer) throw new InvalidOperationException("蒸汽锥缺少粒子渲染器。");
            if (renderer.sharedMaterial == _material) return;
            // Catch a newly spawned plane before its first frame, even between scans.
            HideNative(plane);
            renderer.sharedMaterial = _material;
            var color = cone.colorOverLifetime;
            color.color = new ParticleSystem.MinMaxGradient(_fade);
            var size = cone.sizeOverLifetime;
            size.size = new ParticleSystem.MinMaxCurve(1f, _spread);
            size.enabled = true;
        }

        internal void Tick(Vector3 eye, bool enabled, float humidity, float daylight)
        {
            if (_failed) return;
            if (!enabled || Datum.origin == null || UnitRegistry.allAircraft == null)
            {
                if (_material || _hidden.Count != 0 || Tracked != 0) Reset();
                return;
            }
            try
            {
                if (!_material) Initialize();
                UpdateLook(daylight);
                if (Time.unscaledTime >= _nextScan) Scan();
                // Apply daylight only once, on our material. The embedded driver
                // still computes the per-particle opacity and emission rate.
                _driver.Tick(eye, true, humidity, 1f);
                foreach (var item in _driver.crafts)
                    if (item.Key && item.Value.Cone) Style(item.Key, item.Value.Cone);
            }
            catch (Exception ex)
            {
                _failed = true;
                Reset();
                _log?.LogWarning("蒸汽锥美化已回退到游戏原版。" + ex);
            }
        }

        internal void Reset()
        {
            foreach (var renderer in _hidden)
                if (renderer)
                {
                    NativePerformance.Own(renderer.GetComponent<ParticleSystem>(), renderer, false);
                    renderer.forceRenderingOff = false;
                }
            _hidden.Clear();
            _scanned.Clear();
            _effects.Clear();
            _nextScan = 0;
            // Destroy is deferred until the end of the frame. Hide now so the
            // native cone and the replacement cannot overlap on the toggle frame.
            foreach (var item in _driver.crafts)
                if (item.Value.Cone) item.Value.Cone.gameObject.SetActive(false);
            _driver.Reset();
            if (_material) Object.Destroy(_material);
            if (_mask) Object.Destroy(_mask);
            _material = null;
            _mask = null;
            _spread = null;
            _fade = null;
            _softness = _brightness = _density = -1f;
        }
    }
}

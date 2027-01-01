using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using BepInEx.Logging;
using BoscaliSummer.Core.Contracts;
using BoscaliSummer.Core.Game;
using BoscaliSummer.Core.Lifecycle;
using BoscaliSummer.Core.Ui;
using BoscaliSummer.Features.Hud.Domain;
using BoscaliSummer.Features.Hud.Runtime;
using BoscaliSummer.Ui;
using BoscaliSummer.Ui.Pure;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace DawnVisualPack
{
    internal sealed class MissileLinesOverlay : MonoBehaviour, ISceneService
    {
        const int MaxShown = 4;
        readonly MissileTracker _tracker = new MissileTracker();
        readonly Dictionary<Unit,(bool visible, Vector2 anchor, float half, Vector3 world)> _markedTargets = new(MaxShown);
        readonly int[] _seconds = new int[MaxShown];
        readonly TextMeshProUGUI[] _labels = new TextMeshProUGUI[MaxShown];
        ConfigEntry<bool> _enabled;
        AccessTools.FieldRef<Missile, Unit> _targetOf;
        CombatHUD _hud;
        Canvas _canvas;
        RectTransform _root;
        AvVector _lines;
        int _labelsUsed;
        float _scale;
        HudView _view;

        internal void Configure(ConfigEntry<bool> enabled, ManualLogSource log)
        {
            _enabled = enabled;
            try { _targetOf = AccessTools.FieldRefAccess<Missile, Unit>("target"); }
            catch (ArgumentException ex) { log.LogWarning("导弹连线无法读取当前游戏版本的导弹目标：" + ex.Message); }
        }

        void LateUpdate()
        {
            if (_targetOf == null || _enabled == null || !_enabled.Value ||
                !GameManager.GetLocalAircraft(out var own) || own == null || own.disabled)
            {
                _tracker.Release();
                Hide();
                return;
            }
            if (!CockpitOverlayGate.NotSuppressed())
            {
                Hide();
                return;
            }

            // We draw live missiles in registration order. Avoid ranking the
            // nearest three and constructing weapon details that are never read.
            if (own != _tracker.subscribed) _tracker.Swap(own);
            var live = _tracker.live;
            for (int i = live.Count-1; i >= 0; --i)
                if (!live[i] || live[i].disabled) live.RemoveAt(i);
            var missiles = _tracker.Missiles;
            var cameras = SceneSingleton<CameraStateManager>.i;
            var camera = cameras == null ? null : cameras.mainCamera;
            var hud = SceneSingleton<CombatHUD>.i;
            if (missiles.Count == 0 || camera == null || hud == null || !EnsureCanvas(hud))
            {
                Hide();
                return;
            }

            _view = new HudView(camera, ((RectTransform)_canvas.transform).rect.size, _canvas.scaleFactor);
            float scale = _view.CanvasSize.y / 1080f;
            if (!_view.Valid || scale <= 0.01f)
            {
                Hide();
                return;
            }

            if (_scale != scale)
            {
                _scale = scale;
                _root.localScale = new Vector3(scale, scale, 1f);
            }
            Color colour = VanillaHudStyle.Colours.AllClear;
            var ink = new Rgba(colour.r, colour.g, colour.b, colour.a);
            var selected = hud.GetTargetList();
            var buffer = _lines.Buffer;
            buffer.Clear();
            _labelsUsed = 0;
            _markedTargets.Clear();
            for (int i = 0, shown = 0; i < missiles.Count && shown < MaxShown; i++)
            {
                var missile = missiles[i];
                if (missile == null || missile.disabled) continue;
                PaintMissile(buffer, missile, own, selected, ink);
                shown++;
            }

            for (int i = _labelsUsed; i < _labels.Length; i++)
                if (_labels[i].gameObject.activeSelf) _labels[i].gameObject.SetActive(false);
            _lines.Commit(false);
            bool any = buffer.Count != 0 || _labelsUsed != 0;
            if (_root.gameObject.activeSelf != any) _root.gameObject.SetActive(any);
        }

        bool EnsureCanvas(CombatHUD hud)
        {
            if (_hud == hud && _root != null && _canvas != null) return true;
            DestroyCanvas();
            if (hud.iconLayer == null) return false;
            _canvas = hud.iconLayer.GetComponentInParent<Canvas>();
            if (_canvas == null) return false;
            _hud = hud;
            _root = (RectTransform)new GameObject("Dawn Visual Pack Missile Lines", typeof(RectTransform)).transform;
            _root.SetParent(_canvas.transform, false);
            _root.SetAsFirstSibling();
            _root.anchorMin = _root.anchorMax = _root.pivot = new Vector2(0.5f, 0.5f);
            _root.sizeDelta = _root.anchoredPosition = Vector2.zero;
            _root.gameObject.SetActive(false);
            _lines = AvVector.Create(_root, "Missile lines", 1600, 1.25f, 0.3f);
            VanillaHudStyle.TryHudFont(out var font, out var material);
            for (int i = 0; i < _labels.Length; i++)
            {
                var label = HudText.Make(_root, "Impact time", font, material,
                    TextAlignmentOptions.Center, 12f, TextOverflowModes.Overflow);
                var rect = label.rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0f);
                rect.sizeDelta = new Vector2(220f, 18f);
                label.fontStyle |= FontStyles.Bold;
                label.characterSpacing = 2f;
                label.richText = false;
                label.gameObject.SetActive(false);
                _labels[i] = label;
            }
            return true;
        }

        void PaintMissile(AvQuadBuffer buffer, Missile missile, Aircraft own, List<Unit> selected, Rgba ink)
        {
            Vector3 position = missile.transform.position;
            Vector3 velocity = Velocity(missile);
            if (Project(position, out var start) && Project(position + velocity * 0.2f, out var ahead))
            {
                var direction = ahead - start;
                float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
                AvStrokes.Chevron(buffer, start.x, start.y, 9f, angle, 1.8f, ink);
            }

            Unit target = _targetOf(missile);
            if (target == null || target.disabled) return;
            bool first = !_markedTargets.TryGetValue(target,out var projection);
            if (first)
            {
                projection.visible = TargetAnchor(own,target,out projection.anchor,out projection.half,out projection.world);
                _markedTargets.Add(target,projection);
            }
            var (anchored,anchor,half,world) = projection;
            Rgba targetInk = selected != null && selected.Contains(target)
                ? ink : HudInk.Range(ink, Vector3.Distance(_view.Eye, world));
            if (_view.Clip(position, world, out var from, out var to))
                AvStrokes.DashedLine(buffer, from.x / _scale, from.y / _scale, to.x / _scale, to.y / _scale,
                    6f, 5f, 1.4f, targetInk.WithAlpha(targetInk.A * 0.55f));
            if (!first || !anchored) return;

            float radius = half + 4f;
            AvStrokes.Ring(buffer, anchor.x, anchor.y, radius, 32, 1.5f, targetInk);
            Tick(1f, 0f);
            Tick(-1f, 0f);
            Tick(0f, 1f);
            Tick(0f, -1f);
            int seconds = ImpactSeconds(world - position, velocity - Velocity(target));
            if (seconds >= 0)
            {
                var label = _labels[_labelsUsed++];
                label.rectTransform.anchoredPosition = anchor + new Vector2(radius + 48f, -7f);
                label.color = new Color(targetInk.R, targetInk.G, targetInk.B, targetInk.A);
                if (!label.gameObject.activeSelf || _seconds[_labelsUsed-1] != seconds)
                {
                    _seconds[_labelsUsed-1] = seconds;
                    label.SetText("IMPACT {0:0}S", seconds);
                }
                if (!label.gameObject.activeSelf) label.gameObject.SetActive(true);
            }

            void Tick(float x, float y)
            {
                AvStrokes.Line(buffer, anchor.x + x * radius, anchor.y + y * radius,
                    anchor.x + x * (radius + 4f), anchor.y + y * (radius + 4f), 1f, targetInk, 0f);
            }
        }

        static Vector3 Velocity(Unit unit)
        {
            var body = unit.rb;
            return body != null ? body.linearVelocity : Vector3.zero;
        }

        internal static int ImpactSeconds(Vector3 displacement, Vector3 relativeVelocity)
        {
            float distance = displacement.magnitude;
            if (distance <= 1f) return -1;
            float closing = Vector3.Dot(relativeVelocity, displacement / distance);
            return closing > 5f ? (int)MathF.Min(99f, MathF.Ceiling(distance / closing)) : -1;
        }

        bool Project(Vector3 world, out Vector2 screen)
        {
            if (!_view.Project(world, out screen)) return false;
            screen /= _scale;
            return Mathf.Abs(screen.x) < 0.75f * _view.CanvasSize.x / _scale && Mathf.Abs(screen.y) < 810f;
        }

        bool TargetAnchor(Aircraft own, Unit target, out Vector2 screen, out float half, out Vector3 world)
        {
            world = target.transform.position;
            half = 14f;
            if (!_hud.TryGetMarker(target, out var marker) || marker == null || marker.image == null)
                return Project(world, out screen);

            var hq = own.NetworkHQ;
            if (marker.outdated && hq != null && hq.TryGetKnownPosition(target, out var known))
                world = known.ToLocalPosition();
            if (!marker.image.isActiveAndEnabled) return Project(world, out screen);

            var rect = marker.image.rectTransform;
            screen = _view.FromScreen(rect.position) / _scale;
            float width = rect.rect.width * 0.5f * rect.lossyScale.x / (_view.Scale * _scale);
            if (width > 2f && width < 200f) half = width;
            return true;
        }

        void Hide()
        {
            if (_root != null && _root.gameObject.activeSelf) _root.gameObject.SetActive(false);
        }

        void DestroyCanvas()
        {
            if (_root != null)
            {
                Hide();
                Destroy(_root.gameObject);
            }
            _root = null;
            _canvas = null;
            _hud = null;
            _scale = 0f;
        }

        public void ResetForScene()
        {
            _tracker.Release();
            Array.Clear(_seconds,0,_seconds.Length);
            _markedTargets.Clear();
            DestroyCanvas();
        }

        void OnDestroy() => ResetForScene();
    }
}

// Client-local environment dressing driver. This is a scoped reimplementation of
// the visual half of BoscaliSummer's WorldFx: the same per-frame argument
// derivation and the same visual components, without the cockpit pilot, visor,
// AR approach tunnel, near-miss audio, missile boom, parked-AI or explosion
// muffle behaviours that live in the original WorldFx/ImmersionManager.
using System;
using System.Collections.Generic;
using BoscaliSummer.Core.Contracts;
using BoscaliSummer.Core.Fx;
using BoscaliSummer.Core.Game;
using BoscaliSummer.Core.Lifecycle;
using BoscaliSummer.Core.Services;
using BoscaliSummer.Features.Immersion.Configuration;
using BoscaliSummer.Features.Immersion.Visuals;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace DawnVisualPack
{
    internal sealed class EnvironmentFx : MonoBehaviour, IClientEffect, ISceneService
    {
        ImmersionSettings _settings;
        ConfigEntry<bool> _worldDetailEnabled;
        ManualLogSource _log;

        FlightContrails _contrails;
        DustWake _dust;
        AirfieldLights _airfield;
        CityLights _city;
        VapourCones _vapour;
        WingtipVortices _vortices;
        SkyOptics _optics;
        VegetationDressing _vegetation;
        WorldDetailDressing _worldDetail;

        float _opticsAge;
        bool _opticsSky;
        WeatherViewSample _opticsHere;
        float _opticsRainAhead;
        bool _failed;
        bool _environmentValid;
        FlightEnvironmentSnapshot _environment;

        public void Configure(PluginConfig config, ManualLogSource log)
        {
            _settings = config.Immersion;
            _worldDetailEnabled = config.WorldDetailEnabled;
            _vortices = new WingtipVortices(config, log);
            _log = log;
            _contrails = new FlightContrails(log);
            _dust = new DustWake();
            _airfield = new AirfieldLights();
            _city = new CityLights();
            _vapour = new VapourCones(config, log);
            _optics = new SkyOptics();
            _vegetation = new VegetationDressing();
            _worldDetail = new WorldDetailDressing();
            _opticsAge = 0.25f;
        }

        // IClientEffect
        public string EffectId => "visual-environment";

        public void ReleaseFx() => ResetForScene();

        public void DescribeFx(IDictionary<string, object> state)
        {
            if (state == null) return;
            state["contrails"] = _contrails?.Emitters ?? 0;
            state["dustWake"] = _dust?.Particles ?? 0;
            state["airfieldLights"] = _airfield?.Fields ?? 0;
            state["cityLights"] = _city?.Lights ?? 0;
            state["vapourTracked"] = _vapour?.Tracked ?? 0;
            state["skyOptics"] = _optics?.Showing;
        }

        // ISceneService
        public void ResetForScene()
        {
            Unity6.VisualWork.Reset();
            ResetCondensation();
            _dust?.Reset();
            _airfield?.Reset();
            _city?.Reset();
            _optics?.Reset();
            _vegetation?.Reset();
            _worldDetail?.Reset();
            _opticsSky = false;
            _opticsAge = 0.25f;
            _opticsRainAhead = 0f;
        }

        void Update()
        {
            if (_settings == null || _failed) return;
            try
            {
                Tick();
            }
            catch (Exception ex)
            {
                _failed = true;
                ResetCondensation();
                _log?.LogError("Environment visuals disabled after an update failure: " + ex);
            }
        }

        void Tick()
        {
            bool on = _settings.Enabled.Value && !Application.isBatchMode;
            bool available = on && !ForeignMods.WorldFxYielded;
            _environmentValid = ModuleServices.TryGet<IFlightEnvironmentView>(out var environment)
                && environment.TryGet(out _environment);

            var manager = SceneSingleton<CameraStateManager>.i;
            if (manager == null) { ResetCondensation(); return; }
            var camera = manager.mainCamera;
            var eye = manager.transform.position;
            float dt = Time.deltaTime;
            float light = Daylight();

            _vegetation?.Tick(camera, on && _settings.ForestVariationEnabled.Value,
                on && _settings.UnderbrushEnabled.Value);

            _contrails?.Tick(camera ? camera.transform.position : eye,
                available && camera && _settings.ContrailsEnabled.Value, light);
            _dust?.Tick(eye, available && _settings.DustWakeEnabled.Value, light, dt);

            float night = LightPoints.NightLevel();
            LightPoints.Night(night);

            var global = eye.ToGlobalPosition().AsVector3();
            bool notAftermath = !RadioAftermath.Active;

            _airfield?.Tick(global,
                on && notAftermath && _settings.AirfieldLightsEnabled.Value && !ForeignMods.AirfieldYielded,
                night, Time.time);
            _city?.Tick(global, on && notAftermath && _settings.CityLightsEnabled.Value, night);

            _vapour?.Tick(eye, available && _settings.VapourEnabled.Value, Humidity(), light);

            Optics(camera, eye, on && _settings.SkyOpticsEnabled.Value, dt);
        }

        void ResetCondensation()
        {
            _contrails?.Reset();
            _vapour?.Reset();
            _vortices?.Reset();
        }

        void OnDisable() => ResetCondensation();
        void OnDestroy() { ResetCondensation(); Unity6.VisualWork.Reset(); }

        void LateUpdate()
        {
            if (_settings == null || _failed) { _vortices?.Reset(); return; }
            try
            {
                bool on = _settings.Enabled.Value && !Application.isBatchMode;
                var manager = SceneSingleton<CameraStateManager>.i;
                _vortices?.Tick(on && !ForeignMods.WorldFxYielded && manager != null ? manager.mainCamera : null,
                    Daylight(), Humidity());
                if (manager == null) return;
                _worldDetail?.Tick(manager.mainCamera, on && _worldDetailEnabled.Value);
            }
            catch (Exception ex)
            {
                _failed = true;
                ResetCondensation();
                _log?.LogError("Environment visuals disabled after a late-update failure: " + ex);
            }
        }

        static float Daylight()
        {
            var sun = RenderSettings.sun;
            if (sun == null) return 1f;
            float up = Vector3.Dot(-sun.transform.forward, Vector3.up);
            return Mathf.Lerp(0.25f, 1f, Mathf.Clamp01(up * 5f + 0.3f));
        }

        float Snow()
        {
            if (!_environmentValid || !_environment.ValidWeather) return 0f;
            return Mathf.Clamp01(_environment.Snow01);
        }

        float Humidity()
        {
            if (!_environmentValid || !_environment.ValidWeather) return 0.4f;
            return Mathf.Max(
                Mathf.Clamp01(1f - (_environment.TemperatureC - _environment.DewpointC) / 15f),
                _environment.Condensation01);
        }

        void Optics(Camera camera, Vector3 eye, bool enabled, float dt)
        {
            _opticsAge += dt;
            if (!enabled)
            {
                _opticsSky = false;
                _opticsAge = 0.25f;
            }
            else if (_opticsAge >= 0.25f)
            {
                _opticsAge = 0f;
                _opticsRainAhead = 0f;

                ModuleServices.TryGet<IWeatherView>(out var view);
                if (view is UnityEngine.Object unityView && unityView == null) view = null;
                if (view != null)
                    _opticsSky = view.TrySample(eye.x, eye.z, out _opticsHere);
                else
                    _opticsSky = false;

                if (_opticsSky)
                {
                    var sun = RenderSettings.sun;
                    if (sun != null)
                    {
                        var forward = sun.transform.forward;
                        forward.y = 0f;
                        var far = eye + forward.normalized * 4000f;
                        if (view.TrySample(far.x, far.z, out var ahead))
                            _opticsRainAhead = ahead.Rain01 * (1f - Snow());
                    }
                }
            }
            _optics?.Tick(camera, enabled, _opticsSky, _opticsHere, _opticsRainAhead, eye.y, dt);
        }
    }
}

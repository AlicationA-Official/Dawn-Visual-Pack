using BepInEx.Logging;
using BoscaliSummer.Core.Contracts;
using BoscaliSummer.Core.Lifecycle;
using BoscaliSummer.Core.Services;
using BoscaliSummer.Features.Effects.Configuration;
using BoscaliSummer.Features.Effects.Runtime;
using UnityEngine;

namespace DawnVisualPack
{
    internal sealed class CinematicGrade : MonoBehaviour, ISceneService
    {
        // Match the original DisplayGrade refresh rate. CinematicPost owns the volume
        // and restores the native presentation when night vision takes over.
        const float ApplyInterval = 0.25f;

        readonly CinematicPost _post = new CinematicPost();
        CinematicSettings _settings;
        ManualLogSource _log;
        float _nextApply;
        bool _failed;

        internal void Configure(CinematicSettings settings, ManualLogSource log)
        {
            _settings = settings;
            _log = log;
        }

        void Update()
        {
            if (_settings == null || _failed) return;
            if (!_settings.Enabled.Value || _settings.Strength.Value <= 0f)
            {
                if (_nextApply != 0f) ResetForScene();
                return;
            }
            if (Time.unscaledTime < _nextApply) return;
            _nextApply = Time.unscaledTime + ApplyInterval;

            try
            {
                var level = NetworkSceneSingleton<LevelInfo>.i;
                var cameras = SceneSingleton<CameraStateManager>.i;
                var camera = cameras != null ? cameras.mainCamera : null;
                float sunHeight = level != null && level.sun != null ? -level.sun.transform.forward.y : 1f;
                float altitude = camera != null ? (float)camera.transform.GlobalPosition().y : 0f;
                float cloudShade = 0f;
                float rain = 0f;
                if (ModuleServices.TryGet<IFlightEnvironmentView>(out var weather) &&
                    weather.TryGet(out var snapshot) && snapshot.ValidWeather)
                {
                    cloudShade = snapshot.CloudShade01;
                    rain = snapshot.Precipitation01 * (1f - snapshot.Snow01);
                }
                _post.Apply(_settings, level, transform, new CinematicAtmosphere(sunHeight, cloudShade, rain, altitude));
            }
            catch (System.Exception ex)
            {
                _failed = true;
                ResetForScene();
                _log.LogWarning("Cinematic colour grading stopped after an update failed: " + ex);
            }
        }

        public void ResetForScene()
        {
            _nextApply = 0f;
            _post.Release();
        }

        void OnDisable() => ResetForScene();
        void OnDestroy() => ResetForScene();
    }
}

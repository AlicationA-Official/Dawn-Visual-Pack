using System;
using DawnVisualPack.Unity6;
using BoscaliSummer.Features.Weather.Domain;
using NuclearOption.Effects.VolumetricClouds;

namespace DawnVisualPack
{
    // One sample for cloud density, shadows, atmospheric cover and sunlight.
    internal struct CloudSignal
    {
        internal float Cover, Tall, Depth, Rain, Fog, Flat;
        static float Safe(float n, float fallback) => float.IsNaN(n) || float.IsInfinity(n) ? fallback : n;
        static float Unit(float n) => Math.Max(0f, Math.Min(1f, Safe(n, 0f)));
        static float Mix(float a, float b, float t) => a + (b - a) * t;

        internal static CloudSignal Sample(float conditions, float sky, float low, float convection,
            float rain, float thickness, float min, float max)
        {
            rain = Unit(rain);
            var cover = Math.Max(Unit(low), Unit(sky));
            var storm = Unit(convection) * Math.Max(cover, rain);
            // The legacy weather export is capped at 0.6 and attenuates
            // convection. Use the full local field for the new renderer.
            var amount = Math.Max(0.30f * Unit(conditions) + 0.70f * cover, rain * 0.94f);
            return new CloudSignal {
                Cover = Math.Max(Unit(min), Math.Min(Unit(max), amount)),
                Tall = Unit(storm + 0.15f * rain),
                Depth = Math.Max(350f, Math.Min(8500f, Safe(thickness, 0f))),
                Rain = rain
            };
        }

        internal void Approach(CloudSignal target, float seconds)
        {
            Cover = CloudTransition.Cover(Cover, target.Cover, seconds);
            Tall = CloudTransition.Cover(Tall, target.Tall, seconds);
            Rain = CloudTransition.Cover(Rain, target.Rain, seconds);
            Depth = CloudTransition.Step(Depth, target.Depth, seconds, 110f);
            Fog = CloudTransition.Cover(Fog, target.Fog, seconds);
            Flat = CloudTransition.Cover(Flat, target.Flat, seconds);
        }

        internal void Command(WeatherKey key)
        {
            if (WeatherProfiles.Fixed(key))
            {
                Cover = WeatherProfiles.Coverage(key.SkyPin);
                switch (key.SkyPin)
                {
                    case WeatherProfiles.Clear: Tall = Rain = 0f; Depth = 1000; break;
                    case WeatherProfiles.Fair: Tall = Rain = 0f; Depth = WeatherProfiles.FairDepth; Flat = 1; break;
                    case WeatherProfiles.Moderate: Tall = .24f; Rain = 0; Depth = 2000; Flat = .1f; break;
                    case WeatherProfiles.Overcast: Tall = Rain = 0f; Depth = 1450; Flat = 1; break;
                    case WeatherProfiles.Wet: Tall = 0.15f; Depth = 3300; Flat = 0.65f; break;
                    case WeatherProfiles.Storm: Tall = 1f; Depth = 7600; break;
                }
            }
            else if (key.Sets == WeatherProfiles.Fog)
            {
                Fog = 1f; Cover = 0.32f; Tall = Rain = 0f; Depth = 600f; Flat = 1f;
            }
            else if (key.Sets == WeatherProfiles.Wave)
            {
                Cover = 0.42f; Tall = Rain = 0f; Depth = 850; Flat = 1f;
            }
            else if (key.Sets == WeatherProfiles.Eye)
            {
                // The eye is cut out separately. Keep a wall around it even
                // when the local sensor at the centre reports a clear sky.
                Cover = 0.97f; Tall = 0.94f; Depth = 7500;
            }
        }

        internal VolumetricCloudWeatherState Shape(VolumetricCloudWeatherState native,
            VolumetricCloudWeatherSettings result)
        {
            // Start with the map's own interpolation, then flatten stratus
            // and use the atmosphere channel for the explicit fog command.
            float dry = Unit(1f - Rain * 5f) * Unit((.94f - Cover) / .15f) * (1f - Fog);
            float thin = dry * Unit((.44f - Cover) / .20f) * Unit((1100f - Depth) / 400f);
            float shapeBlend = Math.Max(.40f + .50f * Flat, thin);
            result.baseCoverage = Unit(Mix(native.baseCoverage, Cover, .22f + .68f * dry + .06f * thin));
            result.tallCoverage = Unit(Mix(native.tallCoverage, Tall, shapeBlend));
            result.thickness = Math.Max(300f, Math.Min(9000f,
                Mix(native.thickness, Depth, shapeBlend) * (1f + 0.28f * Tall)));
            result.densityMultiplier = Math.Max(0f, Math.Min(4f,
                native.densityMultiplier * (1f + 0.23f * Rain + 0.12f * Tall - .42f * thin)));
            result.ambientFog = Mix(native.ambientFog, 0.8f, Fog);
            result.overcastDarkening = native.overcastDarkening;
            result.atmosphereDesaturation = native.atmosphereDesaturation;
            result.atmosphereFogDarkening = native.atmosphereFogDarkening;
            return new VolumetricCloudWeatherState(result);
        }
    }
}

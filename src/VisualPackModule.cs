// Environment visuals module: installs only client-local environment dressing.
// AI, weapon, aircraft, campaign, command, radio and combat-aid features are not
// part of this module and their code is not present in the Core assembly.
using System;
using BoscaliSummer.Core.Contracts;
using BoscaliSummer.Core.Modules;

namespace DawnVisualPack
{
    internal sealed class VisualPackModule : IModule
    {
        static readonly ModuleMetadata Meta = new ModuleMetadata(
            "visual-environment",
            "Environment visuals",
            Array.Empty<string>());

        readonly PluginConfig _config;

        public VisualPackModule(PluginConfig config)
        {
            _config = config;
        }

        public ModuleMetadata Metadata => Meta;

        public Type[] PatchTypes => Array.Empty<Type>();

        public void Install(ModuleContext context)
        {
            var fx = context.AddSceneService<EnvironmentFx>(50);
            fx.Configure(_config, context.Logger);
            context.AddClientEffect(fx);

            RegisterClientSettings(context);
        }

        // The same client toggles the original "WORLD FX"/"GROUND" page exposes, bound to
        // this pack's own config entries. They are optional; the BepInEx config file works
        // without any UI.
        void RegisterClientSettings(ModuleContext context)
        {
            var s = _config.Immersion;
            context.AddClientSetting("WORLD FX", "CONTRAILS",
                "Jets and powered missiles leave wind-drifted contrails in cold, humid air at altitude.",
                s.ContrailsEnabled, null, null);
            context.AddClientSetting("WORLD FX", "DUST WAKE",
                "Aircraft fast and very low over land kick up a dust wake behind them.",
                s.DustWakeEnabled, null, null);
            context.AddClientSetting("WORLD FX", "AIRFIELD LIGHTS",
                "At night: runway and taxiway edges, threshold bars, approach lights, a PAPI glide-path guide and the tower beacon.",
                s.AirfieldLightsEnabled, null, null);
            context.AddClientSetting("WORLD FX", "CITY LIGHTS",
                "At night: lit windows and sodium street lamps on every town, fading in at dusk.",
                s.CityLightsEnabled, null, null);
            context.AddClientSetting("WORLD FX", "VAPOUR",
                "In humid air a vapour cone forms around aircraft near Mach 1.",
                s.VapourEnabled, null, null);
            context.AddClientSetting("WORLD FX", "SKY OPTICS",
                "Halo and sundogs under thin cloud, rainbows opposite the sun in showers, a glory above a cloud deck, and meteors on clear nights.",
                s.SkyOpticsEnabled, null, null);
            context.AddClientSetting("GROUND", "FOREST VARIETY",
                "Mixed tree crowns, heights and colours using the native forest renderer.",
                s.ForestVariationEnabled, null, null);
            context.AddClientSetting("GROUND", "GROUND VEGETATION",
                "Handcrafted bushes, rocks and fallen wood nearby, using bounded instanced draws.",
                s.UnderbrushEnabled, null, null);
        }
    }
}

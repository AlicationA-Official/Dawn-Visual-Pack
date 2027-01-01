using System;
using BepInEx.Logging;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;
using BoscaliSummer.Features.Weather.Runtime;

namespace DawnVisualPack
{
    // The host owns the physical wind. Clients consume the stock network values.
    internal static class MissionWind
    {
        static Action<LevelInfo,float> updateHeading;
        static Action<LevelInfo> updateVelocity;
        static AccessTools.FieldRef<LevelInfo,WindZone> zone;
        static ManualLogSource log;
        static LevelInfo loaded;
        static MissionEnvironment environment;
        internal static WeatherManager Live;
        internal static volatile float Response=.5f;

        internal static void Install(Harmony hooks,ManualLogSource logger)
        {
            log=logger;
            updateHeading=AccessTools.MethodDelegate<Action<LevelInfo,float>>(
                AccessTools.Method(typeof(LevelInfo),"UpdateWindHeading"));
            updateVelocity=AccessTools.MethodDelegate<Action<LevelInfo>>(
                AccessTools.Method(typeof(LevelInfo),"UpdateWindVelocity"));
            zone=AccessTools.FieldRefAccess<LevelInfo,WindZone>("windZone");
            HarmonyMethod Hook(string name)=>new HarmonyMethod(typeof(MissionWind),name);
            hooks.Patch(AccessTools.Method(typeof(LevelInfo),"LoadEnvironment"),postfix:Hook(nameof(Loaded)));
            hooks.Patch(AccessTools.Method(typeof(WeatherManager),"CaptureBaseline"),prefix:Hook(nameof(Capture)));
            hooks.Patch(AccessTools.Method(typeof(WeatherManager),"UpdateNativeTargets"),postfix:Hook(nameof(Targets)));
            hooks.Patch(AccessTools.Method(typeof(WeatherManager),"WriteNative"),prefix:Hook(nameof(Write)));
            hooks.Patch(AccessTools.Method(typeof(WeatherManager),"RestoreNativeWeather"),prefix:Hook(nameof(Restore)));
        }

        internal static void Clear()
        {
            loaded=null;
            environment=null;
            Live=null;
            WeatherRounds.Settings=null;
            Response=.5f;
            log=null;
        }

        static void Loaded(LevelInfo __instance,MissionEnvironment __0)
        {
            loaded=__instance;
            environment=__0;
            if (__instance==LevelInfo.i && Unity6Weather.Ready(WeatherManager.Live)) Configure(__0);
        }

        static void Capture(LevelInfo __0)
        {
            Configure(loaded==__0 ? environment : MissionManager.CurrentMission?.environment);
        }

        static void Configure(MissionEnvironment env)
        {
            if (env==null) { WeatherRounds.Settings=null; return; }
            var settings=new WeatherRounds.Mission(env.cloudRandom,env.weatherIntensity,
                env.cloudAltitude,env.windSpeed,env.windTurbulence);
            WeatherRounds.Settings=settings;
            log?.LogInfo($"Mission conditions {settings.Slot+1}/5, cloud random {env.cloudRandom:P0}, " +
                (settings.BaseSeconds==0 ? "fixed" : $"base {settings.BaseSeconds}s + 0..180s") +
                $", wind {env.windSpeed:F1} m/s, heading {env.windHeading:F0}, direction random {env.windRandom:P0}.");
        }

        // The default response reaches 21 m/s in a fully developed storm.
        // A stronger mission wind is preserved. Zero response keeps mission speed.
        internal static float Speed(float baseline,float strength,float rain,float storm,float response)
        {
            float target=5*strength+7*rain+9*storm;
            return baseline+Math.Max(0,target-baseline)*Math.Clamp(2*response,0f,2f);
        }

        static void Targets(WeatherManager __instance)
        {
            var m=__instance;
            if (!Unity6Weather.Ready(m) || !m.CanCommand) return;
            Response=m.Settings.WindVariability.Value;
            var key=m.Field.Key;
            var setup=WeatherRounds.Settings;
            float baseline=setup?.Speed ?? m.baselineWindVelocity.magnitude;
            float speed;
            if (WeatherRounds.Applies(key))
            {
                var round=new WeatherRounds(key,m.Field.Time);
                speed=setup==null ? Math.Max(baseline,round.WindSpeed) : round.WindSpeed;
                m.targetConditions=round.NativeConditions;
                m.targetCloudHeight=round.Base;
                m.targetTurbulence=Math.Max(setup?.Turbulence ?? m.baselineWindTurbulence,round.Turbulence)
                    *m.Settings.TurbulenceMultiplier.Value;
            }
            else
            {
                if (WeatherProfiles.Fixed(key))
                {
                    m.targetConditions=WeatherProfiles.NativePin(key.SkyPin);
                    if (key.SkyPin==WeatherProfiles.Overcast && setup!=null)
                        m.targetCloudHeight=setup.Height+WeatherProfiles.OvercastLift;
                    // Keep the previously tested mission wind response independent of visual tuning.
                    float cover=key.SkyPin switch {
                        WeatherProfiles.Fair => .25f, WeatherProfiles.Moderate => .75f,
                        WeatherProfiles.Overcast => .90f, _ => WeatherProfiles.Coverage(key.SkyPin)
                    };
                    speed=Speed(baseline,cover,key.SkyPin==WeatherProfiles.Wet ? .5f : 0f,0,Response);
                    if (key.SkyPin==WeatherProfiles.Storm)
                    {
                        speed=Speed(baseline,1,1,1,Response);
                        m.targetTurbulence=Math.Max(m.targetTurbulence,.37f*m.Settings.TurbulenceMultiplier.Value);
                    }
                }
                else
                {
                    var point=m.Field.Regional();
                    speed=Speed(baseline,point.SkyCover,Math.Clamp(point.RainRate/20f,0,1),point.Convective,Response);
                }
            }
            // Ease only the magnitude. LevelInfo rotates both vectors together.
            var axis=m.currentWind.sqrMagnitude>.0001f ? m.currentWind.normalized : Vector3.forward;
            m.targetWind=axis*speed;
        }

        static bool Write(WeatherManager __instance,LevelInfo __0,bool __1,bool __2)
        {
            var m=__instance;
            if (!Unity6Weather.Ready(m)) return true;
            if (m.CanCommand)
            {
                __0.Networkconditions=Math.Clamp(m.currentConditions,0,1);
                __0.NetworkcloudHeight=m.currentCloudHeight;
                __0.NetworkwindSpeed=m.currentWind.magnitude;
                updateVelocity(__0);
                __0.SetWindTurbulence(m.currentTurbulence);
            }
            else
            {
                // GetWind(position) samples the zone's forward/right axes in
                // addition to the replicated velocity. Don't write client SyncVars.
                var local=zone(__0);
                if (local)
                {
                    var v=__0.windVelocity;
                    if (v.sqrMagnitude>.0001f) local.transform.forward=v;
                    local.windMain=__0.windSpeed;
                    local.windPulseMagnitude=__0.windTurbulence;
                }
            }
            m.currentWind=__0.windVelocity;
            m.currentTurbulence=__0.windTurbulence;
            Live=m;
            if (__2)
            {
                m.lastSkyboxUpdateTime=Time.unscaledTime;
                try { __0.UpdateSkybox(__1); }
                catch (Exception e) { log?.LogDebug(e.Message); }
            }
            return false;
        }

        static void Restore(WeatherManager __instance)
        {
            Live=null;
            var level=LevelInfo.i;
            if (!level || !__instance.IsCaptured || !__instance.CanCommand) return;
            var wind=__instance.baselineWindVelocity;
            level.NetworkwindSpeed=wind.magnitude;
            updateHeading(level,wind.sqrMagnitude>.0001f ? Mathf.Atan2(wind.x,wind.z)*Mathf.Rad2Deg : level.GetWindHeading());
            level.SetWindTurbulence(__instance.baselineWindTurbulence);
        }
    }
}

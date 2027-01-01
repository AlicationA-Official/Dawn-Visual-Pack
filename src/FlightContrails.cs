using System;
using System.Collections.Generic;
using BepInEx.Logging;
using BoscaliSummer.Core.Fx;
using BoscaliSummer.Core.Game;
using BoscaliSummer.Features.Weather.Runtime;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace DawnVisualPack
{
    // One cloud of independent puffs per simulation origin. A turn, despawn or
    // motor cutoff cannot pull the old cloud along with the vehicle.
    internal sealed class FlightContrails
    {
        sealed class Source
        {
            public JetNozzle Nozzle;
            public Transform Exit;
            public Vector3 Last;
            public float Remainder;
            public bool Started;
        }

        sealed class Track
        {
            public Unit Unit;
            public Missile Missile;
            public readonly List<Source> Sources = new List<Source>();
            public readonly List<(ParticleSystem system, ParticleSystemRenderer renderer, bool owned)> Stock = new();
            public bool Seen, Hidden;
            public float Temperature, Moisture;

            public void HideStock(bool hide)
            {
                if (Hidden == hide) return;
                Hidden = hide;
                for (int i = 0; i < Stock.Count; ++i)
                {
                    var (system,r,owned) = Stock[i];
                    // Another effect may have hidden this renderer since discovery.
                    if (!r || (hide ? r.forceRenderingOff : !owned)) continue;
                    r.forceRenderingOff = hide;
                    NativePerformance.Own(system,r,hide);
                    Stock[i] = (system,r,hide);
                }
            }
        }

        readonly ManualLogSource log;
        readonly List<Track> tracks = new List<Track>(40);
        readonly Dictionary<Unit,Track> byUnit = new(40);
        readonly List<JetNozzle> nozzles = new();
        readonly List<VaporEffect> effects = new();
        AccessTools.FieldRef<VaporEffect,VaporEmitter[]> emitters;
        AccessTools.FieldRef<VaporEmitter,bool> contrail;
        AccessTools.FieldRef<JetNozzle,Transform> thrust;
        ParticleSystem cloud;
        Transform origin;
        float scan, pressure;
        bool failed;
        internal int Emitters { get; private set; }
        internal FlightContrails(ManualLogSource log) { this.log = log; }

        static float Ramp(float v)
        {
            v = Math.Clamp(v,0f,1f);
            return v*v*(3f-2f*v);
        }

        // WeatherPoint reports surface conditions. Approximate temperature aloft
        // and use dewpoint spread as a moisture proxy, not a measured ice RH.
        internal static float Density(float height, float speed, float surface, float moisture, bool missile)
        {
            if (!float.IsFinite(height) || !float.IsFinite(speed) ||
                !float.IsFinite(surface) || !float.IsFinite(moisture)) return 0;
            moisture = Math.Clamp(moisture,0f,1f);
            float cold = .0065f*Math.Min(height,11000f) - surface;
            float formation = Ramp((cold-38f+12f*moisture)/11f);
            float speedGate = missile ? Ramp((speed-140f)/110f) : Ramp((speed-75f)/65f);
            return formation*speedGate*Ramp((height-6600f)/1600f)*Ramp((19000f-height)/3600f)
                *(.44f+.56f*moisture);
        }

        void Discover(Unit unit, Missile missile, Vector3 eye)
        {
            if (!unit || unit.disabled || !unit.isActiveAndEnabled || (missile && !missile.EngineOn())) return;
            Vector3 p = unit.transform.position;
            float h = p.y - Datum.LocalSeaY;
            if (h < 6000f || h > 20000f || (p-eye).sqrMagnitude > 40000f*40000f) return;
            if (!byUnit.TryGetValue(unit, out Track t))
            {
                if (tracks.Count >= 40) return;
                t = new Track { Unit = unit, Missile = missile };
                if (missile) t.Sources.Add(new Source());
                else
                {
                    thrust ??= AccessTools.FieldRefAccess<JetNozzle,Transform>("thrustTransform");
                    unit.GetComponentsInChildren(true, nozzles);
                    foreach (var nozzle in nozzles)
                        t.Sources.Add(new Source { Nozzle = nozzle, Exit = thrust(nozzle) });
                    nozzles.Clear();
                    if (t.Sources.Count > 0) FindStock(t);
                }
                tracks.Add(t);
                byUnit.Add(unit,t);
            }
            t.Seen = true;
            if (t.Sources.Count == 0) return;
            var weather = WeatherManager.Live;
            if (weather != null && weather.IsEnabled && weather.Field != null)
            {
                var w = weather.Field.Sample(p.x,p.z);
                t.Temperature = w.Temperature;
                t.Moisture = Mathf.Clamp01(1f-(w.Temperature-w.Dewpoint)/15f);
            }
            else { t.Temperature = 15f; t.Moisture = .4f; }
        }

        void FindStock(Track t)
        {
            emitters ??= AccessTools.FieldRefAccess<VaporEffect,VaporEmitter[]>("emitters");
            contrail ??= AccessTools.FieldRefAccess<VaporEmitter,bool>("contrail");
            t.Unit.GetComponentsInChildren(true, effects);
            foreach (var fx in effects)
            {
                var list = emitters(fx);
                if (list == null) continue;
                foreach (var e in list)
                {
                    if (e == null || !e.particles || !contrail(e)) continue;
                    string name = e.particles.name;
                    if (name.StartsWith("wingtipvortex", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("vaporCone", StringComparison.OrdinalIgnoreCase)) continue;
                    var r = e.particles.GetComponent<ParticleSystemRenderer>();
                    if (r && !r.forceRenderingOff) t.Stock.Add((e.particles,r,false));
                }
            }
            effects.Clear();
        }

        void Refresh(Vector3 eye)
        {
            foreach (var t in tracks) t.Seen = false;
            foreach (var plane in UnitRegistry.allAircraft) Discover(plane,null,eye);
            foreach (var unit in UnitRegistry.allUnits)
                if (unit is Missile m) Discover(m,m,eye);
            for (int i = tracks.Count-1; i >= 0; i--)
                if (!tracks[i].Seen)
                {
                    tracks[i].HideStock(false);
                    byUnit.Remove(tracks[i].Unit);
                    tracks.RemoveAt(i);
                }
        }

        void Create()
        {
            var go = new GameObject("Dawn Ice Trails") { hideFlags = HideFlags.HideAndDontSave };
            cloud = go.AddComponent<ParticleSystem>();
            cloud.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = cloud.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.Custom;
            main.customSimulationSpace = origin;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.maxParticles = 32000;
            main.startSpeed = 0f;
            var emission = cloud.emission;
            emission.enabled = false;
            var shape = cloud.shape;
            shape.enabled = false;
            var growth = cloud.sizeOverLifetime;
            growth.enabled = true;
            growth.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f,1f), new Keyframe(.18f,1.75f), new Keyframe(1f,4.6f)));
            var fade = cloud.colorOverLifetime;
            fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white,0), new GradientColorKey(Color.white,1) },
                new[] { new GradientAlphaKey(0,0), new GradientAlphaKey(1,.009f),
                    new GradientAlphaKey(.48f,.31f), new GradientAlphaKey(0,1) });
            fade.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = SmokeFx.Puff;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            cloud.Play();
        }

        internal static int Steps(float distance, float pitch, float speed, float dt)
        {
            if (!float.IsFinite(distance) || distance > 12f + speed*dt*2f || distance > 64f*pitch) return -1;
            return (int)(distance/pitch);
        }

        void Trace(Source s, Vector3 p, float speed, float density, float light, bool missile, float scale)
        {
            Vector3 end = origin.InverseTransformPoint(p);
            float pitch = (missile ? 2.6f : 3.8f)*scale;
            Vector3 delta = end-s.Last;
            float distance = delta.magnitude;
            int count = s.Started ? Steps(distance+s.Remainder,pitch,speed,Time.deltaTime) : -1;
            s.Last = end;
            s.Started = true;
            if (count < 0) { s.Remainder = 0; return; }
            if (count == 0) { s.Remainder += distance; return; }
            if (!cloud) Create();
            var level = LevelInfo.i;
            Vector3 drift = level ? origin.InverseTransformDirection(level.GetWind(p.ToGlobalPosition())) : Vector3.zero;
            float age = (missile ? 4f+6f*density : 9f+19f*density)*(1f-.80f*pressure);
            float brightness = light*.98f;
            var puff = new ParticleSystem.EmitParams {
                applyShapeToPosition = false,
                startColor = new Color(brightness,brightness,light,(missile ? .49f : .64f)*density/scale)
            };
            s.Remainder += distance - count*pitch;
            Vector3 direction = delta.normalized;
            for (int i=count-1; i>=0; i--)
            {
                // Short formation gap, gently varying width and crosswind shear.
                Vector3 pos = end - direction*(s.Remainder + pitch*i + (missile ? 13f : 7f));
                float wave = Mathf.Sin(.057f*pos.x + .073f*pos.z + .039f*pos.y);
                puff.position = pos;
                puff.velocity = drift + new Vector3(.19f*wave,.09f*wave,-.13f*wave);
                puff.startSize = pitch*(2.25f+.21f*wave);
                puff.startLifetime = age*(1f+.07f*wave);
                puff.rotation = wave*155f;
                cloud.Emit(puff,1);
            }
        }

        void Step(Track t, Vector3 eye, float light)
        {
            var u = t.Unit;
            bool missile = t.Missile;
            bool active = u && !u.disabled && u.isActiveAndEnabled && u.rb && (!missile || t.Missile.EngineOn());
            float speed = active ? u.rb.linearVelocity.magnitude : 0f;
            float density = active ? Density(u.transform.position.y-Datum.LocalSeaY,
                speed,t.Temperature,t.Moisture,missile) : 0f;
            // Distant plumes can use wider, more transparent samples.
            float scale = active ? 1f + 2f*Ramp(((u.transform.position-eye).magnitude-2500f)/14500f) : 1f;
            bool replacing = false;
            foreach (var s in t.Sources)
            {
                var jet = s.Nozzle;
                if (density < .01f || (!missile && (!jet || !jet.isActiveAndEnabled || jet.rpmRatio <= .2f)))
                {
                    s.Started = false;
                    continue;
                }
                var tip = missile ? u.transform : s.Exit ? s.Exit : jet.transform;
                Trace(s,tip.position,speed,density,light,missile,scale);
                Emitters++;
                replacing = cloud;
            }
            t.HideStock(replacing);
        }

        internal void Tick(Vector3 eye, bool enabled, float light)
        {
            if (failed) return;
            try
            {
                if (origin != Datum.origin) Reset();
                if (!enabled || !Datum.origin || UnitRegistry.allAircraft == null || UnitRegistry.allUnits == null)
                {
                    Reset();
                    return;
                }
                origin = Datum.origin;
                if (Time.deltaTime <= 0) return;
                scan -= Time.deltaTime;
                if (scan <= 0) { Refresh(eye); scan = .25f; }
                Emitters = 0;
                if (tracks.Count == 0) return;
                if (!SmokeFx.Puff) { Reset(); return; }
                pressure = cloud ? Ramp((cloud.particleCount-14000f)/14000f) : 0f;
                foreach (var t in tracks) Step(t,eye,light);
            }
            catch (Exception e)
            {
                failed = true;
                Reset();
                log?.LogWarning("航迹云已回退到原版。" + e);
            }
        }

        internal void Reset()
        {
            foreach (var t in tracks) t.HideStock(false);
            tracks.Clear();
            byUnit.Clear();
            effects.Clear();
            nozzles.Clear();
            if (cloud) Object.Destroy(cloud.gameObject);
            cloud = null;
            origin = null;
            scan = 0;
            Emitters = 0;
        }
    }
}

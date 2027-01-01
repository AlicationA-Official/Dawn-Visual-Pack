using System;
using BoscaliSummer.Features.Weather.Runtime;
using UnityEngine;

namespace DawnVisualPack
{
    internal sealed partial class OceanLighting
    {
        readonly int anchorId = Shader.PropertyToID("_OceanAnchor");
        readonly int normalId = Shader.PropertyToID("_RippleNormal");
        readonly int crestId = Shader.PropertyToID("_StreakTex"), crestUV = Shader.PropertyToID("_StreakUV");
        readonly int layerA = Shader.PropertyToID("_RippleA"), layerB = Shader.PropertyToID("_RippleB"),
            layerC = Shader.PropertyToID("_RippleC");
        OceanFft field;
        OceanWind windHistory;
        readonly Vector4[] shelter = new Vector4[8];
        readonly int shelterId = Shader.PropertyToID("_OceanCalm");
        Texture2D fieldTexture, crestTexture;
        Texture originalNormal, originalCrests;
        float nextField, publishedTile;
        bool fieldFailed;

        float storm;
        float Boost => storm * (config.OceanStormGain.Value - 1f);

        internal static float StormTarget(float rainRate, float convection)
        {
            // Use the surface forecast, independent of whether the camera
            // is above the rain layer. Stratiform rain has no convective boost.
            float wet = OceanSky.Unit((rainRate - 7f)/7f);
            float cells = OceanSky.Unit((convection - .2f)/.65f);
            return wet*wet*(3f-2f*wet) * cells*cells*(3f-2f*cells);
        }

        internal static float AdvanceStorm(float value,float target,float dt)
        {
            float tau = target > value ? 4f : 10f;
            return value + (target-value)*(1f-MathF.Exp(-Math.Clamp(dt,0f,.25f)/tau));
        }

        void UpdateStorm()
        {
            var manager = WeatherManager.Live;
            float target = 0;
            if (manager != null)
            {
                var key = manager.LiveKey;
                var p = manager.LocalWeather;
                target = manager.IsManualOverride && WeatherProfiles.Fixed(key) && key.SkyPin == WeatherProfiles.Storm
                    ? 1f : StormTarget(p.RainRate,p.Convective);
            }
            var level=LevelInfo.i;
            target *= level ? OceanSky.Unit((level.windSpeed-5f)/14f) : 0f;
            float previous = storm;
            storm = AdvanceStorm(storm,target,Time.deltaTime);
            if (previous < .9f && storm >= .9f && Boost > 0f)
                log.LogInfo($"雷暴海浪已起浪，当前 FFT 浪幅 {1f+Boost:F2} 倍，设定上限 {config.OceanStormGain.Value:F2} 倍。");
        }

        internal static float WaveGain(float speed,float fine,float boost) =>
            (.18f + .83f * OceanSky.Unit((speed-3f)/16f)) *
            (.72f + .52f * OceanSky.Unit(fine)) * (1f+boost);

        float FieldGain(float speed) => WaveGain(speed,config.OceanRipples.Value,Boost);

        // Upload uses this argument exclusively to lower the flat underlay.
        // Include the extra FFT troughs so that they aren't filled in by it.
        static void ReserveTrough(ref float __1, float ___seaWind)
        {
            if (Enhanced && active.fieldTexture != null && active.config.OceanFftEnabled.Value)
                __1 += 2f * active.FieldGain(___seaWind);
        }

        // The material projects UVs relative to a moving 2048 m anchor.
        // Supply the fractional phase of the absolute origin for each cascade.
        internal static Vector4 Layer(float x, float z, float cos, float sin, float tile, float weight)
        {
            double u = ((double)x*cos + (double)z*sin)/tile;
            double v = ((double)z*cos - (double)x*sin)/tile;
            return new Vector4((float)(u-Math.Floor(u)), (float)(v-Math.Floor(v)),1f/tile,weight);
        }

        // Keep the protected hull radius and widen only the outer smoothstep.
        internal static float OuterRadius(float inner, float outer, float storm) =>
            outer + Math.Clamp((outer-inner)*(.35f+.45f*storm),0f,80f);

        void SoftenShelter(Vector4[] zones)
        {
            bool changed = false;
            for (int i=0; i<shelter.Length; i++)
            {
                var z = zones[i];
                if (z.w > .5f)
                {
                    z.w = OuterRadius(z.z,z.w,storm);
                    changed = true;
                }
                shelter[i] = z;
            }
            if (changed) water.SetVectorArray(shelterId,shelter);
        }

        internal static Vector4 CrestLayer(Vector4 heightLayer) =>
            new Vector4(heightLayer.x/OceanFft.StreakStretch,heightLayer.y,heightLayer.z,0f);

        static Texture2D WaveTexture(int width, TextureFormat format, string name) =>
            new Texture2D(width,OceanFft.Size,format,true,true) {
                name = name, hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear
            };

        void ApplyField(LevelInfo level, float speed, float altitude)
        {
            if (fieldFailed || !config.OceanFftEnabled.Value) { DropField(); return; }
            try
            {
                var wind = water.GetVector(windId);
                if (field == null)
                {
                    if (!water.HasProperty(normalId)) throw new InvalidOperationException("_RippleNormal");
                    if (!water.HasProperty(crestId)) throw new InvalidOperationException("_StreakTex");
                    originalNormal = water.GetTexture(normalId);
                    originalCrests = water.GetTexture(crestId);
                    field = new OceanFft();
                    windHistory = new OceanWind();
                }
                var velocity = level.windVelocity;
                windHistory.Advance(velocity.x,velocity.z,level.windTurbulence,storm,Time.deltaTime);
                if (field.Ready)
                {
                    field.CheckResult();
                    bool first = fieldTexture == null;
                    if (first)
                    {
                        fieldTexture = WaveTexture(OceanFft.Size,TextureFormat.RGBA32,"Dawn FFT waves");
                        crestTexture = WaveTexture(OceanFft.CrestWidth,TextureFormat.R8,"Dawn FFT crests");
                    }
                    fieldTexture.SetPixelData(field.Pixels,0);
                    crestTexture.SetPixelData(field.Crests,0);
                    fieldTexture.Apply(true,false);
                    crestTexture.Apply(true,false);
                    water.SetTexture(normalId,fieldTexture);
                    water.SetTexture(crestId,crestTexture);
                    publishedTile = field.Tile;
                    field.Published();
                    if (first) log.LogInfo("第三版 FFT 海浪已提交高度、法线与浪峰白沫，已启用条纹坐标修正。");
                }
                float now = Time.time;
                float period = 256f * (.725f + .5f * OceanSky.Unit(config.OceanScale.Value));
                if (now >= nextField && field.Request(now,windHistory.X,windHistory.Z,period,speed,windHistory.Gust))
                {
                    float interval = (1f + 2f*OceanSky.Unit((altitude-1500f)/4500f))/30f;
                    nextField = (nextField + interval <= now ? now : nextField) + interval;
                }
                if (fieldTexture == null) return;
                var anchor = water.GetVector(anchorId);
                float gain = FieldGain(speed);
                // Wind direction enters the spectrum. Keep texture axes fixed
                // in world space so weather changes cannot rotate the whole sea.
                float fine = OceanSky.Unit(config.OceanRipples.Value);
                wind.x=1; wind.y=0;
                // Limit subpixel glints without limiting the height channel.
                float high = AerialFade(altitude);
                wind.z=Math.Min(gain,3.5f-.85f*high);
                anchor.z=gain;
                anchor.w=OceanFft.Size/publishedTile;
                var primary=Layer(anchor.x,anchor.y,1,0,publishedTile,1);
                water.SetVector(layerA,primary);
                // Replace the independent wind drift on every Upload, including
                // frames between worker updates and 2048 m anchor shifts.
                water.SetVector(crestUV,CrestLayer(primary));
                float detail=fine*(.60f+.50f*windHistory.Gust)*(1f-.55f*high)/Math.Max(1f,MathF.Sqrt(gain));
                water.SetVector(layerB,Layer(anchor.x,anchor.y,.7648422f,-.6442177f,publishedTile/3.71f,.86f*detail));
                water.SetVector(layerC,Layer(anchor.x,anchor.y,.8775826f,.4794255f,publishedTile/11.3f,.50f*detail));
                water.SetVector(windId,wind);
                water.SetVector(anchorId,anchor);
            }
            catch (Exception e)
            {
                fieldFailed=true;
                DropField();
                log.LogWarning("FFT 海浪已回退至第二版海面。" + e);
            }
        }
        void DropField()
        {
            var texture=fieldTexture;
            var crests=crestTexture;
            field=null;
            windHistory=null;
            fieldTexture=null;
            crestTexture=null;
            nextField=0;
            storm=0;
            try
            {
                if (crests != null && water != null && water.GetTexture(crestId)==crests)
                    water.SetTexture(crestId,originalCrests);
                if (texture != null && water != null && water.GetTexture(normalId)==texture)
                {
                    var anchor=water.GetVector(anchorId);
                    anchor.z=anchor.w=0;
                    water.SetVector(anchorId,anchor);
                    water.SetTexture(normalId,originalNormal);
                }
            }
            catch (Exception e) { log.LogWarning("恢复海面贴图失败。" + e.Message); }
            finally
            {
                originalNormal=null;
                originalCrests=null;
                if (texture!=null) UnityEngine.Object.Destroy(texture);
                if (crests!=null) UnityEngine.Object.Destroy(crests);
            }
        }
    }
}

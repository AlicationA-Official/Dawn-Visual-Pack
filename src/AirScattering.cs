using System;
using UnityEngine;

namespace DawnVisualPack
{
    // Approximate the direct beam and the sky's two scattering lobes on the CPU.
    // The game's sky shader and distance fog still handle the view ray per pixel.
    internal readonly struct AirScattering
    {
        internal readonly float SkyGain, FogGain, SkyAmbient, SolarGain, ShaftGain, DiscCompression;
        internal readonly Color Horizon, Zenith, Sun, Cloud;

        static float Unit(float v) => float.IsFinite(v) ? Math.Clamp(v, 0f, 1f) : 0;
        static float Ease(float v) { v = Unit(v); return v*v*(3f - 2f*v); }
        static float Exp(float depth) => MathF.Exp(-Math.Max(0f, depth));

        // RGB optical depths of an 8 km molecular column. Aerosol scale
        // height is 1.2 km. The curved horizon limits the grazing air mass.
        internal AirScattering(float altitude, float sunY, float cover, float rain, float fog,
            float visibility, float skyStrength, float distanceStrength)
        {
            float h = float.IsFinite(altitude) ? Math.Clamp(altitude, 0, 60000) : 0;
            float mu = float.IsFinite(sunY) ? Math.Clamp(sunY, -1, 1) : -1;
            float day = Ease((mu + .11f) / .21f);
            float sky = Unit(skyStrength) * day;
            float mist = Unit(.25f * Unit(cover) + .55f * Unit(rain) + .85f * Unit(fog));
            float ray = Exp(h / 8000f), aerosol = Exp(h / 1200f);
            float airMass = 1f / MathF.Sqrt(.004f + Math.Max(0f, mu) * Math.Max(0f, mu));
            float mie = (.035f + .21f * mist) * aerosol;
            float forward = .76f;
            float cosine = MathF.Sqrt(Math.Max(0f, 1f - mu * mu));
            float phaseR = .75f * (1f + cosine*cosine);
            float phaseM = (1f - forward*forward) /
                MathF.Pow(1f + forward*forward - 2f*forward*cosine, 1.5f);
            float warm = (1f - Ease(mu / .42f)) * (1f - .75f * mist);
            Color beam = new Color(Exp(.046f * ray * airMass), Exp(.108f * ray * airMass),
                Exp(.265f * ray * airMass));
            float haze = Unit(mie * (1f + .12f * phaseM) / (.13f * phaseR * ray + .005f));
            float blue = sky * (1f - haze) * (1f - warm);
            float dusk = sky * warm;
            float sunset = dusk * Ease((mu+.06f)/.12f) * (1f-Ease(h/12000f));
            float storm = sky * Ease((Unit(rain)-.4f)/.5f) * Unit(cover) * (1f-Ease(h/9000f));
            Sun = new Color(1f, 1f - dusk * .42f * (beam.r - beam.g),
                1f - dusk * .60f * (beam.r - beam.b));
            Horizon = new Color(1f - .09f*blue + .16f*dusk + .11f*sunset - .045f*storm,
                1f - .045f*dusk - .035f*sunset + .018f*storm,
                1f + .11f*blue - .25f*dusk - .09f*sunset + .115f*storm);
            Zenith = new Color(1f - .22f*blue, 1f - .07f*blue, 1f + .10f*blue - .09f*dusk);
            Cloud = new Color(1f - .04f*blue + .11f*dusk + .065f*sunset, 1f - .035f*dusk + .04f*storm,
                1f + .05f*blue - .17f*dusk - .06f*sunset + .115f*storm);
            // Keep the low-altitude look. The game's sky dome has its own
            // ambient fill, solar colour and scatter, independent of distance fog.
            float upper = (.72f*Ease((h-6000f)/15000f) + .28f*Ease((h-18000f)/18000f));
            float thin = upper * sky * (2f - sky);
            SkyGain = (1f + sky * (.12f*ray + .08f*haze - .32f*(1f-ray))) * (1f-.94f*thin);
            SkyAmbient = 1f - .83f*thin;
            SolarGain = 1f - .54f*thin;
            ShaftGain = (1f-thin)*(1f-thin);
            // The separate emissive sun mesh feeds bloom at up to 1e6.
            // Compress only its highlights, leaving enough HDR for a small corona.
            DiscCompression = Ease((h-6000f)/12500f) * Ease(sky/.75f);
            float local = Unit((42f - visibility) / 38f);
            // Only a small residual on top of the game's existing weather fog.
            // Keep sea fog dense near the deck, attenuate aerosols with altitude.
            FogGain = 1f + Unit(distanceStrength) * (.26f*local*aerosol + .10f*mist -
                .27f*(1f-aerosol) - .20f*(1f-ray) - (.08f+.085f*day*ray*(1f-mist))*(1f-local));
        }

        internal static Color Disc(Color c, float compression)
        {
            float peak = Math.Max(c.r, Math.Max(c.g,c.b));
            if (compression <= 0 || peak <= 24f || !float.IsFinite(peak)) return c;
            float gain = MathF.Pow(24f / peak, compression);
            return new Color(c.r*gain, c.g*gain, c.b*gain, c.a);
        }

        internal static Color Tint(Color c, Color scale) =>
            new Color(c.r * scale.r, c.g * scale.g, c.b * scale.b, c.a);
    }
}

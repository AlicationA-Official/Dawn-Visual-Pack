// The existing ocean pixel stage consumes this exact interpolator layout.
cbuffer Ocean : register(b0) {
    float4 mapSize : packoffset(c2);
    float4 origin : packoffset(c3);
    float4 waves[16] : packoffset(c4);
    float4 phase[16] : packoffset(c20);
    float4 anchor : packoffset(c36);
    float4 displacement : packoffset(c37);
    float4 wind : packoffset(c38);
    float4 ripple : packoffset(c41);
    float4 shore : packoffset(c47);
    float4 calm[8] : packoffset(c62);
};
cbuffer Draw : register(b1) { column_major float4x4 model : packoffset(c0); };
cbuffer Frame : register(b2) {
    column_major float4x4 view : packoffset(c9);
    column_major float4x4 vp : packoffset(c17);
};
Texture2D depthMap : register(t0);
Texture2D field : register(t1);
SamplerState depthSampler : register(s0);
SamplerState repeatSampler : register(s1);
struct Surface {
    float4 clip : SV_POSITION;
    float3 world : TEXCOORD0;
    float2 local : TEXCOORD1;
    float sheltered : TEXCOORD3;
    float4 terrain : TEXCOORD2;
};
Surface main(float4 p : POSITION) {
    Surface o;
    float2 globalXZ = p.xz - origin.xy;
    float2 xz = globalXZ - anchor.xy;
    o.local = xz;
    o.terrain.xy = saturate(globalXZ / mapSize.xy + .5);
    float depth = depthMap.SampleLevel(depthSampler, o.terrain.xy, 0).r;
    o.terrain.z = depth;
    float shelter = 1;
    [unroll] for (int j = 0; j < 8; ++j)
        if (calm[j].w > .5)
            shelter *= smoothstep(calm[j].z, calm[j].w, distance(xz, calm[j].xy));
    o.sheltered = shelter;
    float d = length(p.xz);
    float openSea = 1 - smoothstep(shore.x, shore.y, depth);
    float attenuation = shelter * openSea
        * (1 - smoothstep(displacement.x, displacement.y, d));
    // Stock Upload restores .35 when enhanced lighting is off. Its pixel stage
    // uses the depth interpolator for seabed colour, breaker bands and opacity.
    [branch] if (shore.w > .40) {
        float visible = saturate((1 - shore.w) / .53) * (1 - smoothstep(1200, 4200, d));
        float filtered = depth;
        [branch] if (visible > 0 && depth > .08) {
            float2 r = 12 / mapSize.xy;
            float2 uv = o.terrain.xy;
            float neighbours = depthMap.SampleLevel(depthSampler, saturate(uv + r), 0).r
                             + depthMap.SampleLevel(depthSampler, saturate(uv - r), 0).r
                             + depthMap.SampleLevel(depthSampler, saturate(uv + float2(r.x,-r.y)), 0).r
                             + depthMap.SampleLevel(depthSampler, saturate(uv - float2(r.x,-r.y)), 0).r;
            filtered = lerp(depth, neighbours * .25, .65 * smoothstep(.08, .40, depth));
        }
        // Compress the palest part of the ramp, then fade to deep water.
        o.terrain.z = visible * filtered * (1 - .08 * smoothstep(.55, 1, filtered));
        // Preserve the original shoreline attenuation of pixel wave slopes.
        float colourSea = 1 - smoothstep(shore.x, shore.y, o.terrain.z);
        o.sheltered *= saturate(openSea / max(.0001, colourSea));
    }
    float4 world = mul(model,p);
    // Skip only displacement. Pixel shading still needs all interpolators.
    [branch] if (attenuation > 0) {
        float spacing = 4 + .016 * d;
        float3 delta = 0;
        [unroll] for (int i = 0; i < 16; ++i) {
            float4 w = waves[i];
            float h = w.w * saturate(phase[i].z / (4 * spacing) - 1);
            float s, c;
            sincos(dot(w.xy, xz) * w.z + phase[i].x, s, c);
            delta.y += h * s;
            delta.xz += h * phase[i].y * c * w.xy;
        }
        // Same projected coordinates as the primary normal layer. The blue
        // channel holds signed metres. Filter out wavelengths below mesh spacing.
        [branch] if (anchor.z > 0 && d < 2200) {
            float2 uv = float2(dot(xz, wind.xy), dot(xz, float2(-wind.y,wind.x))) * ripple.z + ripple.xy;
            float lod = max(0, log2(spacing * anchor.w));
            float height = (field.SampleLevel(repeatSampler, uv, lod).b * 255 - 128) / 64;
            delta.y += height * anchor.z * (1 - smoothstep(650, 2200, d));
            // Soft limit only the most extreme combinations. The underlay can
            // move down at most 10 metres, even on the storm preset.
            float excess = max(0, abs(delta.y) - 7);
            delta.y -= sign(delta.y) * excess * excess / (2 + excess);
        }
        world.xyz += delta * attenuation;
    }
    o.world = world.xyz;
    o.clip = mul(vp,world);
    o.terrain.w = -mul(view,world).z;
    return o;
}

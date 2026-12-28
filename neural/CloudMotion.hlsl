// DirectX top-left UVs. The bridge expects the original URP velocity convention.
// The destination is prefilled with URP motion. Never touch Unity's own texture.
Texture2D<float> depthNow : register(t0);
Texture2D<float2> urp : register(t1);
Texture2D<float4> cloud : register(t2);
Texture2D<float4> history : register(t3);
Texture2D<float> depthOld : register(t4);
RWTexture2D<float2> result : register(u0);
SamplerState bilinear : register(s0);
cbuffer Projection : register(b0) {
    row_major float4x4 rayFromClip;
    row_major float4x4 previousClip;
    float4 shiftBottom;   // camera travel less cloud travel, then layer base relative to eye
    float4 layer;         // thickness, maximum distance, input width, input height
    float4 jitter;        // current and previous-minus-current jitter in pixels
    float4 options;       // x = source supplies backward UV velocity instead of native cloud color
};

bool guarded(Texture2D<float> depth, int2 p) {
    // Reversed Z. Reject *all* geometry plus a one-pixel silhouette on the sky
    // side. Also check previous geometry to catch the strip uncovered by a roll.
    float z = 0;
    [unroll] for (int y=-1; y<=1; ++y)
    [unroll] for (int x=-1; x<=1; ++x)
        z=max(z,depth.Load(int3(p+int2(x,y),0)));
    return z>0;
}
bool inside(float2 uv) {
    float2 pad=1.5/layer.zw;
    return all(uv>pad) && all(uv<1-pad);
}
float difference(float4 a,float4 b) {
    float3 change=abs(a.rgb-b.rgb)/(0.25+abs(a.rgb)+abs(b.rgb));
    return abs(a.a-b.a)+0.30*dot(change,float3(.25,.60,.15));
}

[numthreads(8,8,1)]
void CloudMotion(uint3 groupPixel : SV_DispatchThreadID) {
    int2 p=groupPixel.xy;
    float2 size=layer.zw;
    if(any(p>=size) || depthNow[p]>0) return;
    float2 uv=(p+0.5)/size;
    float4 now=cloud.SampleLevel(bilinear,uv,0);
    if(!(now.a>.035) || !inside(uv) || guarded(depthNow,p)) return;
    float2 raw=urp[p]*float2(-1,1);
    float2 lookup=uv+jitter.zw/size;
    float2 velocity=0;
    float weight=smoothstep(.035,.48,now.a);
    if(options.x>0.5) {
        // Future renderer: RG = unjittered previous UV minus current UV,
        // B = confidence, A = opacity. This path needs no layer approximation.
        velocity=now.rg;
        weight*=saturate(now.b);
    } else {
        float2 ndc=(uv-jitter.xy/size)*float2(2,-2)+float2(-1,1);
        float3 ray=normalize(mul(float4(ndc,.5,1),rayFromClip).xyz);
        float y=abs(ray.y)<1e-5 ? (ray.y<0 ? -1e-5 : 1e-5) : ray.y;
        float2 hit=(shiftBottom.w+float2(0,layer.x))/y;
        float lo=max(0,min(hit.x,hit.y));
        float hi=min(layer.y,max(hit.x,hit.y));
        if(!(hi>lo+1)) return;

        // No single physical surface exists for a translucent layer. Smoothly
        // combine near/middle/far hypotheses by agreement with the last cloud raymarch.
        float2 sum=0;
        float total=0;
        float lowest=1;
        [unroll] for(int i=0;i<3;i++) {
            float f=i==0 ? .08 : (i==1 ? .36 : .75);
            float d=max(60,lerp(lo,hi,f));
            float4 projected=mul(float4(ray*d+shiftBottom.xyz,1),previousClip);
            if(projected.w<=0) continue;
            float2 v=projected.xy/projected.w*float2(.5,-.5)+.5-uv+jitter.xy/size;
            float2 prev=lookup+v;
            if(!inside(prev)) continue;
            float err=difference(now,history.SampleLevel(bilinear,prev,0));
            float w=exp2(-24*err)*(i==1 ? 1.5 : 1);
            total+=w;
            sum+=v*w;
            lowest=min(lowest,err);
        }
        if(total<=.002 || lowest>=.24) return;
        velocity=sum/total;
        // Reject a blended result that straddles two differently moving layers.
        float error=difference(now,history.SampleLevel(bilinear,lookup+velocity,0));
        weight*=1-smoothstep(.065,.23,error);
        if(inside(lookup+raw)) {
            float old=difference(now,history.SampleLevel(bilinear,lookup+raw,0));
            if(old+.025<error) return;
        }
    }
    if(!(weight>0) || !all(isfinite(velocity)) || any(abs(velocity)>.45)) return;
    float2 last=lookup+velocity;
    if(!inside(last) || guarded(depthOld,int2(last*size))) return;
    float2 corrected=lerp(raw,velocity,weight);
    if(!inside(lookup+corrected) || guarded(depthOld,int2((lookup+corrected)*size))) return;
    result[p]=corrected*float2(-1,1);
}

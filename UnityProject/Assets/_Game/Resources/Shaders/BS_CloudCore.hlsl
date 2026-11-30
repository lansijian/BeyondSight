// BeyondSight/CloudCore (own work, 2026-11-26): the light of a cloud, shared by BeyondSight/Cloud (the banks and the
// floor, opaque with alpha-to-coverage) and BeyondSight/Mist (thin veils, blended). The shaders own the properties
// and the render state; this file owns the arithmetic. Include it after URP's Core and Lighting.
//
// A cloud's light is modelled, not taken from a surface: the upward-facing part and the part toward the sun are lit,
// the rest is cool, a rim brightens where the cloud is thin against the sun, two layers of noise bend the normal
// into lobes, the silhouette fades and tears, and a share of the scene's fog is applied. Why: at the top of
// BS_Cloud.shader.

#ifndef BS_CLOUD_CORE_INCLUDED
#define BS_CLOUD_CORE_INCLUDED

TEXTURE2D(_NoiseTex);   SAMPLER(sampler_NoiseTex);

CBUFFER_START(UnityPerMaterial)
    half4 _ShadowColor, _MidColor, _LitColor, _RimColor;
    float _Rim, _Wrap, _Up, _Sun, _SunTint, _Bias, _BaseY, _TopY, _Height;
    float _NoiseScale, _Bump, _Breakup, _Edge, _Erode, _NoiseAlpha, _Opacity, _FogAmount, _Stretch;
CBUFFER_END

struct CloudAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
};

struct CloudVaryings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    half3  normalWS   : TEXCOORD1;
    half   fogFactor  : TEXCOORD2;
};

CloudVaryings vert(CloudAttributes input)
{
    CloudVaryings output;
    float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
    output.positionCS = TransformWorldToHClip(positionWS);
    output.positionWS = positionWS;
    output.normalWS = TransformObjectToWorldNormal(input.normalOS);
    output.fogFactor = ComputeFogFactor(output.positionCS.z);
    return output;
}

// The noise, laid on the cloud from above and from the side, mixed by how much the face looks up: a
// face seen edge-on by one projection is covered by the other.
float noiseAt(float3 p, float3 n, float scale)
{
    float2 flatUV = p.xz / scale;
    float2 sideUV = float2(p.x * 0.8 + p.z * 0.6, p.y * 0.8 - p.z * 0.3) / scale;
    return lerp(SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, sideUV).r, SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, flatUV).r, saturate(n.y));
}

half4 frag(CloudVaryings input) : SV_Target
{
    float3 n = normalize(input.normalWS);
    float3 toEye = _WorldSpaceCameraPos - input.positionWS;
    float dist = length(toEye);
    float3 v = toEye / max(dist, 1e-4);

    Light sun = GetMainLight();
    float3 l = normalize(sun.direction);
    half3 sunColour = sun.color.rgb * sun.distanceAttenuation;

    // Forms: two octaves of the noise bend the normal, so the surface breaks into lobes without geometry for
    // them: the large forms (R) and the rounded billow (B), which at this tile size are features of about
    // 8 m and 4 m. A finer layer was tried from the grain channel (Q54): at 40-80 m its features were
    // smaller than a pixel and the clouds turned into blue-white speckle (Evidence/Cloud03_Q54).
    // The slope of the noise over the scene: a tile is _NoiseScale metres wide and e of a tile is that far.
    // Streaks (Q156, 2026-11-28): _Stretch squeezes the noise's coordinates across the view's depth, so that the forms
    // run in long streaks away from the camera, as the clouds of REF01 do, instead of lying as round lumps. 1: none.
    float2 p = float2(input.positionWS.x, input.positionWS.z * _Stretch) / _NoiseScale;
    float4 forms = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, p);
    float4 forms2 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, p * 3.7 + 0.31);
    float e = 0.012;
    float dx = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, p + float2(e, 0.0)).r - forms.r;
    float dz = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, p + float2(0.0, e)).r - forms.r;
    float bx = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, p + float2(e, 0.0)).b - forms.b;
    float bz = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, p + float2(0.0, e)).b - forms.b;
    float3 bent = normalize(n + float3(-dx, 0.0, -dz) * (_Bump * 6.0) + float3(-bx, 0.0, -bz) * (_Bump * 2.4));

    float up = bent.y * 0.5 + 0.5;
    float wrap = saturate((dot(bent, l) + _Wrap) / (1.0 + _Wrap));
    float height = saturate((input.positionWS.y - _BaseY) / max(1.0, _TopY - _BaseY));
    float large = noiseAt(input.positionWS, bent, _NoiseScale);
    // max(), not saturate(): pow of a value a rounding error has made negative is NaN on D3D11 (the build
    // log warned about it), and one NaN would show as a black fleck.
    float light = _Bias + _Up * pow(max(up, 0.0), 1.3) + _Sun * wrap + _Height * height + _Breakup * (large - 0.5) * 2.0;

    half3 colour = lerp(_ShadowColor.rgb, _MidColor.rgb, smoothstep(0.0, 0.6, light));
    half3 litTop = lerp(_LitColor.rgb, _LitColor.rgb * sunColour * 0.62, _SunTint);
    colour = lerp(colour, litTop, smoothstep(0.55, 1.0, light));

    // The bright line of a cloud that is thin against the sun.
    float facing = saturate(dot(n, v));
    float towardSun = saturate(dot(-v, l) * 0.5 + 0.5);
    float rim = pow(1.0 - facing, 3.0) * towardSun * _Rim;
    colour += _RimColor.rgb * rim;

    // A cloud is thin at its silhouette: the cover falls off toward the edge and the grain tears it.
    // A flat sheet (the cloud floor) has no silhouette: an edge softness of 1 means none of this.
    float grain = forms2.g - 0.5;
    float cover = _Edge >= 0.999 ? 1.0 : smoothstep(0.0, _Edge, facing + grain * _Erode * 1.2);
    // Holes: where _NoiseAlpha is on (the mist), the large noise decides whether there is anything here at all.
    float holes = _NoiseAlpha <= 0.0 ? 1.0 : smoothstep(0.5 - 0.35 * _NoiseAlpha, 0.5 + 0.35 * _NoiseAlpha, large);
    half alpha = saturate(_Opacity * cover * holes);

    colour = MixFog(colour, input.fogFactor * _FogAmount);
    return half4(colour, alpha);
}

#endif // BS_CLOUD_CORE_INCLUDED

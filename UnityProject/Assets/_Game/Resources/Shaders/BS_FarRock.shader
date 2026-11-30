// BeyondSight/FarRock (own work, 2026-11-30): the rock of the far scenery - the skyline peaks, the side rocks, the
// spires beside the wings (Tools/blender/env_far.py).
//
// Why a shader of its own: the far rocks were URP/Lit surfaces of one flat blue-grey with no texture (BS_FarRock), and
// in the game frame they read as flat facets under the fog: no shelves, no layers, no light. What is wanted (REF01):
// believable masses with the rock in layers - the shelves lighter and dusty, the walls a cooler grey-blue, a darker
// line where one layer ends - and all of it farther and bluer than the stage.
// The light is the scene's own: the main light on the face (a little wrapped, rock is rough) and the sky's light from
// the spherical harmonics, then the scene's fog - the same terms URP/Lit gives a rough, non-metallic surface, without
// its specular and without the sun's shadows (the rocks stand 60-100 m out).
// The layers are not painted on. The masses are built in tiers (a wall, a shelf, a wall), so how much a face looks up
// says shelf or wall; the walls get a darker line every few metres of height, each layer between the lines its own
// tone, and a slow noise breaks the colour up over tens of metres. No texture: the noise is made here.
// Written in URP style with its Core and Lighting includes only; it is not in Always Included Shaders, and it is kept
// in a build because it lives in a Resources folder and the BS_FarRock material names it.
Shader "BeyondSight/FarRock"
{
    Properties
    {
        // The defaults are those of BS_FarRock in Tools/blender/material_table.json, which MaterialBuilder writes into
        // the material on every build. Change a default there.
        _RockColor ("Wall colour", Color) = (0.40, 0.46, 0.56, 1)
        _LedgeColor ("Shelf colour", Color) = (0.60, 0.57, 0.53, 1)
        _LineColor ("Line colour", Color) = (0.28, 0.32, 0.42, 1)
        _Ledge ("How flat a face must be to take the shelf colour", Range(0, 1)) = 0.6
        _LineMetres ("Metres of height between lines", Float) = 6
        _LineStrength ("Strength of the lines", Range(0, 1)) = 0.45
        _Breakup ("Colour breakup over tens of metres", Range(0, 1)) = 0.3
        _Wrap ("Light wrap", Range(0, 1)) = 0.25
        _FogAmount ("Share of the scene's fog", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }

        Pass
        {
            Name "FarRock"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _RockColor, _LedgeColor, _LineColor;
                float _Ledge, _LineMetres, _LineStrength, _Breakup, _Wrap, _FogAmount;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3  normalWS   : TEXCOORD1;
                half   fogFactor  : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.positionWS = positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            // A value noise with no texture behind it, and two octaves of it.
            float vnoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = hash21(i), b = hash21(i + float2(1.0, 0.0)), c = hash21(i + float2(0.0, 1.0)), d = hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float fbm2(float2 p)
            {
                return 0.65 * vnoise(p) + 0.35 * vnoise(p * 2.13 + 7.7);
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 n = normalize(input.normalWS);
                float3 p = input.positionWS;
                float up = saturate(n.y);
                // Shelf or wall: the shelves of the tiers look up, the walls do not.
                float ledge = smoothstep(_Ledge - 0.08, _Ledge + 0.08, up);
                // The lines are read at a height that wanders along the rock, so that they are not ruler-straight.
                float metres = max(_LineMetres, 0.5);
                float y = p.y + (fbm2(p.xz * 0.045) - 0.5) * metres * 0.9;
                float f = frac(y / metres);
                float lineOn = 1.0 - saturate(min(f, 1.0 - f) * 10.0);        // 1 on the line, 0 between the lines (`line` is a word of the language)
                float layer = hash21(floor(y / metres).xx * 1.7);              // one tone for each layer
                // A slow noise across the mass. On a wall it is read along the side (height in it), on a shelf from above.
                float2 q = lerp(float2(p.x * 0.8 + p.z * 0.6, p.y * 0.8 - p.z * 0.3), p.xz, up);
                float macro = fbm2(q * 0.018);
                float3 albedo = lerp(_RockColor.rgb, _LedgeColor.rgb, ledge);
                albedo = lerp(albedo, _LineColor.rgb, lineOn * _LineStrength * (1.0 - ledge * 0.6));
                albedo *= 1.0 + (layer - 0.5) * 0.18 * (1.0 - ledge);
                albedo *= 1.0 + (macro - 0.5) * _Breakup;
                // The light: the sun a little wrapped, and the sky.
                Light sun = GetMainLight();
                float ndl = dot(n, normalize(sun.direction));
                float lit = saturate((ndl + _Wrap) / (1.0 + _Wrap));
                half3 colour = albedo * (sun.color.rgb * lit + SampleSH(n));
                colour = MixFog(colour, input.fogFactor * _FogAmount);
                return half4(colour, 1.0);
            }
            ENDHLSL
        }
    }

    FallBack Off
}

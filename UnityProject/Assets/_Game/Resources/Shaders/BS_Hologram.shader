// BeyondSight/Hologram (own work, 2026-11-27): the ghost of a guard being dragged from its card onto a pad
// (BattleController.Drag.cs). The guard's own model with every surface drawn by this shader: nothing solid, only
// the model's edges against the eye (fresnel), a faint fill and scanlines running up it, so that the thing under
// it (the pad, the road, the enemies) stays readable. Its colour is the verdict of the placement: jade when it can
// be placed, amber when short of crystals, red over ground that takes nothing.
// Written in URP style with its Core include only; it is not in Always Included Shaders, and it is kept in a build
// because it lives in a Resources folder (found with Shader.Find).
Shader "BeyondSight/Hologram"
{
    Properties
    {
        _Color ("Colour", Color) = (0.45, 1.0, 0.8, 1.0)
        _Edge ("Edge power", Range(0.5, 8)) = 2.4
        _Fill ("Fill alpha", Range(0, 1)) = 0.16
        _Lines ("Scanlines per metre", Range(0, 30)) = 10
        _Depth ("Fade with distance", Range(0, 1)) = 0.25
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjectors"="True" }

        Pass
        {
            Name "Hologram"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Edge;
                float _Fill;
                float _Lines;
                float _Depth;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs n = GetVertexNormalInputs(input.normalOS);
                output.positionCS = p.positionCS;
                output.positionWS = p.positionWS;
                output.normalWS = n.normalWS;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 normal = normalize(input.normalWS);
                float3 view = normalize(GetWorldSpaceViewDir(input.positionWS));
                // The edge: where the surface turns away from the eye. pow() is never given a negative base.
                float rim = pow(1.0 - saturate(dot(normal, view)), _Edge);
                // Scanlines running up the model; the base of the sine is clipped before the power, never negative.
                float scan = 0.72 + 0.28 * sin(input.positionWS.y * _Lines * 6.28318 - _Time.y * 2.4);
                // A little fainter with distance, so that a ghost on the far wings does not shout over the near pads.
                float far = saturate(length(_WorldSpaceCameraPos - input.positionWS) / 120.0);
                float fade = 1.0 - far * _Depth;
                float alpha = saturate(_Fill + rim) * scan * _Color.a * fade;
                return half4(_Color.rgb * (0.70 + 0.90 * rim), alpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}

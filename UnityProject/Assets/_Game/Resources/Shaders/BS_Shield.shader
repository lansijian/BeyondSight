// BeyondSight/Shield (own work, 2026-11-30, the Polish Phase): the shield that 断界将's escorts hold round it
// (BattleController.Boss.cs). Until Q192 it was a sphere with the ghost material: a tinted ball that stood over
// the Boss and its four escorts, and from the battle camera they were a dark shape inside it
// (Evidence/Q192_steps, steps_b04-b11). This draws the skin of a bubble instead of a ball:
//   the far side of the skin (back faces) is what is seen round whatever stands inside - it is behind them and
//     the depth test keeps it there - so the rim is bright and nothing is laid over the models;
//   the near side (front faces) is clear where it is looked at straight and lights up only towards its edge;
//   the grid of the skin are taken on the sphere in its own frame (they do not swim when the camera kicks) and
//     drift up slowly; _Break pales them to white while the shield is let go.
// Written in URP style with its Core include only (as BS_Hologram); it is not in Always Included Shaders, and it is
// kept in a build because it lives in a Resources folder (found with Shader.Find). Light of its own: no fog.
Shader "BeyondSight/Shield"
{
    Properties
    {
        _Color ("Colour", Color) = (0.15, 0.9, 0.95, 1.0)
        _Edge ("Edge power", Range(0.5, 8)) = 2.2
        _Fill ("Fill of the near side", Range(0, 1)) = 0.03
        _Lines ("Lines of the skin", Range(0, 1)) = 0.30
        _Break ("Breaking: pales to white", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjectors"="True" }

        Pass
        {
            Name "Shield"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            ZWrite Off
            ZTest LEqual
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
                float _Break;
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
                float3 directionOS : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs n = GetVertexNormalInputs(input.normalOS);
                output.positionCS = p.positionCS;
                output.positionWS = p.positionWS;
                output.normalWS = n.normalWS;
                output.directionOS = normalize(input.positionOS.xyz);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 normal = normalize(input.normalWS);
                float3 view = normalize(GetWorldSpaceViewDir(input.positionWS));
                // Which side of the skin this is: the normals are not turned round for the far side, so a normal
                // that faces the eye is the near side. (Not SV_IsFrontFace: it is not in the shader model the
                // other shaders of the game are compiled for.)
                float facingSigned = dot(normal, view);
                bool front = facingSigned > 0.0;
                // Either side of the skin: facing is 1 where it is looked at straight and 0 where it turns away.
                float facing = saturate(abs(facingSigned));
                float rim = pow(1.0 - facing, _Edge);                 // never a negative base
                // The grid of the skin, in ten-degree cells. The grid from pole to pole thin out towards the top
                // (where they would all meet in one bright point); the rings drift up slowly.
                float3 d = normalize(input.directionOS);
                float lat = degrees(asin(clamp(d.y, -1.0, 1.0))) * 0.10 + _Time.y * 0.20;
                float lon = degrees(atan2(d.z, d.x)) * 0.10;
                float2 cell = abs(frac(float2(lon, lat)) - 0.5) * 2.0;    // 1 mid-cell, 0 on a line
                float lineLon = (1.0 - smoothstep(0.0, 0.14, cell.x)) * smoothstep(0.80, 0.95, 1.0 - abs(d.y));
                float lineLat = 1.0 - smoothstep(0.0, 0.14, cell.y);
                float grid = max(lineLon, lineLat);
                float3 tint = lerp(_Color.rgb, half3(1.0, 1.0, 1.0), _Break);
                // Far side: a body seen through where nothing stands in the dome, and the rim. Near side: nothing
                // over the middle, the edge lighting up.
                float a = front ? (_Fill + 0.50 * rim + _Lines * 0.10 * grid)
                                : (0.12 * (1.0 - rim) + 0.85 * rim + _Lines * 0.30 * grid);
                return half4(tint * (0.70 + 0.70 * rim), saturate(a * _Color.a));
            }
            ENDHLSL
        }
    }

    FallBack Off
}

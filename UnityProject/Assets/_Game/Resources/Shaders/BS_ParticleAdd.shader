// BeyondSight/ParticleAdd (own work, 2026-11-29, the Polish Phase): an additive particle strip for light of the
// weapons and the rift - flashes, sparks, glows, the cores of trails. Light adds to what is behind it instead of
// covering it, so a spark stays bright over pale stone and a glow over a dark tower, and where two meet both are
// brighter: the look of energy rather than of paint. _Gain lets a colour go past white (HDR), so that with the
// bloom of the look (threshold 1) only true light blooms and the scene never does.
// Written in the built-in shader style on purpose (as BS_Overlay): no package include, not in Always Included
// Shaders, kept in a build because it lives in a Resources folder. Fog is not applied: light of its own.
Shader "BeyondSight/ParticleAdd"
{
    Properties
    {
        _MainTex ("Shape (alpha)", 2D) = "white" {}
        _Gain ("Brightness", Range(0.5, 8)) = 2.0
        _Color ("Tint", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "IgnoreProjectors"="True" }

        Pass
        {
            Name "ParticleAdd"
            Cull Off
            Lighting Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha One

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            half _Gain;
            half4 _Color;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                half a = tex2D(_MainTex, i.uv).a * i.color.a * _Color.a;
                // The blend multiplies the colour by the alpha once (SrcAlpha One), so the gain goes on the colour
                // and not on the alpha again. Values may pass one (HDR), so that the bloom threshold can tell light
                // from stone. _Color is the tint: white for particles (their colour is the vertex colour), the
                // colour of a projectile on a primitive, which has none.
                return half4(i.color.rgb * _Color.rgb * _Gain, a);
            }
            ENDCG
        }
    }

    FallBack Off
}

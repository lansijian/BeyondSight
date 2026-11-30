// BeyondSight/Overlay (own work, 2026-11-26): an unlit, vertex-coloured strip that is drawn over the scene with
// no depth test, so that a rift link is never hidden by a tower between it and the camera. The shape comes from the
// alpha of _MainTex (the soft disc made at run time). No lighting, no fog: a link is light of its own.
// Written in the built-in shader style on purpose: it needs no package include, and it is not in Always Included
// Shaders; it is kept in a build because it lives in a Resources folder.
Shader "BeyondSight/Overlay"
{
    Properties
    {
        _MainTex ("Shape (alpha)", 2D) = "white" {}
    }

    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "IgnoreProjector"="True" }

        Pass
        {
            Name "Overlay"
            Cull Off
            Lighting Off
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;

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
                return tex2D(_MainTex, i.uv) * i.color;
            }
            ENDCG
        }
    }
}

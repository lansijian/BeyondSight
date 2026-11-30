// BeyondSight/Mist (own work, 2026-11-26): thin veils of cloud that lie against the foot of the platforms.
//
// The same light as BeyondSight/Cloud (BS_CloudCore.hlsl), in a pass that really blends: no alpha-to-coverage and no
// depth written, so a veil is see-through in the way the banks, which keep their depth, cannot be. The veils are thin
// sheets (Tools/blender/env_far.py, build_mist); the noise decides where a veil has holes (_NoiseAlpha).
// REF01 has cloud lying against the underside of the platform all round; ours had a bare stone rim there.
// It is not in Always Included Shaders, and it is kept in a build because it lives in a Resources folder and the
// mist material (BS_Mist) names it.
Shader "BeyondSight/Mist"
{
    Properties
    {
        // The defaults are those of BS_Mist in Tools/blender/material_table.json, which MaterialBuilder writes into
        // the material on every build. Change a default there: a value already stored in a material wins over this.
        _ShadowColor ("Shade colour", Color) = (0.78, 0.83, 0.94, 1)
        _MidColor ("Mid colour", Color) = (0.90, 0.93, 0.98, 1)
        _LitColor ("Sunlit colour", Color) = (1.0, 0.99, 0.96, 1)
        _RimColor ("Rim colour", Color) = (1.0, 0.96, 0.90, 1)
        _Rim ("Rim strength", Range(0, 2)) = 0.2
        _Wrap ("Light wrap", Range(0, 1)) = 0.5
        _Up ("Weight of the upward-facing part", Range(0, 2)) = 0.3
        _Sun ("Weight of the sun direction", Range(0, 2)) = 0.3
        _SunTint ("Sun colour on the lit tops", Range(0, 1)) = 0.15
        _Bias ("Base light", Range(0, 1)) = 0.3
        _BaseY ("Foot of the clouds (m)", Float) = -9
        _TopY ("Top of the clouds (m)", Float) = 4
        _Height ("Weight of the height in the cloud", Range(0, 1)) = 0.0
        _NoiseTex ("Noise", 2D) = "white" {}
        _NoiseScale ("Metres per noise tile", Float) = 22
        _Bump ("Bump strength", Range(0, 4)) = 0.8
        _Breakup ("Colour breakup", Range(0, 1)) = 0.2
        _Edge ("Edge softness (1 = none)", Range(0.01, 1)) = 0.25
        _Erode ("Edge erosion", Range(0, 1)) = 0.7
        _NoiseAlpha ("Holes by the noise", Range(0, 1)) = 1
        _Opacity ("Opacity", Range(0, 1)) = 0.55
        _FogAmount ("Share of the scene's fog", Range(0, 1)) = 0.35
        _Stretch ("Streaks: the noise's coordinates across the depth are squeezed by this (1 = none)", Range(0.1, 1)) = 1
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }

        Pass
        {
            Name "Mist"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "BS_CloudCore.hlsl"

            ENDHLSL
        }
    }

    FallBack Off
}

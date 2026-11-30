// BeyondSight/Cloud (own work, 2026-11-26): the clouds of the cloud sea.
//
// Why a shader of its own (Evidence/art/CloudStudy01_Q52): the banks were URP/Lit surfaces, and in the game frame they
// read as a flat pale blue field. Two measurable reasons. (1) The scene's fog is exponential-squared at a density of
// 0.006 and the banks stand 60-100 m from the camera, where 12-79% of their colour is already fog. (2) The sun is low
// and in front of the camera, so the faces the camera sees are all in their own shade and a lit surface shows one
// even value. REF01 shows what is wanted: sunlit warm tops, cool shaded fronts, a bright line where the cloud is
// thin against the sun, soft torn edges.
//
// So the light is modelled here rather than taken from the surface: a cloud is lit from above and through, not on the
// side that happens to face the sun. The main light's direction and colour are read from the scene, so the clouds
// follow the sun when it is turned.
//   R channel of the noise: large forms; G: fine grain; B: rounded billow (made at run time, CloudLook.cs; no file,
//   no licence).
//   The edges are alpha-to-coverage: with MSAA the silhouette is soft and the depth is still written, so banks
//   that overlap do not have to be sorted.
// The light itself is in BS_CloudCore.hlsl, which BeyondSight/Mist (BS_Mist.shader: thin veils, really transparent)
// shares with this shader.
//
// Layering (2026-11-27, Docs/VERIFICATION_LOG.md 9.37): in the game frame the banks used to read as one snow field,
// a third of the frame at one value. Nothing was added to the arithmetic; the light is now held down by the
// height in the cloud (_Height 0.9 against _Bias -0.55), so the feet of the banks and the valleys between their
// heads fall into the shade colour while the tops keep the sun; the shade is a grey blue like the shade of REF01's
// clouds, not a saturated blue-violet; and the floor (BS_CloudSea) is the darker sea that shows between the far
// banks. The far rows stand lower than the near ring, so they are darker through the same term. The values are in
// Tools/blender/material_table.json; Play_flat_clouds.cmd starts with the values before this.
// Soft clouds (2026-11-28, Q157; Docs/VERIFICATION_LOG.md 9.52): the banks still read as opaque lumps of rock —
// sharp ridges, deep blue-grey creases, hard edges. Nothing was added to the arithmetic except _Stretch (in
// BS_CloudCore.hlsl), which draws the noise's forms out into streaks away from the camera; the shade is lighter and
// less blue, the height holds the light down less, the bump is weaker (2.6 bent the normal into sharp ridges), the
// silhouette is softer and more torn, the rim stronger. The values before are in the table's note; -bsCloud gives
// them for one launch (Play_hard_clouds.cmd).
// Written in URP style with its Core and Lighting includes only; it is not in Always Included Shaders, and it is
// kept in a build because it lives in a Resources folder and the cloud materials name it.
Shader "BeyondSight/Cloud"
{
    Properties
    {
        // The defaults are those of BS_Cloud in Tools/blender/material_table.json, which MaterialBuilder writes into
        // the materials on every build. Change a default there: a value already stored in a material wins over this.
        _ShadowColor ("Shade colour", Color) = (0.42, 0.43, 0.50, 1)
        _MidColor ("Mid colour", Color) = (0.64, 0.64, 0.70, 1)
        _LitColor ("Sunlit colour", Color) = (0.86, 0.84, 0.84, 1)
        _RimColor ("Rim colour", Color) = (1.0, 0.95, 0.86, 1)
        _Rim ("Rim strength", Range(0, 2)) = 0.6
        _Wrap ("Light wrap", Range(0, 1)) = 0.2
        _Up ("Weight of the upward-facing part", Range(0, 2)) = 0.35
        _Sun ("Weight of the sun direction", Range(0, 2)) = 0.45
        _SunTint ("Sun colour on the lit tops", Range(0, 1)) = 0.22
        _Bias ("Base light", Range(-1, 1)) = -0.4
        _BaseY ("Foot of the clouds (m)", Float) = -9
        _TopY ("Top of the clouds (m)", Float) = 4
        _Height ("Weight of the height in the cloud", Range(0, 2)) = 0.75
        _NoiseTex ("Noise", 2D) = "white" {}
        _NoiseScale ("Metres per noise tile", Float) = 34
        _Bump ("Bump strength", Range(0, 4)) = 1.6
        _Breakup ("Colour breakup", Range(0, 1)) = 0.35
        _Edge ("Edge softness (1 = none)", Range(0.01, 1)) = 0.7
        _Erode ("Edge erosion", Range(0, 1)) = 0.5
        _NoiseAlpha ("Holes by the noise", Range(0, 1)) = 0
        _Opacity ("Opacity", Range(0, 1)) = 1
        _FogAmount ("Share of the scene's fog", Range(0, 1)) = 0.5
        _Stretch ("Streaks: the noise's coordinates across the depth are squeezed by this (1 = none)", Range(0.1, 1)) = 0.45
    }

    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }

        Pass
        {
            Name "Cloud"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On
            AlphaToMask On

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

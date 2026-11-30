// BeyondSight/RiftPortal (own work, 2026-11-28): the mouth of a rift gate as a tunnel that has no end.
// The two swirl discs of the gate model (PRP_RiftGate: SwirlA, SwirlB; flat discs with a planar UV) are drawn by
// this shader instead of the pictures of a swirl they were built with. Until Q122 the mouth was those pictures,
// turning against each other: flat, and the same whether the gate was taking energy in or letting it out. (The
// jagged shards it showed since 2026-11-25 were not a look: the three discs of the model lay in one plane and
// fought for the depth buffer until the model was mended on 2026-11-28, Docs/VERIFICATION_LOG.md 9.42.)
//
// How the depth is made: the disc's radius is read as the depth of a tunnel. The logarithm of the radius is 0 at
// the rim and grows by one every time the radius halves, so the axis has no end. Light is where a noise is high,
// stretched along the depth, so it comes as filaments running down the tunnel; the tunnel turns as it goes down
// (the angle slides with the depth), which makes the filaments spiral. The noise's first coordinate wraps round
// the mouth (the number of filaments is a whole number), so the seam of the angle is invisible. Rings of light
// run along the depth with the flow: inwards at the entry of a link (the gate takes energy in), outwards at its
// exit. Everything gets darker with the depth, and the rim burns. The eye's sideways offset from the axis shifts
// the axis away from it, as the far end of a real tunnel is not seen in the middle of its mouth from the side.
//
// Since Q145 (2026-11-28, afternoon) the mouth is not flat: the model has a horn for its first stretch (Throat) and
// a disc that closes it (Deep), both drawn by this shader with one depth coordinate (the planar UV radius, the same
// for both). The depth the radius stands for is really there for that first stretch: _Parallax is 0 on the horn (the
// eye's offset moves the real horn) and small on the disc. The horn's outside, seen from behind, is darkened by _Back.
// Since Q146 the throat is opaque and writes depth (_Solid, _ZWrite; set per launch by RiftGateView for the throat
// only, so that the flat discs keep their own alpha and their place among the transparent things).
//
// The battle sets brightness, colour, speed and direction per gate through a MaterialPropertyBlock
// (Runtime/Boot/RiftGateView.cs). Written in URP style with its Core include only; it is not in Always Included
// Shaders, and it is kept in a build because it lives in a Resources folder (found with Shader.Find).
Shader "BeyondSight/RiftPortal"
{
    Properties
    {
        _Color ("Light at the rim", Color) = (0.15, 0.9, 0.95, 1.0)
        _DeepColor ("Light in the depth", Color) = (0.02, 0.14, 0.28, 1.0)
        _Level ("Brightness", Range(0, 3)) = 1.0
        _Flow ("Flow along the depth, inwards when positive", Float) = 0.35
        _Arms ("Filaments round the mouth (a whole number)", Float) = 3
        _Twist ("Turn of the tunnel", Float) = 0.5
        _Stretch ("Filaments along the depth", Float) = 0.9
        _Pulses ("Rings per unit of depth", Float) = 0.8
        _DepthFade ("Darkening with depth", Range(0, 2)) = 0.6
        _Parallax ("Shift of the axis with the eye", Range(0, 0.5)) = 0.16
        _Rim ("Burn of the rim", Range(0, 2)) = 0.75
        _RimFrom ("Where the rim begins (radius)", Range(0.5, 1)) = 0.86
        _Back ("Light of the side seen from behind (the outside of the throat's horn), a share of the front's", Range(0, 1)) = 1.0
        _Solid ("1: the surface is opaque (the throat's wall and the disc that closes it); 0: the flat discs' own alpha", Float) = 0.0
        _ZWrite ("1: the surface writes depth (the throat, which is solid); 0: the flat discs", Float) = 0.0
        _Debug ("0: the look. 1 angle, 2 radius, 3 depth, 4 pixel size, 5 filaments, 6 rings, 7 lattice, 8 front (white) and back (red) faces", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjectors"="True" }

        Pass
        {
            Name "RiftPortal"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            ZWrite [_ZWrite]
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.0        // fwidth, for the size of a pixel in the noise's coordinates
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _DeepColor;
                float _Level;
                float _Flow;
                float _Arms;
                float _Twist;
                float _Stretch;
                float _Pulses;
                float _DepthFade;
                float _Parallax;
                float _Rim;
                float _RimFrom;
                float _Back;
                float _Solid;
                float _ZWrite;
                float _Debug;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float3 axisU : TEXCOORD3;    // the disc's own axes, which its planar UV follows (object X and Y)
                float3 axisV : TEXCOORD4;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs n = GetVertexNormalInputs(input.normalOS);
                output.positionCS = p.positionCS;
                output.uv = input.uv;
                output.positionWS = p.positionWS;
                output.normalWS = n.normalWS;
                float3x3 m = (float3x3)unity_ObjectToWorld;
                output.axisU = normalize(mul(m, float3(1.0, 0.0, 0.0)));
                output.axisV = normalize(mul(m, float3(0.0, 1.0, 0.0)));
                return output;
            }

            float hash12(float2 x)
            {
                float3 p3 = frac(float3(x.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            // The gradient of the noise at a lattice point: a direction chosen by the same hash.
            float2 grad2(float2 lattice)
            {
                float a = hash12(lattice) * 6.2831853;
                return float2(cos(a), sin(a));
            }

            // Gradient noise (quintic interpolation), whose first coordinate wraps every `period` units of its lattice.
            // The first version used value noise: on a disc its square cells showed as a ring of blocks.
            float gnoise(float2 p, float period)
            {
                float2 i = floor(p), f = frac(p);
                float2 w = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
                float x0 = fmod(i.x + period, period), x1 = fmod(i.x + 1.0 + period, period);
                float2 f1 = f - 1.0;
                float n00 = dot(grad2(float2(x0, i.y)), f);
                float n10 = dot(grad2(float2(x1, i.y)), float2(f1.x, f.y));
                float n01 = dot(grad2(float2(x0, i.y + 1.0)), float2(f.x, f1.y));
                float n11 = dot(grad2(float2(x1, i.y + 1.0)), f1);
                float2 k = lerp(float2(n00, n01), float2(n10, n11), w.x);
                return lerp(k.x, k.y, w.y) * 0.75 + 0.5;
            }

            // Two octaves, the second 0.45 of the first: the shapes of the mouth are the broad ones, which are what
            // read at the size of a gate (about 55 x 45 pixels at the battle camera). `foot` is the size of a pixel
            // in the noise's coordinates; an octave whose cells have come down to two pixels is faded out.
            // (Q125-Q127 had four octaves and were cut to two while I looked for why the mouth changed completely
            // between pictures a tenth of a second apart. That was not the noise: the discs of the model were
            // fighting for the depth buffer. Two octaves were kept because the broad shapes read better.)
            float fbm(float2 p, float period, float foot)
            {
                float s = 0.0, norm = 0.0, amp = 0.5, scale = 1.0;
                for (int k = 0; k < 2; k++)
                {
                    float w = saturate(1.0 - foot * scale * 2.0);
                    w = w * w * (3.0 - 2.0 * w);
                    s += amp * w * gnoise(p, period);
                    norm += amp * w;
                    p *= 2.0; period *= 2.0; amp *= 0.45; scale *= 2.0;
                }
                return s / max(norm, 0.225);
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 n = normalize(input.normalWS);
                float3 v = normalize(GetWorldSpaceViewDir(input.positionWS));     // from the surface towards the eye
                // The side of the surface that faces the eye. Since Q145 the mouth's first half metre is a real horn
                // (PRP_RiftGate: Throat): from the side its near wall is seen from behind, and that outside is darkened
                // by _Back, so that the horn reads as a wall round a lit tunnel. The flat discs, and the disc that
                // closes the horn, are only ever seen from the front.
                bool back = dot(n, v) < 0.0;
                if (back) n = -n;
                // How far the eye is off the tunnel's axis, sideways, in the disc's own plane. The depth lies behind
                // the mouth, so it appears shifted away from the eye.
                float3 side = v - n * dot(v, n);
                float2 p = input.uv - 0.5;
                p += float2(dot(side, input.axisU), dot(side, input.axisV)) * _Parallax;

                float rr = length(p) * 2.0;                                      // 0 on the axis, 1 at the rim
                float rc = saturate(rr);
                float theta = atan2(p.y, p.x) * 0.15915494 + 0.5;                // 0..1 round the axis
                float depth = -log(max(rc, 0.004));                              // 0 at the rim; one more for every halving of the radius
                float flow = _Time.y * _Flow;
                float u = theta * _Arms + depth * _Twist;                        // the tunnel turns as it goes down
                float along = depth * _Stretch - flow;                           // the light runs along the depth with the flow
                // A pixel's size in the noise's coordinates, from the radius (continuous; the angle has a seam).
                // Near the axis a pixel covers many turns and many halvings of the radius: there every octave is
                // faded and the depth is left smooth and dark.
                float px = max(fwidth(input.uv.x), fwidth(input.uv.y)) * 2.0;
                float foot = max((_Arms * 0.15915494 + _Twist) / max(rc, 0.02), _Stretch / max(rc, 0.004)) * px;
                float f = fbm(float2(u, along), _Arms, foot);
                // Crisp filaments: a steep step, so that the light has edges (a soft ramp squared left the mouth
                // smeared up close, Evidence/Q125_gateb).
                f = smoothstep(0.47, 0.60, f);
                float ring = sin((depth * _Pulses - flow * 0.9) * 6.2831853);    // rings of light running with the flow
                ring = saturate(ring * 0.5 + 0.5);
                ring *= ring; ring *= ring; ring *= ring;
                ring *= saturate(1.0 - _Pulses * px / max(rc, 0.004) * 1.2);     // a ring thinner than a pixel is not drawn
                float nearRim = 0.35 + 0.65 * exp(-depth * _DepthFade);          // 1 at the rim, darker in the depth
                float rim = smoothstep(_RimFrom, 1.0, rc) * _Rim;                // the mouth's edge burns
                if (_Debug > 0.5)
                {
                    // -bsRiftDebug: one quantity of the shader instead of the look (the tone mapper still applies).
                    float3 d = float3(0.0, 0.0, 0.0);
                    if (_Debug < 1.5) d = float3(theta, theta, theta);                      // 1: the angle round the axis
                    else if (_Debug < 2.5) d = float3(rc, rc, rc);                           // 2: the radius
                    else if (_Debug < 3.5) d = float3(depth * 0.18, depth * 0.18, depth * 0.18);   // 3: the depth
                    else if (_Debug < 4.5) d = float3(saturate(foot * 0.25), saturate(foot * 0.05), saturate(px * 4.0));   // 4: the pixel's size
                    else if (_Debug < 5.5) d = float3(f, f, f);                             // 5: the filaments
                    else if (_Debug < 6.5) d = float3(ring, ring, ring);                    // 6: the rings
                    else if (_Debug < 7.5) d = float3(frac(u), frac(along), frac(depth));     // 7: the noise's lattice
                    else d = back ? float3(0.8, 0.1, 0.1) : float3(0.9, 0.9, 0.9);         // 8: back faces red, front faces white
                    return half4(d, 1.0);
                }
                // The mouth is a bright thing at the size the battle camera shows it (about 55 x 45 pixels), as the
                // look it replaces was: more than half of it is lit, and only the depth grows dark.
                float light = 0.55 + (2.0 * f + 0.9 * ring) * nearRim + rim;
                float3 col = lerp(_DeepColor.rgb, _Color.rgb, saturate(nearRim * 0.45 + f * 1.2 + rim)) * light * _Level;
                float alpha = saturate(0.62 + f * 0.38 + rim) * saturate(_Level * 0.6 + 0.4);
                col *= back ? _Back : 1.0;
                // The throat is a wall: nothing is seen through it (Q145's was half transparent, and the stairs behind a
                // gate showed through the mouth). With _ZWrite it also keeps its place among solid things: a unit's parts
                // inside the throat stay in front of the far wall and go out of sight behind the near one.
                alpha = lerp(alpha, 1.0, _Solid);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}

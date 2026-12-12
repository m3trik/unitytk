// ----------------------------------------------------------------------------
// HighlightOutline.shader -- the marks a Highlight draws: the outline round a
// large part (HighlightOutline beside it draws it, four materials of this one
// pass) and the ring round a small one (GlowCard: an even band worked out from
// each pixel's radius, its edges smoothed over a pixel, with an optional dark
// edge just inside it), each
// in the highlight's color as is, blended over the scene, on either pipeline.
//
// Legacy CG on purpose, as ShadowPlane.shader: the pass has no LightMode tag and
// no pipeline includes, so it draws in Built-in and in URP's SRPDefaultUnlit
// pass. Every switch is a material property, so one pass serves the four draws
// of each mesh, in queue order:
//   band   the part's faces where they show (depth-tested), in its color only
//          within _Band pixels of the view's edge: where the part runs past the
//          frame, the frame's edge over it is its edge;
//   mask   no depth test: the stencil bit set over all the part covers on
//          screen, shown or behind something: the pixels each piece draws,
//          and each silhouette piece's region, its openings too (its convex
//          hull, or the box it is outlined round);
//   hull   the faces again, each vertex pushed out _Push pixels on the screen
//          and stood a share (_Stand) of its distance toward the eye, drawn
//          only off the mask (Cull Off, depth-tested): a constant-width line
//          round the edges the part shows, standing before what it is set in (a
//          door's jamb, flush or a little proud), never over its face nor over
//          anything before it (the mask), once per pixel (the bit it sets);
//   clear  the region pushed out, no depth test, the bit given back to zero, so
//          nothing drawn after this reads it.
// A vertex is pushed along its outline miter, in the object's own axes and
// rotated into the world with its length kept: one per position (averaged, as
// long as its corner's miter; HighlightOutline makes them once per mesh), or,
// with no outline normals (_Radial: a piece outlined round its box, or its own
// geometry drawn as its outline), out from its box's center over that box's
// half size, which is that miter on its corners. A box keeps its
// corners' miters whatever its scale, so a scaled cube (a door, a panel) is
// outlined exactly; a smooth part scaled unevenly, near enough.
// ----------------------------------------------------------------------------
Shader "Hidden/m3trik/HighlightOutline"
{
    Properties
    {
        _Color("Color (alpha: the opacity)", Color) = (1, 1, 1, 1)
        _MainTex("Opacity (its alpha)", 2D) = "white" {}
        _Ring("Ring (x inner radius, y edge width, w outer radius: shares of the card's; z 1: a ring)", Vector) = (0, 0, 0, 0)
        _EdgeColor("Ring Edge Color", Color) = (0, 0, 0, 1)
        _Push("Push (pixels out along the outline normals)", Float) = 0
        _Stand("Stand (a share of its distance toward the eye)", Float) = 0
        _Band("Band (pixels in from the view's edge)", Float) = 0
        _Radial("Push from the box's center (no outline normals)", Float) = 0
        _BoxCenter("Box Center (object space)", Vector) = (0, 0, 0, 0)
        _BoxExtents("Box Half Size (object space)", Vector) = (1, 1, 1, 0)
        [Enum(UnityEngine.Rendering.ColorWriteMask)] _ColorMask("Color Mask", Float) = 14
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest("Depth Test", Float) = 4
        _Stencil("Stencil Bit", Float) = 8
        [Enum(UnityEngine.Rendering.CompareFunction)] _StencilComp("Stencil Test", Float) = 6
        [Enum(UnityEngine.Rendering.StencilOp)] _StencilPass("Stencil Pass", Float) = 2
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest [_ZTest]
            // Toward the eye by a step: the band passes over the part's own depth instead of fighting it.
            Offset -1, -1
            ColorMask [_ColorMask]
            Blend SrcAlpha OneMinusSrcAlpha
            Stencil
            {
                Ref [_Stencil]
                ReadMask [_Stencil]
                WriteMask [_Stencil]
                Comp [_StencilComp]
                Pass [_StencilPass]
            }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            float4 _Color;
            sampler2D _MainTex;
            float4 _Ring;
            float4 _EdgeColor;
            float _Push;
            float _Stand;
            float _Band;
            float _Radial;
            float4 _BoxCenter;
            float4 _BoxExtents;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 position = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.0)).xyz;
                if (_Stand > 0)
                {
                    // Toward the eye by a share of its depth, on its own line of sight (along the view, orthographic),
                    // so it lands on the same pixel, never past the near plane.
                    float3 forward = -UNITY_MATRIX_V[2].xyz;
                    float depth = dot(position - _WorldSpaceCameraPos, forward);
                    float pull = clamp(min(_Stand * depth, depth - 1.01 * _ProjectionParams.y), 0.0, depth);
                    position = unity_OrthoParams.w > 0.5 ? position - forward * pull
                             : _WorldSpaceCameraPos + (position - _WorldSpaceCameraPos) * (1.0 - pull / max(depth, 1e-6));
                }
                float4 clip = mul(UNITY_MATRIX_VP, float4(position, 1.0));
                float3 miter = _Radial > 0.5 ? (v.vertex.xyz - _BoxCenter.xyz) / max(_BoxExtents.xyz, 1e-6) : v.normal;
                if (_Push > 0 && dot(miter, miter) > 1e-12)
                {
                    // The miter, in the object's own axes, turned into the world with its length kept: the object's
                    // rotation alone (its matrix's columns made unit), never its scale.
                    float3x3 turn = (float3x3)unity_ObjectToWorld;
                    float3 world = normalize(float3(turn[0].x, turn[1].x, turn[2].x)) * miter.x
                                 + normalize(float3(turn[0].y, turn[1].y, turn[2].y)) * miter.y
                                 + normalize(float3(turn[0].z, turn[1].z, turn[2].z)) * miter.z;
                    // How far across the line of sight it reaches: a corner of a face seen square on, its miter's whole
                    // length across; a face's middle, none.
                    float across = min(length(mul((float3x3)UNITY_MATRIX_V, world).xy), 3.0);
                    // Which way the vertex moves on the screen as it moves along the miter (the projection's derivative),
                    // in pixels' proportions.
                    float4 m = mul(UNITY_MATRIX_VP, float4(world, 0.0));
                    float2 way = (m.xy * clip.w - clip.xy * m.w) * _ScreenParams.xy;
                    float length2 = dot(way, way);
                    if (length2 > 1e-20 && across > 0.0)
                        clip.xy += way * rsqrt(length2) * (2.0 * _Push * across) / _ScreenParams.xy * clip.w;
                }
                o.pos = clip;
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                if (_Ring.z > 0.5)
                {
                    // A ring: the annulus's uv is the place on it, its length the radius, a share of the card's. An even band
                    // from _Ring.x to _Ring.w; just inside it, _Ring.y wide, its edge in _EdgeColor; each edge smoothed over a
                    // pixel (how far the radius runs across one), so it is crisp and never stepped.
                    float r = length(i.uv);
                    float pixel = max(fwidth(r), 1e-6);
                    float band = saturate((r - _Ring.x) / pixel + 0.5) * saturate((_Ring.w - r) / pixel + 0.5);
                    float edge = _Ring.y > 0.0 ? saturate((r - (_Ring.x - _Ring.y)) / pixel + 0.5) * saturate((_Ring.x - r) / pixel + 0.5) : 0.0;
                    float cover = band + edge;
                    if (cover <= 0.0) return fixed4(0.0, 0.0, 0.0, 0.0);
                    float3 rgb = (_Color.rgb * band + _EdgeColor.rgb * edge) / cover;
                    return fixed4(rgb, _Color.a * saturate(cover));
                }
                float alpha = _Color.a * tex2D(_MainTex, i.uv).a;
                if (_Band > 0)
                {
                    // The band's color: only within _Band pixels of the view's edge.
                    float2 px = i.pos.xy;
                    float edge = min(min(px.x, _ScreenParams.x - px.x), min(px.y, _ScreenParams.y - px.y));
                    alpha *= edge < _Band ? 1.0 : 0.0;
                }
                return fixed4(_Color.rgb, alpha);
            }
            ENDCG
        }
    }
    // No FallBack: an outline drawn any other way would fill the part.
}

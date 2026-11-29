// ----------------------------------------------------------------------------
// Ghost.hlsl -- a shaped ghost's own code (TwinState.Shaped, MaterialWriter.GhostOf):
// the grade both pipelines' ghosts read, and URP's two passes, which the ghost of
// a Lit (GhostLitImporter: URP's Lit, Baked Lit) takes into its source.
//
// The grade: how much of its opacity the part shows at a point -- all of it at its
// middle, its rim's share at its outline (_GhostRim, the rim's opacity over the
// middle's), graded over the outer _GhostFalloff of the way in. Where a point lies
// is read off the part's box (_GhostSpace: world to the box, -1 to 1 on each axis),
// across the line of sight: its offset from the sight line through the box's
// middle, so the grade follows the part on the screen, per eye. A thin part's own
// depth (a door's) drops out, the box being scaled to it, and its rounded norm
// reaches 1 along every edge the box shows.
// ----------------------------------------------------------------------------
#ifndef M3TRIK_GHOST_INCLUDED
#define M3TRIK_GHOST_INCLUDED

float4x4 _GhostSpace;
float _GhostRim;
float _GhostFalloff;

// The share of its opacity shown at positionWS, seen along view (the line of sight, either way).
float GhostGrade(float3 positionWS, float3 view)
{
    float3 p = mul(_GhostSpace, float4(positionWS, 1.0)).xyz;
    float3 v = mul((float3x3)_GhostSpace, view);
    float3 across = p - v * (dot(p, v) / max(dot(v, v), 1e-12));
    float3 q = across * across;
    float r = sqrt(sqrt(dot(q, q)));  // the box's rounded norm: 1 along its edges, its corners rounded
    float band = max(_GhostFalloff, 1e-3);
    return lerp(1.0, _GhostRim, smoothstep(1.0 - band, 1.0, r));
}

#if defined(UNIVERSAL_FORWARD_LIT_PASS_INCLUDED)
// URP: the forward pass's own fragment (Lit's LitPassFragment), its output's opacity graded after.
void GhostPassFragment(
    Varyings input
    , out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    LitPassFragment(input, outColor
#ifdef _WRITE_RENDERING_LAYERS
        , outRenderingLayers
#endif
    );
    half grade = GhostGrade(input.positionWS, GetWorldSpaceViewDir(input.positionWS));
#if defined(_ALPHAPREMULTIPLY_ON)
    outColor *= grade;  // its colour already carries its opacity
#else
    outColor.a *= grade;
#endif
}
#endif

#if defined(M3TRIK_GHOST_DEPTH_PASS)
// URP: its nearest surface's depth alone, before its colour (_GhostDepth 1; at 0 it writes nothing), placed as
// Lit's own vertex places it, so the forward pass then shows that surface alone.
struct GhostDepthAttributes
{
    float4 positionOS : POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct GhostDepthVaryings
{
    float4 positionCS : SV_POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

GhostDepthVaryings GhostDepthVertex(GhostDepthAttributes input)
{
    GhostDepthVaryings output = (GhostDepthVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
    output.positionCS = GetVertexPositionInputs(input.positionOS.xyz).positionCS;
    return output;
}

half4 GhostDepthFragment(GhostDepthVaryings input) : SV_Target
{
    return 0;
}
#endif

#endif

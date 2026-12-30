// Tutorial Gen2 material. Colour stays in the host's paint space.
// Light direction, visibility, rain, exposure and the final composite remain host inputs.
#define CB2_FACE_CONTACT .18
float3 CB2Game(CBStudioData s, CB2Pixel p, out float tone)
{
    float lit;
    float3 paper = CB2Diffuse(s, p, float3(.85, .90, .98), .42, .83, tone, lit);
    // Slightly warm the transition on fabric only. Do not bias the eyes or skin.
    float fabric = saturate(1.0 - max(max(p.skin, p.eye), max(p.hair, p.metal)));
    float transition = 4.0 * saturate(lit) * (1.0 - saturate(lit));
    paper *= lerp(float3(1, 1, 1), float3(1.035, .995, .945), fabric * transition);
    paper += CB2Sheen(s, p, lit, .04, 22.) * lerp(.16, .68, p.metal);
    return CB2Finish(paper, s, p, .87);
}

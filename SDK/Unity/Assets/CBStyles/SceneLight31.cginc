// Optional visible-light extension. Only changes the receiver normal, never
// the authored face shadow, albedo, camera exposure or the body light field.
#ifndef CB_SCENE_LIGHT_31
#define CB_SCENE_LIGHT_31
float4 _CBHeadPlane; // xyz: unit bind-corrected front, w: response (zero = V2)
float3 CBPaintNormal(float3 normal,float4 part){
 float strength=saturate(part.x)*_CBHeadPlane.w;
 UNITY_BRANCH if(strength<=0)return normal;
 float3 n=CBSafeUnit(normal);
 // Keep the silhouette, ears and back of the neck on their original normals.
 float t=strength*smoothstep(.05,.62,dot(n,_CBHeadPlane.xyz));
 return lerp(n,_CBHeadPlane.xyz,t);
}
#endif

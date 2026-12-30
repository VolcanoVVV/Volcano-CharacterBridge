// Derived from the isolated project's own shared VisiblePortrait.
// This maps stock Render API 2 only. No private game variant is presumed.
  Pass {
   Name "ProbeVisibleAndGuide"
   Cull [_CBRainCull]
   CGPROGRAM
   #pragma vertex PairVertex
   #pragma fragment PairFragment
   #pragma target 5.0
   #include "Assets/PortraitSurface.cginc"
   float4 _ProbeOwner;
   VOut PairVertex(VIn v,out float relativeDepth:TEXCOORD14) {
    relativeDepth=-UnityObjectToViewPos(v.vertex.xyz).z-_ProbeOwner.x;
    return vertLook(v);
   }
   struct OutputPair {half4 paint:SV_Target0;float2 guide:SV_Target1;};
   OutputPair PairFragment(VOut i,float relativeDepth:TEXCOORD14) {
    OutputPair o;
    o.paint=preview(i);
    // A colour fragment cannot discard only the second output. A zero
    // here can overwrite a coplanar ID, so compare actual coverage.
    bool visible=_CBMmd.x<3&&(_CBMmd.x!=0||tex2D(_MainTex,i.uv.xy).a>=.32);
    o.guide=visible?float2(relativeDepth,_ProbeOwner.y):0;
    return o;
   }
   ENDCG
  }
 }
 Fallback Off
}

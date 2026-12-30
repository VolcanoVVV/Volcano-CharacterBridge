Shader "Hidden/CharacterBridge/SceneReceiver" {
 Properties { _MainTex ("Camera input",2D)="black"{} }
 SubShader {
  Cull Off ZWrite Off ZTest Equal ColorMask RGB
  CGINCLUDE
  #include "UnityCG.cginc"
  #include "CBStyles/SceneResponse.cginc"
  #include "CBStyles/SceneLight31.cginc"
  #if SHADER_TARGET >= 35
  Texture2D<float4> _MainTex, _CBIncidentBase, _CBIncident;
  float4 _CBIncidentRect; // origin in native SV_Position coordinates, extent
  float4 CBReadIncident(float2 xy,float step){
   int3 p=int3(xy+_CBIncidentRect.xy,0);
   float3 paint=_CBIncidentBase.Load(p).rgb;
   float3 hdr=_MainTex.Load(p).rgb;
   // Recover irradiance before differencing. Suppress quantisation from
   // near-black GBuffer0 channels. Alpha verifies that both events ran.
   float confidence=smoothstep(.012,.058,max(paint.r,max(paint.g,paint.b)));
   float3 flux=min(256,max(0,hdr)/max(paint,.02));
   return float4(flux,step+confidence);
  }
  bool CBValidTile(float4 sample){
   // Pre alone is 1..2 and post alone is 3..4. Reject either missing
   // stage, invalid RGB, negative-only deltas or unresolved dark texels.
   return sample.a>4.01 && sample.a<=6.01 && all(abs(sample.rgb)<257.);
  }
  #endif
  struct O { float4 pos:SV_POSITION;float3 wp:TEXCOORD0;float3 n:TEXCOORD1;float2 uv:TEXCOORD2; };
  O vert(float4 vertex:POSITION,float3 normal:NORMAL,float2 uv:TEXCOORD0){
   O o;o.pos=UnityObjectToClipPos(vertex);
   o.wp=mul(unity_ObjectToWorld,vertex).xyz;
   o.n=UnityObjectToWorldNormal(normal);o.uv=uv;
   return o;
  }
  ENDCG
  Pass {
   Name "Relight"
   Blend DstColor SrcAlpha
   CGPROGRAM
   #pragma target 3.5
   #pragma vertex vert
   #pragma fragment frag
   #include "CBStyles/ReceiverPaint.cginc"
   half4 frag(O i):SV_Target{
    return CBLocalResponse(i.wp,i.n,UnityWorldSpaceViewDir(i.wp),_CBReceiver);
   }
   ENDCG
  }
  Pass {
   Name "Heat"
   Blend Off
   CGPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment heat
   sampler2D _CBThermalAtlas;
   float4 _CBThermalST;
   half4 heat(O i):SV_Target{
    // Camera-local input to EFT's own thermal palette. Never write depth,
    // specular, normals, ambient occlusion or anything behind an occluder.
    float nv=saturate(abs(dot(CBSafeUnit(i.n),CBSafeUnit(UnityWorldSpaceViewDir(i.wp)))));
    float temp=lerp(.19,.345,max(_CBReceiver.x,_CBReceiver.w));
    temp=lerp(temp,.158,_CBReceiver.y);
    temp=lerp(temp,.106,_CBReceiver.z);
    // A subtle emissivity variation, independent of the visible light or hue.
    float3 base=tex2D(_CBThermalAtlas,i.uv*_CBThermalST.xy+_CBThermalST.zw).rgb;
    float grain=saturate(dot(base,float3(.27,.63,.1)));
    temp*=(.84+.16*nv)*(.955+.09*grain);
    return float4(temp,temp,temp,1);
   }
   ENDCG
  }
  // The raised iris can be in front of the depth-writing face. Strict
  // Less is disjoint from Relight, so no matched depth is tinted twice.
  Pass {
   Name "RaisedIris"
   ZTest Less
   Blend DstColor SrcAlpha
   CGPROGRAM
   #pragma target 3.5
   #pragma vertex eyeVert
   #pragma fragment eyeLight
   #include "CBStyles/ReceiverPaint.cginc"
   O eyeVert(float4 vertex:POSITION,float3 normal:NORMAL,float4 rest:TEXCOORD4){
    float tag=(abs(rest.w-2)<.02||abs(rest.w-3)<.02)?1:0;
    return vert(vertex,normal,float2(tag,0));
   }
   half4 eyeLight(O i):SV_Target{
    clip(i.uv.x-.99);
    float3 n=_CBHeadPlane.w>0?_CBHeadPlane.xyz:i.n;
    float4 r;
    UNITY_BRANCH if(_CBDayShade.a>0)r=CBLocalResponse(i.wp,n,UnityWorldSpaceViewDir(i.wp),_CBReceiver);
    else r=CBResponse(i.wp,n,UnityWorldSpaceViewDir(i.wp),_CBReceiver);
    float3 light=r.rgb+r.aaa;
    float gray=dot(light,float3(.27,.60,.13));
    return float4(lerp(light,gray.xxx,.55),0);
   }
   ENDCG
  }
  // Native light experiment. Read the opaque HDR camera only during its
  // lighting stage. Pre- and post-lighting land in one private FP16 tile.
  // Nothing is written to the scene G-buffer, colour, depth or stencil.
  Pass {
   Name "IncidentBefore"
   ZTest Always ColorMask RGBA Blend Off
   CGPROGRAM
   #pragma target 3.5
   #pragma vertex vert_img
   #pragma fragment beforeLight
   float4 beforeLight(v2f_img i):SV_Target{return CBReadIncident(i.pos.xy,1);}
   ENDCG
  }
  Pass {
   Name "IncidentAfter"
   ZTest Always ColorMask RGBA
   Blend One One, One One
   BlendOp Sub, Add
   CGPROGRAM
   #pragma target 3.5
   #pragma vertex vert_img
   #pragma fragment afterLight
   float4 afterLight(v2f_img i):SV_Target{return CBReadIncident(i.pos.xy,3);}
   ENDCG
  }
  Pass {
   Name "IncidentRelight"
   Blend DstColor SrcAlpha
   CGPROGRAM
   #pragma target 3.5
   #pragma vertex vert
   #pragma fragment incidentLight
   half4 incidentLight(O i):SV_Target{
    float dim;
    float4 base=CBResponseBands(i.wp,CBPaintNormal(i.n,_CBReceiver),UnityWorldSpaceViewDir(i.wp),_CBReceiver,dim);
    int2 p=int2(i.pos.xy)-int2(_CBIncidentRect.xy);
    if(any(p<0)||any(p>=int2(_CBIncidentRect.zw)))return base;
    float4 field=_CBIncident.Load(int3(p,0));
    if(!CBValidTile(field))return base;
    float3 direct=max(0,field.rgb);
    float peak=max(direct.r,max(direct.g,direct.b));
    // Bounded replacement, never add a second copy of all the lamps.
    // Dark texels, daytime sky and facial features retain more painting.
    float blend=.36*saturate((field.a-4)*.5)*smoothstep(.003,.045,peak)
      *lerp(.25,1,dim)*(1-.48*saturate(_CBReceiver.x))*saturate(_CBSceneState.x);
    float3 mapped=direct*(.72/(1+.82*peak));
    float3 current=base.rgb+base.aaa;
    float3 target=clamp(mapped,.52*current,current+.38);
    return lerp(base,float4(target,0),blend);
   }
   ENDCG
  }
  // Diagnostic warmup only. Count samples where measured direct light
  // overlaps nonzero Portrait coverage in exactly the same camera pixels.
  Pass {
   Name "IncidentCheck"
   ZTest Always ColorMask RGBA Blend Off
   CGPROGRAM
   #pragma target 3.5
   #pragma vertex vert_img
   #pragma fragment checkLight
   half4 checkLight(v2f_img i):SV_Target{
    int2 p=int2(i.pos.xy*(_CBIncidentRect.zw/32.));
    float4 v=_CBIncident.Load(int3(p,0));
    float coverage=_MainTex.Load(int3(p+int2(_CBIncidentRect.xy),0)).a;
    bool hit=coverage>.1 && CBValidTile(v);
    return half4(hit,hit && max(v.r,max(v.g,v.b))>.003,0,1);
   }
   ENDCG
  }
 }
 Fallback Off
}

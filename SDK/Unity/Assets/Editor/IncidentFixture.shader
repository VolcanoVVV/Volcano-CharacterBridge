// Unlit portrait fixture with the legacy two-pass character contract.
Shader "Hidden/CharacterBridge/Tests/IncidentFixture" {
 Properties {
  _MainTex ("Layer",2D)="white"{}
  _View ("Palette",2D)="white"{}
  _Fabric ("Fabric",Float)=1
  _StudioGain ("Gain",Float)=1
 }
 SubShader {
  Tags {"CBComposite"="PremulRGBA"}
  Pass {
   Name "VisiblePortrait"
   Cull Off ZWrite Off ZTest Equal Blend Off ColorMask RGBA
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "UnityCG.cginc"
   float4 vert(float4 v:POSITION):SV_POSITION{return UnityObjectToClipPos(v);}
   half4 frag():SV_Target{return half4(.8,.8,.8,1);}
   ENDCG
  }
  UsePass "CharacterBridge/Portrait/COMPOSITEPORTRAIT"
 }
 Fallback Off
}

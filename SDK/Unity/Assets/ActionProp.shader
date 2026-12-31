// Dedicated action-prop material. Independent of character and Portrait passes.
Shader "CharacterBridge/Prop" {
Properties{
 _Tint("Tint",Color)=(1,1,1,1)
 _MainTex("Color",2D)="white"{}
 _N("Normal",2D)="gray"{}
 _E("Emission",2D)="black"{}
 _S("Specular",2D)="black"{}
 _M("Mask",2D)="black"{}
 _CS("Shading",2D)="white"{}
 _DFL("Detail",2D)="white"{}
 _DFLC("Detail color",2D)="white"{}
 _STT("Surface",2D)="black"{}
 _Highlight("Highlight",2D)="black"{}
 _FX("FX",2D)="black"{}
}
SubShader {
 Tags {"Queue"="Geometry" "RenderType"="Opaque"}
 Pass{
  Cull Off ZWrite On
  CGPROGRAM
  #pragma vertex vert
  #pragma fragment frag
  #pragma target 3.0
  #include "UnityCG.cginc"
  sampler2D _MainTex,_N,_E,_S,_M,_CS,_STT,_DFL,_DFLC,_Highlight,_FX;
  float4 _Tint;
  struct v2f{float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float3 n:TEXCOORD1;float3 t:TEXCOORD2;float3 b:TEXCOORD3;float3 v:TEXCOORD4;};
  v2f vert(appdata_full v){
   v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.texcoord.xy;
   o.n=UnityObjectToWorldNormal(v.normal);o.t=UnityObjectToWorldDir(v.tangent.xyz);o.b=cross(o.n,o.t)*v.tangent.w*unity_WorldTransformParams.w;
   o.v=WorldSpaceViewDir(v.vertex);return o;
  }
  float4 frag(v2f i):SV_Target{
   float2 m=(tex2D(_N,i.uv).rg*2-1)*float2(.72,-.72);
   float3 n=normalize(i.n*sqrt(saturate(1-dot(m,m)))+i.t*m.x+i.b*m.y);
   float3 v=normalize(i.v);float3 l=normalize(v+float3(-.32,.63,.1));
   float ndl=abs(dot(n,l));float h=pow(saturate(abs(dot(n,normalize(l+v)))),20);
   float3 base=tex2D(_MainTex,i.uv).rgb*_Tint.rgb;
   float3 detail=tex2D(_CS,i.uv).rgb*tex2D(_DFL,i.uv).rgb*tex2D(_DFLC,i.uv).rgb;
   float gloss=tex2D(_S,i.uv).r+tex2D(_STT,i.uv).r+tex2D(_M,i.uv).r*.25;
   float3 fx=tex2D(_E,i.uv).rgb*.42+tex2D(_FX,i.uv).rgb*.045+tex2D(_Highlight,i.uv).rgb*.04;
   return float4(base*lerp(.58,1.04,smoothstep(.09,.67,ndl))*lerp(.9,1,detail)+fx+h*gloss*.10,1);
  }
  ENDCG
 }
}
}

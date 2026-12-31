#include "UnityCG.cginc"
#include "Assets/CBStyles/SceneResponse.cginc"
// Shared by all independent character renderers. A point-loaded RG half pair
// stores relative eye depth in metres and a signed surface index (negative
// means a protected region such as lashes). No camera stencil bits required.
// @cb Uniforms
// @end
float4 _CBInkFrame;       // target width, height, origin depth, guide available
float4 _CBInkScale;       // width scale, alpha, light response, edge softening
float4 _CBInkFixed;       // fixed-colour override in display space
float4 _CBStrokeStyle;    // zone, coverage, light response, fold strength
float4 _CBStrokeTint;     // local multiplier in display space and width at 1080
float4 _CBStrokeTune;     // per-zone width, coverage, colour, sun
float4 _CBMmd,_CBTint,_CBEdge;
float4 _CBEyeWindow,_CBVeilUV,_CBStyleSwitch;
float3 _CBSelfLight;
float _CBInkIndex;
sampler2D _MainTex;
#define CB_FEATURE_CONTOUR 1
#include "Assets/FeatureMask.cginc"
// @cb FeatureInputs
// @end
 struct InkInput {
 float4 position:POSITION;
 float3 normal:NORMAL;
 float4 tangent:TANGENT;
 float2 uv:TEXCOORD0;
 float4 guide:TEXCOORD5;
 // @cb VertexFields
 // @end
};
struct InkPixel {
 float4 pos:SV_POSITION;
 float2 uv:TEXCOORD0;
 float3 normal:TEXCOORD1;
 float2 depthWidth:TEXCOORD2;
 float3 wp:TEXCOORD5;
 // @cb Interpolators
 // @end
};
// @cb VertexHelpers
// @end
 InkPixel InkVertex(InkInput v){
 InkPixel o;
 o.pos=UnityObjectToClipPos(v.position);
 o.uv=v.uv;
 o.wp=mul(unity_ObjectToWorld,v.position).xyz;
 // @cb VertexTransfer
 // @end
 float3 smoothN=v.tangent.xyz*v.guide.x+cross(v.normal,v.tangent.xyz)*v.tangent.w*v.guide.y+v.normal*v.guide.z;
 float3 n=(_CBInkFrame.w>.5&&dot(smoothN,smoothN)>.1)?smoothN:v.normal;
 o.normal=mul((float3x3)UNITY_MATRIX_IT_MV,n);
 o.depthWidth=float2(-UnityObjectToViewPos(v.position.xyz).z-_CBInkFrame.z,
                    _CBInkFrame.w>.5?clamp(v.guide.w,0,2):1);
 return o;
}
half4 InkBase(float2 uv){
 half4 c=tex2D(_MainTex,uv);
 clip(_CBTint.a-.005);
 if(_CBMmd.x>=3)discard;
 if(_CBMmd.x==2)clip((_CBMmd.w>.5?c.a:1)*_CBMmd.y-_CBMmd.z);
 else if(_CBMmd.x==0)clip(c.a-.32);
 return c;
}
float4 InkGuide(InkPixel i):SV_Target{
 InkBase(i.uv);
 float guideID=_CBInkIndex;
 // @cb GuideId
 // @end
 return float4(i.depthWidth.x,_CBStrokeStyle.x>7.5?-4096:guideID,0,0);
}
#ifdef CB_INK_TRACE
Texture2D<float2> _CBInkBuffer;
// @cb TraceHelpers
// @end
 float2 InkNeighbour(int2 p,float depth,float2 slope,float pixel,int2 delta){
 int2 q=clamp(p+delta,int2(0,0),int2(_CBInkFrame.xy)-1);
 float2 m=_CBInkBuffer.Load(int3(q,0));
 if(abs(m.y)<.1)return float2(1,1);
 if(m.y<0)return 0;
 float dz=m.x-depth;
 // Draw on the closer surface only. Subtract local plane slope to reject a
 // continuous, steeply receding surface, including the sides of the nose.
 float reach=length(float2(delta));
 // @cb DecodeNeighbour
 // @end
 bool other=abs(m.y-_CBInkIndex)>.49;
 float stepZ=dz-max(0,dot(slope,float2(delta)));
 float jump=smoothstep(max(.00065,pixel*.74),max(.0016,pixel*2.15),stepZ);
 float seam=other?smoothstep(-pixel*.07,pixel*.58+.00018,dz):0;
 if(_CBStrokeStyle.x<1.5)seam*=smoothstep(.002,.005,dz);
 float fold=jump*_CBStrokeStyle.w;
 if(_CBStrokeStyle.x<2.5)fold*=smoothstep(.007,.014,dz/reach);
 if(_CBStrokeStyle.x==3)fold*=smoothstep(.00085,.0024,dz/reach);
 // @cb Seam
 // @end
 // @cb Fold
 return float2(max(seam,fold),0);
 // @end
}
float2 InkRing(int2 p,float z,float2 slope,float pixel,int r){
 float2 x=InkNeighbour(p,z,slope,pixel,int2(r,0));
 float2 y=InkNeighbour(p,z,slope,pixel,int2(-r,0));
 float2 a=InkNeighbour(p,z,slope,pixel,int2(0,r));
 float2 b=InkNeighbour(p,z,slope,pixel,int2(0,-r));
 float2 axial=max(max(x,y),max(a,b));
 // @cb DiagonalRadius
 // @end
 float2 diagonal=InkNeighbour(p,z,slope,pixel,int2(r,r))+InkNeighbour(p,z,slope,pixel,int2(-r,r))
                 +InkNeighbour(p,z,slope,pixel,int2(-r,-r))+InkNeighbour(p,z,slope,pixel,int2(r,-r));
 return lerp(axial,saturate(.65*axial+.155*diagonal+.06*(x+y+a+b)),_CBInkScale.w);
}
half4 InkTrace(InkPixel i):SV_Target{
 half4 tex=InkBase(i.uv);
 if(_CBVeilUV.z>_CBVeilUV.x&&all(i.uv>=_CBVeilUV.xy)&&all(i.uv<=_CBVeilUV.zw))discard;
 float zone=_CBStrokeStyle.x;
 // @cb ProtectFeature
 // @end
 float z=i.depthWidth.x;
 float d=max(.001,z+_CBInkFrame.z);
 float pixel=2*lerp(d,1.,unity_OrthoParams.w)/max(.001,abs(UNITY_MATRIX_P._m11)*_CBInkFrame.y);
 float2 slope=clamp(float2(ddx(z),ddy(z)),-3*pixel,3*pixel);
 float3 n=normalize(i.normal+1e-6);
 float3 L=mul((float3x3)UNITY_MATRIX_V,_CBSelfLight);
 if(dot(L,L)<.01)L=float3(-.4,.8,.45);
 float sun=smoothstep(-.58,.86,dot(n,L)) * _CBInkScale.z*_CBStrokeStyle.z*_CBStrokeTune.w;
 // @cb StrokeEnable
 // @end
 float size=_CBStrokeTint.w*i.depthWidth.y*_CBEdge.w*_CBStrokeTune.x*_CBInkScale.x;
 // @cb StrokeLimit
 size=min(3.,min(.0038/pixel,size*(1-.18*sun)));
 // @end
 clip(size-.008);
 int2 p=int2(i.pos.xy);
 // Negative IDs have enough magnitude to remain negative when MSAA
 // resolves even one protected sample next to opaque facial skin.
 float centerId=_CBInkBuffer.Load(int3(p,0)).y;
 if(centerId<0)discard;
 // @cb Owner
 // @end
 float2 coverage=InkRing(p,z,slope,pixel,1);
 UNITY_BRANCH if(size>1.0)coverage=max(coverage,InkRing(p,z,slope,pixel,2)*saturate(size-1));
 // @cb TraceRings
 UNITY_BRANCH if(size>2.0)coverage=max(coverage,InkRing(p,z,slope,pixel,3)*saturate(size-2));
 // @end
 float edge=coverage.x*saturate(size);
 // @cb Boundary
 // @end
 // Accent narrow painted borders only on cloth and hardware. The darker
 // side receives ink; skin, hair textures and smooth shading are untouched.
 UNITY_BRANCH if(zone>=4&&zone<=6){
  float3 lum=float3(.26,.62,.12);
  float mid=dot(tex.rgb,lum);
  float2 dx=ddx(i.uv),dy=ddy(i.uv);
  float high=max(max(dot(tex2Dgrad(_MainTex,i.uv+dx,dx,dy).rgb,lum),dot(tex2Dgrad(_MainTex,i.uv-dx,dx,dy).rgb,lum)),
                 max(dot(tex2Dgrad(_MainTex,i.uv+dy,dx,dy).rgb,lum),dot(tex2Dgrad(_MainTex,i.uv-dy,dx,dy).rgb,lum)));
  float painted=smoothstep(.14,.4,high-mid)*smoothstep(.08,.28,mid)*saturate(size);
  edge=max(edge,painted*(zone==4?.24:.40));
 }
 // @cb Contact
 clip(edge-.004);
 // @end
 half3 base=tex.rgb*saturate(_CBTint.rgb);
 #ifndef UNITY_COLORSPACE_GAMMA
 base=LinearToGammaSpace(base);
 #endif
 half3 dye=lerp(half3(.47,.43,.53),_CBStrokeTint.rgb,saturate(_CBStrokeTune.z));
 // Pale rose and lavender hair keep chroma on their dark side. Do not
 // shift the palette of dark fibres or a manually selected fixed ink.
 if(zone==3){
  half pastel=smoothstep(.52,.88,min(base.r,base.b))*smoothstep(.04,.19,base.r-base.g);
  dye=lerp(dye,dye*half3(.94,1.27,1.16),pastel);
 }
 half3 ink=lerp(base*dye,base*.73,sun*.44)*_CBEdge.rgb;
 // Keep light-facing silhouette highlights. Internal intersections stay tinted.
 float rim=coverage.y*smoothstep(.30,.86,sun);
 if(zone==3)ink=lerp(ink,lerp(base,half3(.82,.92,1),.56),rim);
 else ink=lerp(ink,base*.90,rim*.55);
 // @cb Pigment
 // @end
 ink=lerp(ink,_CBInkFixed.rgb,_CBInkFixed.w);
 #ifndef UNITY_COLORSPACE_GAMMA
 ink=GammaToLinearSpace(saturate(ink));
 #endif
 half alpha=saturate(edge*_CBInkScale.y*_CBStrokeStyle.y*_CBStrokeTune.y*(1-.26*sun)*saturate(_CBTint.a));
 // @cb Opacity
 // @end
 if(_CBFeatureRole>5.5)alpha*=1-CBFeatureRead(i.pos);
 // @cb Resolve
 half4 result=half4(ink*alpha,alpha);
 // @end
 return CBSceneInk(result,i.wp,mul((float3x3)UNITY_MATRIX_I_V,i.normal));
}
#endif

// @cb Uniforms
#ifdef CB_EF42
float4 _EF42Mix;float _EF42HasPile;
#endif
// @end
// @cb FeatureInputs
#ifdef CB_EF43
 float4 _CBFeatureOptions,_EF25Anchor;
 #endif
// @end
// @cb VertexFields
 #ifdef CB_EF42
 float4 rest:TEXCOORD4;
 #ifdef CB_EF43
 float4 branch:TEXCOORD7;
 #endif
 #endif
// @end
// @cb Interpolators
 #ifdef CB_EF42
 float3 bind:TEXCOORD3;
 #ifdef CB_EF43
 float2 tip:TEXCOORD4;
 #endif
 #endif
// @end
// @cb VertexHelpers
#ifdef CB_EF43
 float CBInkEnd(InkPixel i){
  float visible=_CBFeatureOptions.w<-.5?smoothstep(0,.012,i.bind.z-_CBFeatureOptions.z):1;
  return E43OpacityLoss(i.tip.x,i.tip.y)*visible;
 }
 #endif
// @end
// @cb VertexTransfer
 #ifdef CB_EF42
 o.bind=v.rest.xyz;
 #ifdef CB_EF43
 o.tip=v.branch.yw;
 #endif
 #endif
// @end
// @cb GuideId
 #ifdef CB_EF43
 // Sclera is sometimes classified as cloth. Protect both sides of the
 // seam, including MSAA samples. Keep the brow/face atlas independent.
 if(_CBFeatureRole>=2 && _CBFeatureRole<=5)return float4(i.depthWidth.x,-4096,0,0);
 #endif
 #ifdef CB_EF42
 if(_CBStrokeStyle.x==3){
  guideID+=512.;
  #ifdef CB_EF43
  // IDs in [513,768] are hair. Add 256 to mark the translucent ends.
  if(_CBFeatureRole>5.5&&CBInkEnd(i)>.32)guideID+=256.;
  #endif
 }else if(_CBStrokeStyle.x==7)guideID+=1024.;
 #endif
// @end
// @cb TraceHelpers
#ifdef CB_EF42
 float E42Lock(int2 p,float z,int2 offset){
  int2 q=clamp(p+offset,int2(0,0),int2(_CBInkFrame.xy)-1);
  float2 sample42=_CBInkBuffer.Load(int3(q,0));
  float dz=z-sample42.x;
  float shadowWeight=1.;
  #ifdef CB_EF43
  shadowWeight=lerp(1.,.45,step(768.5,sample42.y));
  #endif
  return shadowWeight*step(512.5,sample42.y)*(1-step(1024.,sample42.y))*smoothstep(.0005,.004,dz)*(1-smoothstep(.053,.087,dz));
 }
 #endif
// @end
// @cb DecodeNeighbour
 #ifdef CB_EF42
 if(m.y>1024)m.y-=1024;
 #ifdef CB_EF43
 else if(m.y>768)m.y-=768;
 #endif
 else if(m.y>512)m.y-=512;
 #endif
// @end
// @cb Fold
 #ifdef CB_EF42
 // y distinguishes background silhouette, overlap, and same-material fold.
 if(_CBStrokeStyle.x==3){
  float layer=smoothstep(max(.00042,.55*pixel),max(.00145,1.6*pixel),stepZ/reach);
  fold=max(fold,.84*layer);
 }
 if(_CBStrokeStyle.x<=2)fold=max(fold,smoothstep(.005,.012,stepZ/reach)*.87);
 return float2(max(seam,fold),other?.5*seam:0);
 #else
 return float2(max(seam,fold),0);
 #endif
// @end
// @cb DiagonalRadius
 #ifdef CB_EF42
 // One-pixel diagonals are preserved; outer taps sample only axial coverage.
 UNITY_BRANCH if(r>1)return axial;
 #endif
// @end
// @cb ProtectFeature
 #ifdef CB_EF43
 if(_CBFeatureRole>=2 && _CBFeatureRole<=5)discard;
 #endif
// @end
// @cb StrokeEnable
 #ifdef CB_EF42
 clip(_EF42Mix.x-.001);
 #endif
// @end
// @cb StrokeLimit
 #ifdef CB_EF43
 // Trace has three rings. Preserve subpixel coverage through alpha at range.
 float ceiling=min(3.,(zone==1?1.52:2.08)*_CBInkFrame.y/1080.);
 size=min(ceiling,min(.00285/pixel,size*(1-.13*sun)));
 #else
 size=min(3.,min(.0038/pixel,size*(1-.18*sun)));
 #endif
// @end
// @cb Boundary
 #ifdef CB_EF42
 float silhouette=smoothstep(.56,.91,coverage.y);
 float boundary=smoothstep(.055,.44,coverage.y);
 // Keep form lines on thin overlaps, give the exposed contour more weight.
 edge*=zone==3?lerp(.78,1.04,boundary):lerp(.84,1.06,boundary);
 #endif
 #ifdef CB_EF43
 // A shared face atlas may contain the eye opening in its own geometry.
 // Suppress folds only inside each socket, preserving the outer profile.
 if(zone==1 && _EF25Anchor.w>.001){
  float3 face=(i.bind-_EF25Anchor.xyz)/_EF25Anchor.w;
  float2 orbit=float2((abs(face.x)-1)*1.38,face.y*2.45);
  edge*=lerp(smoothstep(.83,1.08,length(orbit)),1,silhouette);
 }
 #endif
// @end
// @cb Contact
 #ifdef CB_EF42
 // Reuse the private depth guide, no scene colour grab. Sample towards the
 // light at a physical distance and reject hair behind or far from the face.
 float contact42=0;
 float pile42=0;
 // Integrate the fibre fringe over the camera-visible lock, in bind-space.
 // The private guide identifies fleece coverage even at a front-facing hem.
 float phase42=dot(i.bind,float3(3510,371,1431));
 float footprint42=fwidth(phase42);
 UNITY_BRANCH if(zone==3&&_EF42HasPile>.5&&pixel<.0019&&_EF42Mix.w>.001){
  float fine42=sin(phase42+.55*sin(phase42*.43))*(1-smoothstep(1.4,3.14,footprint42));
  float tuft42=.55+.109*fine42+.076*sin(phase42*.49)+.055*sin(phase42*.193);
  float radius42=min(32.,.0047/max(.00001,pixel));
  float2 axis42=float2(.21*n.x,1.);
  #if UNITY_UV_STARTS_AT_TOP
   axis42.y=-_ProjectionParams.x;
  #endif
  float2 reach42=axis42*radius42;
  float2 a42=_CBInkBuffer.Load(int3(clamp(p+int2(round(reach42*tuft42)),int2(0,0),int2(_CBInkFrame.xy)-1),0));
  float2 b42=_CBInkBuffer.Load(int3(clamp(p+int2(round(reach42*.94)),int2(0,0),int2(_CBInkFrame.xy)-1),0));
  float fur42=step(1024.5,a42.y)*step(-.003,z-a42.x)*(1-smoothstep(.055,.085,z-a42.x));
  float shade42=step(1024.5,b42.y)*step(-.003,z-b42.x)*(1-smoothstep(.055,.085,z-b42.x));
  float2 c42=_CBInkBuffer.Load(int3(clamp(p+int2(round(reach42*(tuft42*.59))),int2(0,0),int2(_CBInkFrame.xy)-1),0));
  float short42=step(1024.5,c42.y)*step(-.003,z-c42.x)*(1-smoothstep(.055,.085,z-c42.x));
  pile42=(.27*fur42+.13*shade42+.21*short42)*(1-smoothstep(.00064,.0019,pixel))*_EF42Mix.w;
 }

 UNITY_BRANCH if(zone==1&&pixel<.002&&_EF42Mix.z>.001){
  float2 toward=float2(.52*L.x,.93+.16*L.y);
  #if UNITY_UV_STARTS_AT_TOP
   toward.y*=-_ProjectionParams.x;
  #endif
  float2 offset=toward*min(26.,.00265/max(pixel,.00001));
  float h0=E42Lock(p,z,int2(round(offset)));
  float h1=E42Lock(p,z,int2(round(offset*.76)));
  float h2=E42Lock(p,z,int2(round(offset*1.08)));
  contact42=(.55*h0+.25*h1+.20*h2)*(1-smoothstep(.00072,.002,pixel))*_EF42Mix.z;
 }
 clip(max(max(contact42,pile42),edge)-.004);
 #else
 clip(edge-.004);
 #endif
// @end
// @cb Pigment
 #ifdef CB_EF43
 // Multiply the visible texel in display space. A neutral fibre retains
 // its local hue, warmer pigments pick up an umber key instead of cyan.
 half warm=smoothstep(.025,.26,base.r-base.b);
 half3 key=lerp(half3(.59,.564,.595),half3(.625,.485,.383),warm);
 if(zone<=2)key=half3(.617,.396,.338);
 else if(zone==3){
  half rose=smoothstep(.048,.24,base.r-base.g)*smoothstep(-.12,.12,base.b-base.g);
  key=lerp(key,half3(.602,.432,.512),rose);
 }else key=lerp(key,_CBStrokeTint.rgb,.46);
 half3 localDye=lerp(half3(.49,.46,.48),key,saturate(_CBStrokeTune.z));
 half shadow=1-smoothstep(.05,.36,dot(base,half3(.24,.66,.10)));
 half weight=lerp(.95,1.09,sun)+.13*shadow-.058*silhouette;
 ink=base*saturate(localDye*weight)*_CBEdge.rgb;
 #else
 #ifdef CB_EF42
 if(_CBStrokeTune.w<.99){
  half Y=dot(base,half3(.24,.66,.10));
  if(zone==3){
   half3 shadowDye=lerp(base*.48,half3(.30,.365,.48)*Y,smoothstep(.38,.86,Y));
   half3 coloured=lerp(shadowDye,base*dye,.43);
   half3 lit=lerp(coloured,base,.11+.16*sun);
   ink=lerp(lit,coloured*.88,silhouette)*_CBEdge.rgb;
  }else if(zone<=2){
   half3 skinInk=lerp(base*dye,half3(.545,.337,.276)*Y,.53);
   ink=lerp(skinInk,base,.045+.115*sun)*(1-.08*silhouette)*_CBEdge.rgb;
  }else if(zone<7){
   ink=base*dye*_CBEdge.rgb*(.93+.18*sun);
  }
 }
 #endif
 #endif
// @end
// @cb Opacity
 #ifdef CB_EF42
 alpha*=saturate(_EF42Mix.x);
  #ifdef CB_EF43
  if(zone==3&&_CBFeatureRole>5.5){
   float near43=1-smoothstep(.0035,.011,pixel);
   alpha*=1-.74*near43*CBInkEnd(i);
  }
  #endif
 #endif
// @end
// @cb Resolve
 #ifdef CB_EF42
 half ambient42=(.213*contact42+.83*pile42)*(1-alpha)*_EF42Mix.x;
 half4 result=half4(ink*alpha+lerp(half3(.235,.156,.113),min(half3(.19,.18,.226),base*.46),step(.001,pile42))*ambient42,alpha+ambient42);
 #else
 half4 result=half4(ink*alpha,alpha);
 #endif
// @end

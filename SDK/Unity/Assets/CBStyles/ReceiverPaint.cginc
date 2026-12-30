// SceneReceiver, visible shared materials only. Keep the V2 module immutable:
// author shaders, late ink, eye optics, scene sampling and sensors can use
// different contracts. Off-equivalence is checked on both shipped readers.
float4 _CBDayShade; // prefiltered sky pigment (rgb), active display amplitude (a)
float4 _CBLocalSurface; // xyz: calibrated head up * top boost. w: diffuse dye mix
float4 _CBLampDye[4];   // precomputed change of RGB at constant working luma
// Shared visible pass only. A zero vector preserves the old response exactly.
// Controls are supplied per declared skin surface by the local role module.
float4 _CBLowLightSkin; // lift, warmth, downward-facing fill, rose
float4 CBLowLightSkin(float4 raw,float3 normal,float field,float lamp){
 float4 tune=_CBLowLightSkin;
 UNITY_BRANCH if(tune.x<=0)return raw;
 // Blend DstColor SrcAlpha applies (rgb + a) to the existing portrait.
 // No emission. Retain pixels with no ambient support and protect lamp peaks.
 float3 light=max(0,raw.rgb+raw.a);
 #if !defined(UNITY_COLORSPACE_GAMMA)
  light=sqrt(light);
 #endif
 const float3 weights=float3(.2126,.7152,.0722);
 float level=dot(light,weights);
 float gate=smoothstep(.017,.11,field+_CBDayShade.a)*smoothstep(.04,.22,level)*(1-smoothstep(.67,.90,level));
 // Both lighting curves use the same transfer. A dimly lit moon can cross
 // the bright branch too. Fade only for a confirmed daytime key or a lamp.
 gate*=(1-smoothstep(.42,.95,_CBSceneSun.a*saturate(_CBSceneAxis.w)))*(1-smoothstep(.01,.18,lamp));
 if(gate<=0)return raw;
 float shadow=1+.66*(1-smoothstep(.45,.68,level));
 float under=1-smoothstep(-.53,.08,CBSafeUnit(normal).y);
 float lift=tune.x*shadow+tune.z*under;
 float3 pigment=light*(1+tune.y*float3(1.,-.18,-.87)+tune.w*float3(.38,-.22,.83));
 pigment*=level/max(.0001,dot(pigment,weights));
 float3 adjusted=lerp(light,pigment*(1+lift),gate);
 #if !defined(UNITY_COLORSPACE_GAMMA)
  adjusted*=adjusted;
 #endif
 return float4(adjusted,0);
}
float4 CBLocalResponse(float3 wp,float3 meshNormal,float3 v,float4 part){
 float3 n=CBPaintNormal(meshNormal,part);
 float dim=0;
 float mix=_CBSceneState.x;
 if(mix<=0)return float4(0,0,0,1);
 n=CBSafeUnit(n);v=CBSafeUnit(v);
 float3 ambient=lerp(_CBSceneFloor.rgb,_CBSceneSky.rgb,saturate(.48+.46*n.y));
 float lum=dot(ambient,float3(.23,.68,.09));
 float direct=saturate(.5+.5*dot(n,_CBSceneAxis.xyz));
 float exposure=saturate(.67*lum+_CBSceneSun.a*(.28+.61*direct));
 float rim=pow(1-saturate(abs(dot(n,v))),3);
 float open=_CBSceneState.y;
 float base=lerp(.07,.63,open)+lerp(.47,.38,open)*exposure;
 // On overcast days the legacy bright branch can itself be nearly
 // black (open follows the missing key). Raise only its diffuse base.
 float band=lerp(.925,1.055,smoothstep(-.32,.18,n.y));
 float shade=_CBDayShade.a*band;
 base=max(base,shade*shade);
 float3 sun=_CBSceneSun.rgb;
 float warm=saturate(max(sun.r,max(sun.g,sun.b))-min(sun.r,min(sun.g,sun.b)));
 float3 hue=saturate(ambient-lum+.012)*.30;
 float key=_CBSceneSun.w*direct;
 // Chromatic light replaces part of the neutral illumination, leaving
 // contrast for black textiles, skin and saturated signal lamps.
 base*=1-.38*warm*key;
 float3 add=hue+sun*(.46*warm*key+.086*rim*key);
 float3 sum=0;
 float3 local=0;
 float3 dyeDay=0,dyeNight=0;
 float gain2=dot(_CBLocalSurface.xyz,_CBLocalSurface.xyz);
 float3 up=_CBLocalSurface.xyz*rsqrt(max(gain2,1e-8));
 float front=smoothstep(.25,.70,dot(CBSafeUnit(meshNormal),_CBHeadPlane.xyz));
 float lift=sqrt(gain2)*front;
 float strength=_CBLocalSurface.w;
 [unroll] for(int j=0;j<4;j++){
  if(j>=_CBSceneState.z)break;
  float3 ray=_CBLampPos[j].xyz-wp;
  float d=dot(ray,ray);
  float3 l=CBSafeUnit(ray);
  float fall=saturate(1-d*_CBLampPos[j].w);
  float4 axis=_CBLampAxis[j];
  float cone=axis.w<0?1:smoothstep(axis.w,lerp(axis.w,1,.60),dot(-l,axis.xyz));
  float power=_CBLampRGB[j].a*fall*fall*cone/(1+6*d*_CBLampPos[j].w);
  float facing=saturate(.27+.73*dot(n,l));
  float shine=pow(saturate(dot(n,CBSafeUnit(l+v))),lerp(24,63,part.z));
  float spec=lerp(.135,.49,part.z)*(1-.65*part.x);
  float amount=(.024+.255*facing+.086*rim*facing+spec*shine);
  float3 lamp=_CBLampRGB[j].rgb*power;
  sum+=lamp*amount;
  // Keep the shape of a flashlight on the receiver. A wrap term softens
  // terminators on painted faces without lifting the far side of the mesh.
  float diffuse=smoothstep(-.18,1.,dot(n,l));
  float matte=.31*diffuse+.075*facing;
  // Per-lamp eligibility is independent of shortlist order. A clipped
  // point can have a zero cosine and a non-unit axis. No gain for cones.
  UNITY_BRANCH if(lift>0 && axis.w<0){
   float top=smoothstep(.65,.96,dot(up,l));
   float w=saturate(1-matte/.23782);
   matte*=1+lift*top*w*w;
  }
  local+=lamp*(matte+spec*shine*diffuse);
  UNITY_BRANCH if(strength>0){
   float3 shift=_CBLampDye[j].rgb*power;
   dyeDay+=shift*(.024+.255*facing+.086*rim*facing);
   dyeNight+=shift*matte;
  }
 }
 float peak=max(sum.r,max(sum.g,sum.b));
 float response=peak/(1+peak);
 // Preserve both compression denominators and the original specular hue.
 add+=(sum+dyeDay*strength)/(1+peak)*1.43;
 base*=1-.38*response;
 base*=1-.32*_CBSceneFloor.w*max(CBGroundFalloff(wp,_CBSceneLeft),CBGroundFalloff(wp,_CBSceneRight));
 // NV is still a visible-light input. The game applies gain, noise,
 // mask, phosphor and sensor coloration on its camera afterwards.
 float sensor=_CBSceneState.w;
 float nv=lerp(1.,lerp(.26,.74,open),sensor);
 base*=nv;
 add*=lerp(1.,.72,sensor);
 float4 o=float4(add,clamp(base,.022,1));
 #if defined(UNITY_COLORSPACE_GAMMA)
  o.rgb=sqrt(max(o.rgb+o.a,0))-sqrt(o.a);
  o.a=sqrt(o.a);
 #endif
 // Retain bright stylised colours outdoors. Dark adaptation is stronger
 // when the environment is black, without crushing minor ambient colours.
 mix=lerp(mix,1-(1-mix)*(1-mix),.59*(1-open)*(1-exposure));
 float4 bright=lerp(float4(0,0,0,1),o,mix);
 // Only the available sky and the actual solar flux set the day curve.
 // Avoid treating a moon or torch as a daylight source. Retain the previous
 // daylight response at the overcast calibration point and above.
 float3 solar=max(0,sun)*saturate(_CBSceneSun.w);
 float field=dot(max(0,_CBSceneSky.rgb)+solar,float3(.23,.68,.09));
 float noon=max(saturate(_CBSceneAxis.w),open);
 dim=1-max(smoothstep(.14,.56,field),noon*smoothstep(.025,.112,field));
 float hot=max(local.r,max(local.g,local.b));
 UNITY_BRANCH if(dim<=0)return CBLowLightSkin(bright,meshNormal,field,hot);
 float face=saturate(max(part.x,.56*part.w));
 float wrap=lerp(direct*direct,.34+.66*direct,face);
 float3 incident=max(0,ambient)*(.51+.065*face)+solar*(.094+.55*wrap);
 // Bounded highlight shoulder, independent of the diffuse sky.
 local=(local+dyeNight*strength)*(1/(1+.84*hot));
 float ground=1-.32*_CBSceneFloor.w*max(CBGroundFalloff(wp,_CBSceneLeft),CBGroundFalloff(wp,_CBSceneRight));
 // A square-root display transfer on its own markedly overexposes tiny
 // inputs. Roll off weak ambient/directional signals before that transfer.
 // The beam is already attenuated by distance, angle and the surface normal.
 // Preserve authored black, face contrast and the direction of weak coloured
 // light. Only fill missing diffuse energy. Keep the solar/day blend untouched.
 float minimum=_CBSceneVisibility*(1-sensor)*(.91+.11*face+.09*n.y);
 float value=dot(incident,float3(.23,.68,.09));
 incident+=max(0,minimum-value)*float3(.97,1.,1.04);
 // A second, soft two-tone diffuse response for sheltered daylight. The
 // held sky replaces weaker diffuse energy before the existing transfer.
 // The actual sun, beam, colour of highlights and contact stay independent.
 UNITY_BRANCH if(_CBDayShade.a>0){
  incident=max(incident,_CBDayShade.rgb*band+solar*(.094+.55*wrap));
 }
 float3 night=(incident*incident+local)*ground*lerp(1.,.72,sensor);
 // Keep low-contrast dyes separable while leaving outlines, ink, and
 // authored black at zero. NV gain belongs to the host camera.
 night*=lerp(1.,1.18-.24*saturate(_CBSceneState.x),1-sensor);
 #if defined(UNITY_COLORSPACE_GAMMA)
  night=sqrt(max(0,night));
 #endif
 float4 result=lerp(bright,float4(night,0),dim);
 return CBLowLightSkin(result,meshNormal,field,hot);
}

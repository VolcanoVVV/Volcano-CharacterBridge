// Self-shadow filter shared by the SDK's opaque body and reviewed private builds.
// Geometry still supplies the depth slope. Near tangency a projected triangle
// cannot represent the smooth normal across its finite footprint. Use a limited
// transition only there. Keep detached shadows from the four existing inner taps.
#ifndef CB_TERMINATOR_V1
#define CB_TERMINATOR_V1
float _CBSmoothCaster;
float CBShadowDistant(float2 offset,float delta,float cutoff,float scale){
 float2 w=saturate(1-abs(offset));
 return w.x*w.y*saturate((delta-cutoff)*scale);
}
float CBResolveTerminator(float coverage,float distant,float facingLight,float face){
 float weight=(1-smoothstep(.175,.375,abs(facingLight)))*(1-saturate(2*face));
 float form=1-smoothstep(-.255,.135,facingLight);
 if(_CBSmoothCaster<.5)return coverage;
 return lerp(coverage,form,weight*saturate(1-distant));
}
#endif

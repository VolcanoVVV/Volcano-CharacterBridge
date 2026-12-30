 // A soft socket on facial skin only. Work in the animated head frame,
 // with the same light, view and distant-detail fade as the cheek lobes.
 if(_CBWaveShape.x<1.5){
  float sideEye=clamp(p.x*3,-1,1);
  float dx=abs(p.x)-.88+.075*sideEye*L.x-.045*sideEye*view.x;
  float dy=y-.56+.19*dx*dx+.055*L.y-.04*view.y;
  float pocket=saturate(1-3.2*dx*dx-13.0*dy*dy);
  float facingEye=smoothstep(-.15,.68,view.z+.34*sideEye*view.x);
  float depth=saturate(.54+.32*L.y-.33*sideEye*L.x-.14*view.y);
  float amount=pocket*pocket*depth*facingEye*fade*smoothstep(.1,.85,p.z);
  face*=1-float3(.035,.105,.089)*amount;
 }

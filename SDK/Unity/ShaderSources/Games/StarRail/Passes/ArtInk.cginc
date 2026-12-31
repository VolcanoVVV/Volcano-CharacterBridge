// @cb Seam
 // Thin cloth panels and their linings may share a depth plane. An ID change
 // is not a contour when both neighbours lie on the same local surface.
 if(_CBStrokeStyle.x==3)seam*=smoothstep(.00024,.0011,stepZ);
 if(_CBStrokeStyle.x>=4){
  float separation=smoothstep(.0012,.0036,stepZ);
  seam*=separation;
  fold*=separation;
 }
// @end
// @cb DiagonalRadius
 // Keep diagonals close to the same radius as the four axes.
 r=max(1,(int)floor(.707107*r+.5));
// @end
// @cb StrokeLimit
 // The zone scale comes after the distance cap. Applying it before that cap
 // makes the upper half of the range ineffective on a full-length portrait.
 float factor=clamp(_CBStrokeTune.x,0.,5.);
 size=min(32.,min(.0038*factor/pixel,size*(1-.18*sun)));
// @end
// @cb Owner
 if(zone>=4&&abs(centerId-_CBInkIndex)>.49)discard;
// @end
// @cb TraceRings
 // Keep narrow seams at short range. Sample intermediate and boundary
 // radii for wider strokes, with fractional coverage at the outer edge.
 // Bound the number of taps even at 500% and high resolution.
 UNITY_BRANCH if(size>2.0){
  int inner=max(2,(int)floor(size));
  UNITY_BRANCH if(inner>3)coverage=max(coverage,InkRing(p,z,slope,pixel,(inner+2)/2));
  UNITY_BRANCH if(inner>2)coverage=max(coverage,InkRing(p,z,slope,pixel,inner));
  coverage=max(coverage,InkRing(p,z,slope,pixel,inner+1)*frac(size));
 }
// @end

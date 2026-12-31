// @cb Receiver
 #if defined(CB_EF30) && defined(CB_PAINT_CAPTURE)
 float nearWeight=0,nearShadow=0,blocker=0;
 #endif
 #if defined(CB_EF28) && defined(CB_PAINT_CAPTURE)
 // A body receiver needs the smooth normal at the light terminator. Keep
 // full cast silhouettes on the lit side and the authored face filter.
 float farCover=0;
 float body=_EF25Layout.x==2?E28Weight()*saturate(_EF28Skin.x)*saturate(_EFGrade.x):0;
 float litSkin=smoothstep(-.14,.52,dot(normal,_CBSelfLight));
 spread=lerp(spread,.011*_CBSelfOrigin.w,body);
 #endif
// @end
// @cb Tap
   #if defined(CB_EF30) && defined(CB_PAINT_CAPTURE)
    float2 kernel=saturate(1-abs(offset));
    float compact=kernel.x*kernel.y;
    nearShadow+=compact*shadowTap;nearWeight+=compact;
    blocker+=weight*shadowTap*saturate((delta-bias)/max(.0001,.09*_CBSelfOrigin.w));
   #endif
   #if defined(CB_EF28) && defined(CB_PAINT_CAPTURE)
   // Use only the central four existing taps for the separate-caster estimate.
   if(a>0&&a<3&&b>0&&b<3)farCover+=.25*smoothstep(.025*_CBSelfOrigin.w,.073*_CBSelfOrigin.w,delta);
   #endif
// @end
// @cb Coverage
 #if defined(CB_EF30) && defined(CB_PAINT_CAPTURE)
 float separation=blocker/max(.0001,darkness);
 float amount=(_EF25Layout.x>0&&_EF25Layout.y!=9)?saturate(_EF30Material.y*_EF25Tune.x*_EFGrade.x):0;
 float sharp=(1-smoothstep(.035,.83,separation))*(1-.64*soft);
 float resolved=lerp(coverage,nearShadow/max(.001,nearWeight),sharp);
 coverage=lerp(coverage,resolved,amount*(1-.55*focus));
 #endif
 #if defined(CB_EF28) && defined(CB_PAINT_CAPTURE)
 float source=farCover*smoothstep(.055,.44,dot(normal,_CBSelfLight));
 #ifdef CB_EF31
 // Keep close contact and the shadow terminator. A detached caster should
 // receive a diffuse floor rather than compounding two dark multipliers.
 float remote=saturate(_EF31Detail.z*_EF30Material.y)*smoothstep(.055,.46,separation);
 coverage*=lerp(1,.045+.955*litSkin+(1.62-.154*remote)*source,body);
 #else
 coverage*=lerp(1,.045+.955*litSkin+1.62*source,body);
 #endif
 #endif
// @end

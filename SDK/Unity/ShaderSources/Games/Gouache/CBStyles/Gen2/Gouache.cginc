// Opaque paint in the existing Gen2 paint space. No independent exposure or ambient floor.
// Shadow hue follows pigment and day mix. A broad dry highlight stays within the lit band.
#define CB2_FACE_CONTACT .21
float3 CB2Game(CBStudioData s,CB2Pixel p,out float tone){
 float lit;
 float3 skinDye=lerp(float3(.86,.79,.85),float3(.97,.81,.78),p.day);
 float3 paint=CB2Diffuse(s,p,skinDye,.67,.87,tone,lit);
 float matter=(1-p.eye)*(1-p.skin);
 float3 cool=lerp(float3(.87,.92,1),float3(.94,.955,1),p.day);
 float shade=(1-lit)*matter;
 paint*=lerp(1,cool,shade*.66);
 // Preserve the role's own value ordering inside both layers.
 float edge=CB2Band(p.nl-_CBLightShape.y+.045,.065)*(1-CB2Band(p.nl-_CBLightShape.y-.055,.09));
 paint+=paint*float3(.095,.054,.028)*edge*matter*s.ao;
 float3 soft=CB2Sheen(s,p,lit,.09,28);
 float3 wash=lerp(s.albedo,float3(1,.969,.895),.48);
 float h=CB2Band(p.nh-lerp(.937,.876,p.metal),.045);
 if(p.hair>.5)h=CB2Band(CB2Ribbon(p,-.08,22)-.43,.075);
 paint+=soft*lerp(.34,.87,p.metal)+wash*(h*lit*s.gloss*matter*_CBFinishShape.x*.52);
 return CB2Finish(paint,s,p,.79);
}

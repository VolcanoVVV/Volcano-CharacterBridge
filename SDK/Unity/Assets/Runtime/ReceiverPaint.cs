using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace CharacterBridge {
// Material intent is decided at binding time, never inferred from a name, a UV
// rectangle or the rendered brightness. Ambiguous sheets keep the old path.
public sealed partial class Portrait {
 enum DiffusePart : byte { None, Face, Pigment, Cloth, Skin }
 static readonly int SkinResponse=Shader.PropertyToID("_CBLowLightSkin");
 internal static Vector4 SkinTuning(RoleModule module){
  if(module==null)return default;
  var v=module.LowLightSkin;
  // Reject the whole preset on a non-finite or out-of-range component.
  return v.x>0&&v.x<=.5f&&v.y>=-.15f&&v.y<=.15f&&v.z>=0&&v.z<=.25f&&v.w>=-.1f&&v.w<=.1f?v:default;
 }
 static readonly int SmoothCaster=Shader.PropertyToID("_CBSmoothCaster");
 static readonly int LocalSurface=Shader.PropertyToID("_CBLocalSurface");
 static readonly int LampDye=Shader.PropertyToID("_CBLampDye");
 static DiffusePart LocalPart(Material paint,int kind,Vector4 region){
  if(kind==3||kind==6||region.z>.5f)return DiffusePart.None;
  if(paint.HasProperty("_CBPaintMode")&&paint.GetVector("_CBPaintMode").y>.5f)return DiffusePart.None;
  if(paint.HasProperty("_RainMaterial")){
   int wet=Mathf.RoundToInt(paint.GetFloat("_RainMaterial"));
   if(wet==3||wet==4||wet==6)return DiffusePart.None;
  }
  if(paint.HasProperty("_CBMmd")&&paint.GetVector("_CBMmd").x>=3)return DiffusePart.None;
  if(kind==1)return DiffusePart.Face;
  if(kind==2)return DiffusePart.Pigment;
  if(kind==4)return DiffusePart.Skin;
  if(kind==7)return DiffusePart.Cloth;
  if(kind>0)return DiffusePart.None;
  // Explicit part flags and the original face field are declarations.
  // _Face alone is only softness, and _CBKind may cover mouth and eyelids.
  if(paint.HasProperty("_CBPart")){
   var p=paint.GetVector("_CBPart");
   if(p.z>.5f)return DiffusePart.None;
   if(p.x>.5f&&p.w>.5f)return DiffusePart.Face;
   if(p.y>.5f)return DiffusePart.Pigment;
   if(p.w>.5f)return DiffusePart.Skin;
  }
  if(paint.HasProperty("_CBWaveShape")){
   var field=paint.GetVector("_CBWaveShape");
   if(field.x>.5f&&field.x<1.5f&&field.y>0)return DiffusePart.Face;
  }
  return DiffusePart.None;
 }
 static void BindDiffuse(Surface s,int index,int slot,int kind,PmxPerformance performance){
  if((s.glass!=null&&s.glass[index])||s.protectEyes[index]||(s.raisedIris!=null&&s.raisedIris[index]))return;
  var effects=performance?.effects;
  if(effects!=null)foreach(var item in effects)if(item.slot==slot)return;
  var part=LocalPart(s.paint[index],kind,s.regions[index]);
  if(part==DiffusePart.None)return;
  s.localParts??=new DiffusePart[s.paint.Length];
  s.localParts[index]=part;
  if(part==DiffusePart.Face)s.hasFacePart=true;
 }
 // Rebuild an orthonormal up vector against the same smoothed front used
 // to paint the face. React conservatively if the pose is out of date.
 static Vector3 TopResponse(Surface s,Vector3 front,float strength,Camera camera,Vector3 center){
  if(!s.hasFacePart||!(strength>0)||!(front.sqrMagnitude>.98f)||!(s.basisUp.sqrMagnitude>.98f))return default;
  var up=s.basisUp-front*Vector3.Dot(front,s.basisUp);
  float confidence=up.sqrMagnitude;
  if(!(confidence>.95f))return default;
  // Zoom and disabled LOD can report a close screen distance even if
  // the actual camera is far away. Fade before either trace limit.
  float distance2=Math.Max(s.distance*s.distance,(camera.transform.position-center).sqrMagnitude);
  if(!(distance2<18*18))return default;
  float gain=MotionMath.Smooth(.95f,.99f,confidence)*(1-MotionMath.Smooth(14*14,18*18,distance2));
  return up.normalized*(gain*Math.Min(strength,2.5f));
 }
 static Vector4 StyleOf(DiffusePart part,Vector3 up,float dye){
  switch(part){
   case DiffusePart.Face:return new Vector4(up.x,up.y,up.z,dye);
   case DiffusePart.Skin:
   case DiffusePart.Pigment:return new Vector4(0,0,0,dye);
   case DiffusePart.Cloth:return new Vector4(0,0,0,Math.Min(.15f,dye));
   default:return default;
  }
 }
 // Store a signed colour difference instead of an extra lamp. Its dot
 // product with the selection luma is zero, even for saturated primaries.
 internal static Vector4 DyeDelta(Vector4 c){
  float hi=Math.Max(c.x,Math.Max(c.y,c.z)),lo=Math.Min(c.x,Math.Min(c.y,c.z));
  if(!(hi>1e-6f&&hi<65504f&&lo>=0&&lo<.65f*hi))return default;
  float t=MotionMath.Smooth(.35f,.85f,(hi-lo)/hi);
  float y=.23f*c.x+.68f*c.y+.09f*c.z;
  return new Vector4((y-c.x)*t,(y-c.y)*t,(y-c.z)*t,t);
 }
 static Color sampledAmbient;
 internal static float WorkingY(Color c)=>.23f*c.r+.68f*c.g+.09f*c.b;
 internal static Color CoolSky(Color a,float amount,out float used){
  used=0;
  if(!(amount>0)||!RadianceOK(a)||a.r>1||a.g>1||a.b>1)return a;
  float y=WorkingY(a);
  if(!(y>1e-6f))return a;
  var cool=new Color(.82f*a.r,.96f*a.g,1.14f*a.b,0);
  float z=WorkingY(cool);
  if(!(z>1e-6f))return a;
  var delta=cool*(y/z)-a;
  float t=Math.Min(1,amount);
  if(delta.r>0)t=Math.Min(t,(1-a.r)/delta.r);
  if(delta.g>0)t=Math.Min(t,(1-a.g)/delta.g);
  if(delta.b>0)t=Math.Min(t,(1-a.b)/delta.b);
  if(!(t>0))return a;
  used=t;
  return new Color(a.r+t*delta.r,a.g+t*delta.g,a.b+t*delta.b,a.a);
 }
 static float SkyTint(float strength,AmbientMode mode,Color raw,float age,float cover,float room){
  if(!(strength>0&&skyValid&&age>=0&&age<1&&zenith>97&&zenith<=180&&environmentMask!=0)||
     (mode!=AmbientMode.Trilight&&mode!=AmbientMode.Skybox)||!RadianceOK(raw))return 0;
  float amb=WorkingY(sampledAmbient),y=WorkingY(raw);
  if(!(amb>1e-5f&&y>1e-5f&&y<4*amb&&amb<4*y))return 0;
  // Do not recolour an unrelated indoor upper hemisphere or stack blue
  // on a cold sky. The original roof and enclosure attenuation stays intact.
  float error=Math.Max(Math.Abs(raw.r/y-sampledAmbient.r/amb),
     Math.Max(Math.Abs(raw.g/y-sampledAmbient.g/amb),Math.Abs(raw.b/y-sampledAmbient.b/amb)));
  float agree=1-MotionMath.Smooth(.15f,.55f,error);
  float neutral=1-MotionMath.Smooth(.035f,.28f,raw.b/y-1);
  return Math.Min(strength,.5f)*MotionMath.Smooth(97,106,zenith)*agree*neutral*
   (1-Mathf.Clamp01(cover))*(1-Mathf.Clamp01(room));
 }
}
}

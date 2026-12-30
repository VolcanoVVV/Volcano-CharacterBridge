using System;
using UnityEngine;

namespace CharacterBridge {
// Paint-space gains are neutral at one. All angles are in degrees.
// A null rig keeps the original capture path, including old editor previews.
[Serializable]
public sealed class LightingRig {
 public bool legacy=true,sceneResponse=true;
 // Scene 3.1 is a visible-light receiver. Studio, NV and thermal keep
 // their separate contracts. Disable this for an exact Scene25 comparison.
 public bool unifiedResponse=true;
 public bool localShadows=true;
 // Independent shared-receiver controls. Zero disables each adjustment.
 public float overheadDiffuse=2.2f,lampPigment=.15f,nightSkyTint=0;
 public float dayDiffuse=.75f;
 public bool dayOpenings=true;
 public bool smoothSelfShadow=true;
 public bool deferredExperiment;
 public float facePlane=.69f,headTransition=.052f,lampShoulder=.82f;
 public float transition=.38f,roof=.92f;
 public float studioGain=1.19f,fill=.105f,key=.085f,rim=.065f,azimuth=-28,elevation=29,shadow=.72f;
 public float dayGain=1.06f,sky=1,sun=1,dayEdge=.038f;
 public bool adaptive=true,screenMeter=true;
 public float indirect=1,adaptation=1;
 public float minimumVisibility=.115f;
 public bool extinguish=true;
 // Roll the diffuse toe off only with confirmed scene input. A local
 // spot must not enable it on the entire body. Preserve the old floor
 // if a world has no valid sky provider, and for the legacy A/B route.
 internal float DiffuseMinimum(bool known,float field){
  float floor=System.Math.Clamp(minimumVisibility,0,.2f);
  if(!extinguish||!known||!(field>=0&&field<.012f))return floor;
  return floor*MotionMath.Smooth(0,.012f,field);
 }
 public float shadeGain=.96f,bounce=.045f,lights=1;
 public Vector3 StudioAxis(Camera camera){
  return camera.transform.TransformDirection(Quaternion.Euler(elevation,-azimuth,0)*Vector3.back);
 }
 // A moon or a bright indoor point light must not turn the day rig on.
 // zenith < 0 means a non-EFT scene without a time provider.
 public static float SolarWindow(float zenith){
  return zenith<0?1:Mathf.SmoothStep(1,0,Mathf.InverseLerp(75,97,zenith));
 }
 // A roof removes the zenith. Open sides still admit diffuse light.
 // Integrate sky visibility separately from the directional shadow.
 internal static float SkyAccess(float cover,float enclosure,float roof){
  float strength=Mathf.Clamp01(roof/.92f);
  return RoofTransmission(cover,roof)*(1-strength*enclosure);
 }
 internal static float RoofTransmission(float cover,float roof){
  return 1-.78f*cover*roof;
 }
 // Keep the host sky's colour. A blocked directional light supplies no
 // power here. The separate side term needs a verified path to open sky.
 internal static float DiffuseDeficit(float sky,float gain,float access,float roof,float side,
                                      float ambient,float direct,out float reflected){
  float opening=MathF.Sqrt(Math.Clamp(side,0,1))*roof;
  float reach=Math.Clamp(MathF.Sqrt(MathF.Max(0,access))+.67f*opening,0,1);
  reflected=Math.Clamp(sky*gain*3*opening,0,.32f);
  // The shared receiver crosses to full sun at .112. Keep open shade
  // inside that transition at normal gain, with no change in full sun.
  return MathF.Max(0,.60f*sky*reach*gain-ambient-.24f*direct);
 }
 // Only when a real, elevated key reaches the actor. Keep at least a
 // quarter of the mix for the common pass, including its face normal.
 internal static float DaylightShare(float open,float power,Color sun,float elevation)=>
  .75f*open*MotionMath.Smooth(.12f,.4f,elevation)*MotionMath.Smooth(.15f,.82f,power*sun.grayscale);
 // Premultiplied panes and fibres have no depth writes. Estimate the
 // neutral component of the opaque scene response in display space, before
 // blending, using the same day window, minimum visibility and lamp shoulder.
 internal static float TransparentGain(Color sky,Color ground,Color key,float power,float noon,float open,
                                       float minimum,float mix,Color local,float skyShade=0){
  static float Luma(Color c)=>.23f*c.r+.68f*c.g+.09f*c.b;
  float direct=Mathf.Clamp01(power)*Luma(key);
  float field=Luma(sky)+direct;
  float bright=MathF.Max(MotionMath.Smooth(.14f,.56f,field),
   MathF.Max(noon,open)*MotionMath.Smooth(.025f,.112f,field));
  float ambient=(Luma(sky)+Luma(ground))*.5f;
  float diffuse=MathF.Max(.91f*minimum,.51f*ambient+.23f*direct);
  // Saturated light still reaches the opaque layer beneath. Avoid painting
  // an equally intense white rim with this older scalar-only interface.
  if(skyShade>0)diffuse=Math.Max(diffuse,skyShade+.23f*direct);
  float achromatic=MathF.Min(local.r,MathF.Min(local.g,local.b));
  float lamp=.16f*(.8f*achromatic+.2f*Luma(local));
  float dim=MathF.Sqrt((diffuse*diffuse+lamp/(1+.84f*lamp))*(1.18f-.24f*mix));
  float lit=1-mix*(1-MathF.Sqrt(Mathf.Clamp01(Math.Max(skyShade*skyShade,.07f+.56f*open+.31f*ambient+.35f*direct))));
  return Math.Clamp(dim+(lit-dim)*bright,.001f,1);
 }
 // Gear is composited independently. Retain the native equipment pass when dark.
 internal static float GearVisibility(float lux)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,.115f,lux));
 public static float Day(float zenith,float solarPower,float elevationY,float skyLuma){
  float time=SolarWindow(zenith);
  float direct=Mathf.Clamp01(solarPower)*Mathf.InverseLerp(-.04f,.25f,elevationY);
  return time*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.09f,.59f,direct+.96f*skyLuma));
 }
 public static float Approach(float from,float target,float dt,float seconds){
  if(seconds<=0)return target;
  return Mathf.Lerp(from,target,1-Mathf.Exp(-Mathf.Max(0,dt)/seconds));
 }
 // Apply one scalar to the emitter before its RGB is shared by every part.
 // A distant floodlight can have very high intensity but little incident
 // energy. Estimate the nearest falloff on the actor, not at the bulb.
 internal static float LampGain(float power,float channel,Vector3 delta,float invRange,float strength){
  if(!(power>0&&channel>0&&invRange>0)||!float.IsFinite(power+channel+invRange))return 0;
  float peak=power*channel;
  const float knee=1.6f;
  if(strength<=0||peak<=knee)return power;
  delta.y-=Math.Clamp(delta.y,-1.15f,.46f);
  float edge=Math.Max(0,MathF.Sqrt(MotionMath.Dot(delta,delta))-.27f);
  float q=edge*edge*invRange;
  if(q>=1)return power;
  float incident=peak*(1-q)*(1-q)/(1+6*q);
  if(incident<=knee)return power;
  float excess=incident-knee;
  float compressed=knee+excess/(1+.31f*excess);
  return power*(1-Math.Min(strength,1)*(1-compressed/incident));
 }
}
// Stabilise only the diffuse head plane. Never filter the pose, gaze,
// flashlight cone, occlusion, colour or on/off state. Fade out the filter
// for real turns so the lighting cannot trail a moving character.
internal struct HeadResponse {
 Vector3 previous;
 public Vector3 Sample(Vector3 front,float dt,float seconds,bool reset){
  float dot=MotionMath.Dot(previous,front);
  if(reset||seconds<=0||dt<0||dt>.18f||dot<=.997f)return previous=front;
  if(dt==0)return previous;
  float retain=MathF.Exp(-dt/seconds)*MotionMath.Smooth(.997f,.99965f,dot);
  return previous=MotionMath.Normal(MotionMath.Add(front,MotionMath.Mul(MotionMath.Sub(previous,front),retain)));
 }
}
public sealed partial class Portrait {
 internal static LightingRig lighting;
 static float zenith=-1;
 static Color diffuseSky;
 static float skyLevel;
 static bool skyValid;
 static float skyTime;
 static bool RadianceOK(Color c)=>c.r>=0&&c.g>=0&&c.b>=0&&c.r<65504&&c.g<65504&&c.b<65504;
 static Color ValidRadiance(Color c){
  if(!RadianceOK(c))return Color.black;
  c.a=1;
  return c;
 }
 // Some hosts render their own atmospheric scattering with black Unity
 // ambient probes. Sample the sky without the solar disc, never precipitation.
 public static void SetDaySky(float degrees,Color ambient,Color scatter)=>SampleDaySky(degrees,ambient,scatter);
 // Missing dome / skipped night sample carries no information. A genuinely
 // measured black sky, on the other hand, can extinguish the diffuse floor.
 internal static void SampleDaySky(float degrees,Color ambient,Color? scatter){
  SetSunZenith(degrees);
  if(zenith<0)return;
  skyValid=RadianceOK(ambient)||(scatter.HasValue&&RadianceOK(scatter.Value));
  if(skyValid)skyTime=ActorShadows.Now;
  sampledAmbient=ValidRadiance(ambient);
  if(LightingRig.SolarWindow(zenith)<=0)return;
  var a=ValidRadiance(ambient);var b=ValidRadiance(scatter.GetValueOrDefault());
  float sum=a.grayscale+b.grayscale;
  if(sum<=1e-6f)return;
  var sample=Color.Lerp(a,b,b.grayscale/sum);
  // Soft limit for bright HDR skies. Preserve colour, with zero mapping
  // exactly to zero. A daytime direction alone cannot supply any energy.
  float lum=sample.grayscale;
  diffuseSky=sample*(LightingRig.SolarWindow(zenith)*.143f/(.062f+lum));
  skyLevel=diffuseSky.grayscale;
 }
 public static void SetLighting(LightingRig value){lighting=value;if(value==null)SetSunZenith(-1);}
 public static void SetSunZenith(float degrees){
  zenith=degrees>=0&&degrees<=180?degrees:-1;
  sampledAmbient=diffuseSky=Color.black;skyLevel=0;skyValid=false;
 }
}
}

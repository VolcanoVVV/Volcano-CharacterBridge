using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace CharacterBridge {
public sealed partial class Portrait {
 // One bounded, asynchronous meter per portrait view. Sample the scene before
 // drawing any portrait pixels. Ignore the subject strip and trim outliers.
 sealed class SceneMeter {
  const int W=20,H=12;
  RenderTexture target;
  public void Dispose(){Reset();if(target){target.Release();Free(target);target=null;}}
  readonly float[] samples=new float[W*H];
  float issued=-10,received=-10,value;
  Vector3 lastPosition;
  int serial;
  bool pending,failed;
  public bool Clipped{get;private set;}
  public float Age=>received<0?-1:Mathf.Max(0,Time.unscaledTime-received);
  public void Reset(){
   if(pending||received>=0)serial++;
   pending=false;received=issued=-10;value=0;Clipped=false;
  }
  public float Read(CommandBuffer cb,Camera cam,Vector3 at,float now){
   if(failed||!SystemInfo.supportsAsyncGPUReadback)return -1;
   var uv=cam.WorldToViewportPoint(at);
   // A head close-up can put the hips far below the viewport. Only the
   // horizontal projection is used to reject subject pixels in this meter.
   if(uv.z<=0||float.IsNaN(uv.x))return -1;
   uv.x=Mathf.Clamp01(uv.x);
   if(now<issued||now-issued>1.5f||(at-lastPosition).sqrMagnitude>16)Reset();
   if(!pending&&now-issued>=.18f){
    lastPosition=at;issued=now;pending=true;
    int token=++serial;
    bool linear=QualitySettings.activeColorSpace==ColorSpace.Linear;
    // Viewport-local surroundings. Retain a margin for the actor and
    // sample both sides symmetrically (including vertically flipped targets).
    float projected=cam.orthographic?.18f/Mathf.Max(.01f,cam.orthographicSize*cam.aspect):
     .18f/Mathf.Max(.01f,uv.z*cam.aspect*Mathf.Tan(cam.fieldOfView*.5f*Mathf.Deg2Rad));
    float span=Mathf.Lerp(.72f,1,Mathf.InverseLerp(.14f,.32f,projected));
    float exclude=Mathf.Clamp(projected/span,.215f,.40f);
    var scale=new Vector2(span,.76f);
    var offset=new Vector2(Mathf.Clamp(uv.x-.5f*span,0,1-span),.12f);
    float x=(uv.x-offset.x)/scale.x;
    if(!target){
     target=new RenderTexture(W,H,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear){
      name="CharacterBridge scene meter",hideFlags=HideFlags.HideAndDontSave};
    }
    if(!target.IsCreated()&&!target.Create()){failed=true;return -1;}
    cb.Blit(BuiltinRenderTextureType.CameraTarget,target,scale,offset);
    cb.RequestAsyncReadback(target,0,TextureFormat.RGBA32,req=>{
     if(token!=serial)return;
     pending=false;
     if(!req.done||req.hasError){failed=true;return;}
     var data=req.GetData<Color32>();
     if(data.Length!=W*H){failed=true;return;}
     int n=0;
     for(int i=0;i<data.Length;i++){
      if(Mathf.Abs(((i%W)+.5f)/W-x)<exclude)continue;
      var p=data[i];
      float l=(.23f*p.r+.68f*p.g+.09f*p.b)/255f;
      samples[n++]=linear?l:Mathf.GammaToLinearSpace(l);
     }
     Array.Sort(samples,0,n);
     float total=0;
     int a=n/5,b=n*4/5;
     for(int i=a;i<b;i++)total+=samples[i];
     Clipped=samples[a]>=.985f;
     value=total/(b-a);received=issued;
    });
   }
   return !Clipped&&now-received<=.65f?value:-1;
  }
 }
 internal static readonly int Light3=Shader.PropertyToID("_CBLight3");
 internal static readonly int Tint3=Shader.PropertyToID("_CBTint3");
 // Values are author-relative diffuse transmission, not lux or screen nits.
 sealed class Adaptation {
  Color probe,filtered;
  float nextProbe=-1;
  bool probeValid;
  float probeTime;
  bool ready;
  internal float level;
  public void Reset(){ready=probeValid=false;nextProbe=-1;probe=Color.black;level=0;}
  static float Y(Color col)=>.23f*col.r+.68f*col.g+.09f*col.b;
  static Color Probe(Surface s,Vector3 at,out bool valid){
   valid=false;
   var probes=LightmapSettings.lightProbes;
   if(!probes||probes.count==0)return Color.black;
   LightProbes.GetInterpolatedProbe(at,s.skin,out var sh);
   // Zeroth order SH is the omnidirectional component, independent of pose.
   var color=new Color(Mathf.Max(0,sh[0,0]*.282095f),Mathf.Max(0,sh[1,0]*.282095f),Mathf.Max(0,sh[2,0]*.282095f));
   valid=RadianceOK(color);
   return valid?color:Color.black;
  }
  internal static float Transfer(float energy,float floor){
   // Bounded photographic shoulder. Exact zero remains zero with the floor off.
   float e=Mathf.Max(0,energy);
   float low=Mathf.Clamp01(floor*1.32f);
   return low+(.91f-low)*(e/(.076f+e));
  }
  public void Write(CommandBuffer cb,Surface s,LightingRig rig,Vector3 at,Color ambient,Color lamps,
                    float sunlight,float room,float sky,float meter,float now,float dt,bool reset,ref LightReport report){
   if(reset)Reset();
   if(rig.indirect<=0){probeValid=false;probe=Color.black;nextProbe=-1;}
   else if(now>=nextProbe){
    probe=Probe(s,at,out probeValid);
    probeTime=now;
    nextProbe=now+(s.distance<12?.24f:.55f);
   }
   float indirect=Mathf.Clamp01(rig.indirect);
   // Shared evidence is a maximum, not a sum: SH may include both real
   // lights and ambient. Do not import outdoor probes through solid walls.
   float baked=Mathf.Min(.32f,Y(probe))*(1-.42f*room)*indirect;
   float area=Mathf.Min(.5f,Y(lamps))*.82f;
   // Extend the toe for dim interiors without a pedestal at zero.
   float bounce=Mathf.Max(0,meter);
   float surrounding=Mathf.Min(.38f,bounce*(2.8f+1.65f*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,.11f,bounce)))))*indirect*room;
   float skyField=Mathf.Max(Y(ambient),sky);
   float diffuse=Mathf.Max(skyField,baked);
   // A bright window is weak evidence. An unlit actor behind a wall
   // cannot acquire energy from the meter alone.
   surrounding=Mathf.Min(surrounding,1.5f*Mathf.Max(diffuse,area));
   float energy=Mathf.Max(Mathf.Max(diffuse,area),surrounding)+Mathf.Min(.32f,.32f*sunlight);
   Color hue=ambient+probe*(baked/(Y(probe)+.005f))+lamps*(area/(Y(lamps)+.005f));
   hue=Color.Lerp(Color.white,hue/Mathf.Max(.001f,Y(hue)),.26f*Mathf.Clamp01(Y(hue)*14));
   float floor=rig.DiffuseMinimum(report.unified&&(report.skyValid||probeValid),diffuse+sunlight);
   float desired=Transfer(energy,floor);
   float tau=ready?rig.transition*(desired<level?.65f:1):0;
   float blend=LightingRig.Approach(0,1,dt,tau);
   filtered=Color.Lerp(filtered,hue,blend);
   level=Mathf.Lerp(level,desired,blend);ready=true;
   report.probeValid=probeValid;report.probeAge=probeValid?Mathf.Max(0,now-probeTime):-1;
   report.probe=Y(probe);report.energy=energy;report.meter=meter;report.local=area;
   report.target=desired;report.level=level;
   cb.SetGlobalVector(Light3,new Vector4(level,rig.adaptation,room,1));
   cb.SetGlobalVector(Tint3,new Vector4(filtered.r,filtered.g,filtered.b,0));
  }
 }
 internal struct LightReport {
  internal string id,path;
  internal SkyReading dayReading;
  internal Camera camera;
  internal bool preview,hdr,host;
  internal bool unified,incident;
  internal string reason;
  internal float distance,cover,enclosure,blocked,sky,sun,local,probe,meter,energy,target,level,gain,mix;
  internal float side,skyFill,dayMix,glass,minimum,shade;
  internal Color dome,upper,lower,skyOut,direct;
  internal UnityEngine.Rendering.AmbientMode ambientMode;
  internal float zenith,skyTint,topMix,dyeMix,sharedMix;
  internal bool probeValid,skyValid,clipped;
  internal int frame,width,height,lamp;
  internal float probeAge,skyAge,meterAge,head,chest,weight;
  internal Vector3 axis,eye;
  internal int count;
 }
 // Only the four-round timing test owns the override. Temporary panel
 // choices survive cancellation and never change persisted settings.
 static bool panel33,panelV2;
 internal static bool? Benchmark34 {get;set;}
 internal static bool Compare33 {get=>!Benchmark35.HasValue&&(Benchmark34.HasValue?!Benchmark34.Value:panel33);set=>panel33=value;}
 internal static bool CompareV2 {get=>!Benchmark35.HasValue&&!Benchmark34.HasValue&&panelV2;set=>panelV2=value;}
 internal static Action<LightReport> ObserveLight {get;set;}
}
}

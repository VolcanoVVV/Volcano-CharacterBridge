using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
namespace CharacterBridge {
public sealed partial class Portrait {
 public enum Vision { Visible, Night, Thermal }
 static Material receiver;
 static readonly int HeadPlane=Shader.PropertyToID("_CBHeadPlane");
 static readonly int ThermalAtlas=Shader.PropertyToID("_CBThermalAtlas"),ThermalST=Shader.PropertyToID("_CBThermalST");
 static readonly int Visibility=Shader.PropertyToID("_CBSceneVisibility");
 static readonly int State=Shader.PropertyToID("_CBSceneState"),Receiver=Shader.PropertyToID("_CBReceiver"),
  FootL=Shader.PropertyToID("_CBSceneLeft"),FootR=Shader.PropertyToID("_CBSceneRight"),
  AmbientTop=Shader.PropertyToID("_CBSceneSky"),AmbientBase=Shader.PropertyToID("_CBSceneFloor"),
  Solar=Shader.PropertyToID("_CBSceneSun"),Axis=Shader.PropertyToID("_CBSceneAxis"),
  Positions=Shader.PropertyToID("_CBLampPos"),Colors=Shader.PropertyToID("_CBLampRGB"),Directions=Shader.PropertyToID("_CBLampAxis");
 public static void SetSceneReceiver(Shader shader){
  if(receiver&&receiver.shader==shader)return;
  ActorShadows.ResetLights();Free(receiver);receiver=null;
  if(!shader)return;
  if(!shader.isSupported||shader.name!="Hidden/CharacterBridge/SceneReceiver")throw new NotSupportedException("SceneReceiver");
  // The player can strip Shader.get_passCount while retaining Material.passCount.
  var candidate=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
  try{
   if(candidate.passCount!=7)throw new NotSupportedException("SceneReceiver passes");
   receiver=candidate;
  }catch{Free(candidate);throw;}
 }
 // A legacy painted face may steer its base ramp with an authored normal
 // before the common pass softens the scene normal. The two diverge at
 // grazing angles. Blend the first normal back towards the mesh as the
 // second approaches the head plane. Never infer a face from a slot name.
 internal sealed class FaceGuides {
  static readonly int Guide=Shader.PropertyToID("_Guide");
  readonly List<(int slot,float weight)> values=new(1);
  readonly Material[] source,alternate;
  Camera first;
  int recorded=-1;
  float applied;
  FaceGuides(Material[] materials){source=materials;alternate=(Material[])materials.Clone();}
  internal static void Bind(ref FaceGuides group,Material[] materials,int kind,int slot,RoleControl[] controls){
   var paint=materials[slot];
   if(kind>1||!paint.HasProperty(Guide)||!paint.HasProperty("_Face")||paint.GetFloat("_Face")<.999f||
      !paint.HasProperty("_CBKind")||paint.GetVector("_CBKind").x<.5f)return;
   // Require a declared face or a skin sheet that also carries eye optics.
   // Ordinary skin, separate eye slots and artist-controlled weights stay intact.
   if(kind!=1&&(!paint.HasProperty("_CBEye")||paint.GetVector("_CBEye").x<.5f))return;
   if(controls!=null)foreach(var c in controls)if(c?.property=="_Guide"&&c.Matches(slot))return;
   float weight=paint.GetFloat(Guide);
   if(!(weight>0&&weight<=1))return;
   group??=new FaceGuides(materials);
   group.alternate[slot]=new Material(paint){hideFlags=HideFlags.HideAndDontSave};
   group.values.Add((slot,weight));
  }
  // A visible view and an NV scope can both record before either renders.
  // Keep the first commands' materials intact. Only a conflicting view
  // needs a copy of the live eye, weather and expression parameters.
  internal Material[] Select(int frame,Camera camera,float softness){
   // One camera may re-record or replace its own buffer on a resize
   // without advancing the frame. A second camera needs isolation.
   if(recorded!=frame){recorded=frame;first=camera;}
   else if(!ReferenceEquals(first,camera))first=null;
   if(softness==applied)return source;
   if(first is not null){
    foreach(var g in values)source[g.slot].SetFloat(Guide,g.weight*(1-softness));
    applied=softness;
    return source;
   }
   foreach(var g in values){
    var other=alternate[g.slot];
    other.CopyPropertiesFromMaterial(source[g.slot]);
    other.SetFloat(Guide,g.weight*(1-softness));
   }
   return alternate;
  }
  internal void Release(){
   foreach(var g in values)Free(alternate[g.slot]);
   values.Clear();first=null;
  }
 }
 static Vector4 RegionOf(Material m,int role)=>RegionOf(m,role,out _);
 static Vector4 RegionOf(Material m,int role,out bool softSkin){
  Vector4 v=m.HasProperty("_CBPart")?m.GetVector("_CBPart"):Vector4.zero;
  if(m.HasProperty("_CBEye")&&m.GetVector("_CBEye").x>.5f)v.x=1;
  // _Face is a continuous shadow softness on older materials.
  // Only an explicit body-skin layer may override that fallback. Author
  // face/eye signals and legacy shading retain their existing semantics.
  bool soft=m.HasProperty("_Face")&&m.GetFloat("_Face")>.5f;
  softSkin=role==4&&soft&&v.x<=0;
  if(soft)v.x=1;
  if(m.HasProperty("_CBKind")&&m.GetVector("_CBKind").x>.5f)v.w=1;
  if(m.HasProperty("_RainMaterial")){
   int wet=Mathf.RoundToInt(m.GetFloat("_RainMaterial"));
   if(wet==3)v.z=1;
   if(wet==5)v.w=1;
  }
  if(role>=0){
   if(role==1||role==3)v.x=1;
   if(role==6)v.z=1;
   if(role==2)v.y=1;
   if(role==4)v.w=1;
  }
  if(v.x>.5f||v.w>.5f){v.y=0;v.z=0;}
  return v;
 }
 static void DrawResponse(CommandBuffer cmd,Surface draw,int pass){
  if(!receiver)return;
  var regionState=default(VectorBinding);
  var localState=default(VectorBinding);
  bool graded=pass==0&&draw.scene.Graded;
  var skinState=default(VectorBinding);
  bool tintSkin=pass==0&&draw.scene.Unified&&!Compare33&&draw.scene.LowLightSkin.x>0&&draw.localParts!=null;
  var regions=pass!=1&&draw.scene.Unified?(draw.bodyRegions??draw.regions):draw.regions;
  for(int i=0;i<draw.paint.Length;i++){
   if(draw.glass!=null&&draw.glass[i])continue;
   regionState.Write(cmd,Receiver,regions[i]);
   if(graded)localState.Write(cmd,LocalSurface,StyleOf(draw.localParts[i],draw.scene.Top,draw.scene.Dye));
   if(tintSkin){
    // BindDiffuse already excludes glass, effects, eye sheets and raised irises.
    var part=draw.localParts[i];
    skinState.Write(cmd,SkinResponse,part==DiffusePart.Face||part==DiffusePart.Skin?draw.scene.LowLightSkin:default);
   }
   if(pass==1){
    cmd.SetGlobalTexture(ThermalAtlas,draw.pens[i].atlas);
    cmd.SetGlobalVector(ThermalST,draw.pens[i].st);
   }
   cmd.DrawRenderer(draw.skin,receiver,i,pass);
   if(pass!=1&&draw.scene.Unified&&draw.raisedIris!=null&&draw.raisedIris[i])
    cmd.DrawRenderer(draw.skin,receiver,i,2);
  }
  if(pass==1)cmd.SetGlobalTexture(ThermalAtlas,Texture2D.whiteTexture);
  if(graded)cmd.SetGlobalVector(LocalSurface,Vector4.zero);
  if(tintSkin)skinState.Write(cmd,SkinResponse,default);
  cmd.SetGlobalVector(Receiver,Vector4.zero);
 }
 // Thermal uses the same visible depth as the host. Supply only diffuse RGB
 // to the buffer copied by EFT at BeforeForwardAlpha. No later colour overlay.
 // Manually rendered scopes can stay disabled between Camera.Render calls.
 // Retain by actual use just like the visible camera pass.
 readonly Dictionary<Camera,(CommandBuffer buffer,int frame)> thermal=new Dictionary<Camera,(CommandBuffer,int)>();
 void ClearHeat(Camera cam){
  if(!thermal.TryGetValue(cam,out var entry))return;
  var cb=entry.buffer;
  if(cam)cam.RemoveCommandBuffer(CameraEvent.AfterGBuffer,cb);
  cb.Release();thermal.Remove(cam);
 }
 bool RecordHeat(Camera cam){
  ClearView(cam);
  if(TraceSky)foreach(var s in draws)if(!s.preview)TraceBypass(s,cam,"Thermal");
  if(!receiver||cam.actualRenderingPath!=RenderingPath.DeferredShading){
   ClearHeat(cam);Status="native sensor";return false;
  }
  if(!thermal.TryGetValue(cam,out var entry)){
   entry.buffer=new CommandBuffer{name="CharacterBridge thermal input"};
   try{cam.AddCommandBuffer(CameraEvent.AfterGBuffer,entry.buffer);}
   catch{entry.buffer.Release();throw;}
  }
  var cb=entry.buffer;
  thermal[cam]=(cb,Time.frameCount);
  cb.Clear();
  cb.SetRenderTarget(BuiltinRenderTextureType.GBuffer0,BuiltinRenderTextureType.CameraTarget);
  foreach(var s in draws)if(!s.preview)DrawResponse(cb,s,1);
  cb.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
  Status="thermal input";return true;
 }
 static Color Emitter(Light l){
  var c=l.color;
  if(l.useColorTemperature&&GraphicsSettings.lightsUseColorTemperature)c*=Mathf.CorrelatedColorTemperatureToRGB(l.colorTemperature);
  return c;
 }
 // Bounded selection per renderer, including beams that miss the pelvis.
 // Test head, torso and legs and keep alternates when a source is blocked.
 sealed class LightSet {
  const int Count=4, Shortlist=8;
  readonly Light[] best=new Light[Shortlist];
  readonly float[] scores=new float[Shortlist];
  readonly Vector3[] hits=new Vector3[Shortlist];
#if CB_IL2CPP
  readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector4> pos=new(Count),rgb=new(Count),axis=new(Count),facial=new(Count);
#else
  readonly Vector4[] pos=new Vector4[Count],rgb=new Vector4[Count],axis=new Vector4[Count],facial=new Vector4[Count];
#endif
  readonly Light[] current=new Light[Count];
  readonly int[] identities=new int[Count],accepted=new int[Count];
  LampKey primary;
  int revision,scene;
  internal LampKey.Result Projection{get;private set;}
  readonly Vector3[] target=new Vector3[Count],lastPos=new Vector3[Count];
  readonly float[] nextTest=new float[Count];
  int size;
  float refresh=-1;
  Vector3 lastCenter;
  public void Reset(){size=0;refresh=-1;primary=default;Projection=default;}
  static float Score(Vector3 pt,Vector3 source,Vector3 dir,float cone,float invRange){
   var d=MotionMath.Sub(pt,source);float sq=MotionMath.Dot(d,d),r=sq*invRange;
   if(r>=1)return 0;
   if(cone>=0&&MotionMath.Dot(d,dir)+.15f<cone*MathF.Sqrt(sq))return 0;
   return (1-r)*(1-r)/(1+6*r);
  }
  static bool Blocked(Vector3 src,Vector3 dst){
   var d=dst-src;
   return environmentMask!=0&&d.sqrMagnitude>.01f&&Physics.Linecast(src+.035f*d.normalized,dst,environmentMask,QueryTriggerInteraction.Ignore);
  }
  // A blocked strongest sample need not disqualify a lamp. Keep the other
  // lit anchor if it is visible. Never promote a zero-coverage alternate.
  static bool Visible(Light light,Vector3 src,Vector3 center,Vector3 eyes,bool partial,ref Vector3 hit){
   if(!Blocked(src,hit))return true;
   if(!partial)return false;
   float cone=light.type==LightType.Spot?Surroundings.ConeLimit(light):-2;
   var dir=cone>=0?light.transform.forward:default;
   float range=light.range,inv=1/(range*range);
   if((center-hit).sqrMagnitude>.0001f&&LampKey.Coverage(src-center,dir,cone,inv)>0&&!Blocked(src,center)){
    hit=center;return true;
   }
   if((eyes-hit).sqrMagnitude>.0001f&&LampKey.Coverage(src-eyes,dir,cone,inv)>0&&!Blocked(src,eyes)){
    hit=eyes;return true;
   }
   return false;
  }
  Vector3 eyes;
  static Vector3 EyeCenter(Surface s,Vector3 head)=>
   s.eyeL&&s.eyeR?(s.eyeL.position+s.eyeR.position)*.5f:head;
  void Select(Surface s,Vector3 center,int layer,float now,bool partial,out Vector3 upper){
   Array.Clear(scores,0,Shortlist);
   upper=s.head?s.head.position:center+Vector3.up*.36f;
   var mid=s.anchor?s.anchor.position:center;
   var lower=mid-Vector3.up*(s.anchor ? .44f : .37f);
   foreach(var bounds in ActorShadows.LocalLights(now)){
    if(!bounds.Contains(center))continue;
    var l=bounds.source;
    if(!Surroundings.Allowed(l,layer))continue;
    var tr=l.transform;var src=tr.position;float range=l.range;
    var delta=MotionMath.Sub(center,src);
    if(MotionMath.Dot(delta,delta)>(range+1.5f)*(range+1.5f))continue;
    float cone=l.type==LightType.Spot?Surroundings.ConeLimit(l):-2;
    var dir=cone>=0?tr.forward:default;float inv=1/(range*range);
    var hit=center;float k=Score(center,src,dir,cone,inv);
    void Probe(Vector3 sample){float q=Score(sample,src,dir,cone,inv);if(q>k){hit=sample;k=q;}}
    Probe(upper);Probe(mid);Probe(lower);
    if(cone>=0){
     // The strongest point may be on an outstretched hand or at a boot.
     var beam=src+dir*Mathf.Max(0,Vector3.Dot(center-src,dir));
     var offset=beam-center;
     Probe(center+new Vector3(Mathf.Clamp(offset.x,-.62f,.62f),Mathf.Clamp(offset.y,-1.24f,.5f),Mathf.Clamp(offset.z,-.62f,.62f)));
    }
    float value=k*l.intensity*l.color.maxColorComponent;
    if(value<=Math.Max(.002f,scores[Shortlist-1]))continue;
    int j=Shortlist-1;
    while(j>0&&scores[j-1]<value){
     scores[j]=scores[j-1];best[j]=best[j-1];hits[j]=hits[j-1];j--;
    }
    scores[j]=value;best[j]=l;hits[j]=hit;
   }
   size=0;
   // Read eye transforms once, only for a nonempty shortlist. The
   // highlight and the occlusion must sample the same pose.
   if(scores[0]>0)eyes=EyeCenter(s,upper);
   for(int j=0;j<Shortlist&&scores[j]>0&&size<Count;j++){
    var l=best[j];var src=l.transform.position;
    var hit=hits[j];
    if(!Visible(l,src,center,eyes,partial,ref hit)){
     if(TraceSky)TraceLamp(s,l,"BlockedShortlist",default,0);
     continue;
    }
    lastPos[size]=src;target[size]=hit-center;
    current[size]=l;
#if UNITY_6000_5_OR_NEWER || CB_IL2CPP
    identities[size]=l.GetEntityId().GetHashCode();
#else
    identities[size]=l.GetInstanceID();
#endif
    nextTest[size]=now+.075f;size++;
   }
   // Refresh a close beam more often. Reuse the bounded shortlist on
   // additional cameras and glass passes. Light pose and power are live.
   refresh=now+(s.distance<12?.022f:.15f);
  }
  // Older inline PMX receivers apply a second, high-contrast point light
  // after the painted facial shadow. Integrate most of that energy on the
  // head plane. Keep spots pixel-local so a flashlight can cross the face.
  public Vector3 FaceIrradiance(Surface s,int count,float amount){
   Vector3 origin=s.eyeL&&s.eyeR?(s.eyeL.position+s.eyeR.position)*.5f:s.head.position;
   var front=s.head.TransformDirection(Vector3.Cross(s.headRight,s.headUp)).normalized;
   Vector3 sum=Vector3.zero;
   for(int i=0;i<count;i++){
    facial[i]=rgb[i];
    if(axis[i].w>=0)continue;
    Vector3 ray=(Vector3)pos[i]-origin;
    float q=ray.sqrMagnitude*pos[i].w;
    if(q>=1)continue;
    float wrap=Mathf.Clamp01(.55f+.45f*Vector3.Dot(front,ray.normalized));
    float transfer=amount*.91f;
    float power=rgb[i].w*(1-q)*(1-q)/(1+6*q);
    sum+=(Vector3)rgb[i]*(power*transfer*(.055f+.20f*wrap));
    var faceColor=facial[i];faceColor.w*=1-transfer;facial[i]=faceColor;
   }
   return sum;
  }
  // Same lights, occlusion, range and cone as the body. No extra scene scan.
  public void MeasureFace(FaceLighting face,Vector3 at,int count,Vector3 sun,Vector3 solar,
                          CommandBuffer cb,float dt,bool reset,float transition,bool night){
   face.Begin(sun,solar);
   for(int i=0;i<count;i++){
    var ray=(Vector3)pos[i]-at;
    float q=ray.sqrMagnitude*pos[i].w;
    if(q>=1||ray.sqrMagnitude<1e-8f)continue;
    var dir=ray.normalized;
    float edge=axis[i].w;
    float gate=edge<0?1:Mathf.SmoothStep(0,1,Mathf.InverseLerp(edge,Mathf.Lerp(edge,1,.6f),-Vector3.Dot(dir,(Vector3)axis[i])));
    var c=rgb[i];
    face.Add(dir,(Vector3)c*(gate*c.w*(1-q)*(1-q)/(1+6*q)),edge<0);
   }
   face.Write(cb,dt,reset,transition,night);
  }
  public void BindFaceLight(CommandBuffer cb,bool face)=>cb.SetGlobalVectorArray(Colors,face?facial:rgb);
  public void EyeSource(Surface s,int count,bool stable,ref Vector3 key,ref Color tint,ref float level,out float beam){
   beam=0;
   if(count<=0||!s.head)return;
   Strongest(eyes,count,ref key,ref tint,ref level,out beam,stable&&count>1?Projection.id:0);
  }
  public void Strongest(Vector3 pt,int count,ref Vector3 key,ref Color tint,ref float level,out float beam,int owner=0){
   beam=0;
   float best=0,lead=0;
   bool point=false;
   Vector3 held=default;
   Color color=default;
   for(int i=0;i<count;i++){
    var delta=(Vector3)pos[i]-pt;
    float q=delta.sqrMagnitude*pos[i].w;
    if(q>=1||delta.sqrMagnitude<.00001f)continue;
    var dir=delta.normalized;
    float cone=axis[i].w;
    float spot=cone<0?1:Mathf.InverseLerp(cone,Mathf.Lerp(cone,1,.5f),-Vector3.Dot(dir,(Vector3)axis[i]));
    var c=rgb[i];float power=(1-q)*(1-q)*spot*c.w*Mathf.Max(c.x,c.y,c.z)/(1+8*q);
    if(owner!=0&&accepted[i]==owner&&cone<0){
     lead=power;held=dir;color=new Color(c.x,c.y,c.z);
    }
    if(power<=best)continue;
    best=power;key=dir;tint=new Color(c.x,c.y,c.z);point=cone<0;
   }
   if(best>0){
    // Equal point sources can arrive in a different order on the next
    // refresh. Prefer the confirmed projector in a close tie. Never keep
    // energy from the last frame, override a spot, or average opposed rays.
    if(point&&lead>=.98f*best&&lead>0){key=held;tint=color;}
    level=Mathf.Clamp01(level+.36f*best);
    beam=Mathf.InverseLerp(.65f,3.35f,best);
   }
  }
  // Measure broad, visible light only. Narrow cones remain pixel-local.
  public Color Bounce(int count,Vector3 at){
   Color result=Color.black;
   for(int i=0;i<count;i++){
    if(axis[i].w>=0)continue;
    float q=((Vector3)pos[i]-at).sqrMagnitude*pos[i].w;
    if(q>=1)continue;
    float power=rgb[i].w*(1-q)*(1-q)/(1+6*q);
    result+=new Color(rgb[i].x,rgb[i].y,rgb[i].z)*power;
   }
   return result;
  }
  public bool HasFullPoint(int count){
   for(int i=0;i<count;i++)if(axis[i].w<0)return true;
   return false;
  }
  public float BindDye(CommandBuffer cb,int count,float strength){
   if(!(strength>0))return 0;
   bool found=false;
   // The legacy face-light path and unified diffuse tint are mutually
   // exclusive. Reuse the four-vector upload scratch, even under IL2CPP.
   for(int i=0;i<count;i++){
    var diff=DyeDelta(rgb[i]);found|=diff.w>0;facial[i]=diff;
   }
   if(!found)return 0;
   cb.SetGlobalVectorArray(LampDye,facial);
   return Math.Min(.30f,strength);
  }
  public int Write(CommandBuffer cb,Surface s,Vector3 center,int layer,float now,float gain,float shoulder,
                   bool track,float solar,bool sensor){
   Projection=default;
   if(scene!=ActorShadows.SceneRevision){scene=ActorShadows.SceneRevision;Reset();}
   if(gain<=0){Reset();return 0;}
   // A distant main view can be interleaved with a magnified view of the
   // same surface. A culled view has no vote, including no vote to evict.
   // Begin expires stale votes and revalidates occlusion on the next use.
   if(s.distance>=40)return 0;
   bool scanned=revision!=ActorShadows.Revision||now>=refresh||now<refresh-.2f||
    (s.distance<12&&refresh-now>.0221f)||(lastCenter-center).sqrMagnitude>.0225f;
   bool partial=track&&environmentMask!=0;
   var head=center;
   if(scanned){
    revision=ActorShadows.Revision;
    Select(s,center,layer,now,partial,out head);lastCenter=center;
   }else if(size>0){
    if(s.head)head=s.head.position;
    eyes=EyeCenter(s,head);
   }
   if(track)primary.Begin(now);
   else if(!sensor&&s.distance<18)primary=default;
   int count=0;
   for(int i=0;i<size;i++){
    var l=current[i];
    if(!Surroundings.Allowed(l,layer)){refresh=-1;continue;}
    var tr=l.transform;var origin=tr.position;
    var tested=center+target[i];
    bool retest=(track&&!scanned)||now>=nextTest[i]||(lastPos[i]-origin).sqrMagnitude>.0225f;
    if(retest){
     if(!Visible(l,origin,center,eyes,partial,ref tested)){
      if(TraceSky)TraceLamp(s,l,"BlockedRetest",default,0);
      refresh=-1;continue;
     }
     lastPos[i]=origin;nextTest[i]=now+.075f;
    }
    var f=tr.forward;var col=Emitter(l);
    float range=l.range,invRange=1/(range*range);
    float power=Mathf.Min(8,l.intensity)*gain*(1-CharacterDetail.Fade(s.distance,28,40));
    if(shoulder>0){
     power=LightingRig.LampGain(power,Math.Max(col.r,Math.Max(col.g,col.b)),MotionMath.Sub(origin,center),invRange,shoulder);
     if(!(power>0))continue;
    }
    pos[count]=new Vector4(origin.x,origin.y,origin.z,invRange);
    float cone=l.type==LightType.Spot?Surroundings.ConeLimit(l):-2;
    string traceClip=null;
    if(track){
     var toHead=MotionMath.Sub(origin,head);var toChest=MotionMath.Sub(origin,center);
     float energy=power*(.23f*col.r+.68f*col.g+.09f*col.b);
     float a=energy*LampKey.Coverage(toHead,f,cone,invRange);
     float b=energy*LampKey.Coverage(toChest,f,cone,invRange);
     // Reuse the visible ray already tested against the shortlist. The
     // crop is per lamp, so even hair crossing the neck shares one field.
     bool darkEyes=partial&&(tested-eyes).sqrMagnitude>.0001f&&
      (a>0||LampKey.Coverage(origin-eyes,f,cone,invRange)>0)&&Blocked(origin,eyes);
     bool darkBody=partial&&b>0&&(tested-center).sqrMagnitude>.0001f&&Blocked(origin,center);
     if(darkEyes||darkBody){
      if(darkEyes&&darkBody){
       if(TraceSky)TraceLamp(s,l,"BlockedBoth",default,0);
       continue;
      }
      var lit=darkEyes?center:eyes;var dark=darkEyes?eyes:center;
      if(!LampKey.ClipBeam(lit-origin,dark-origin,ref f,ref cone)){
       if(TraceSky)TraceLamp(s,l,"ClipRejected",default,0);
       continue;
      }
      if(TraceSky)traceClip=darkEyes?"AcceptedShieldEyes":"AcceptedShieldBody";
     }else if(a>.025f&&b>.025f){
      var delta=MotionMath.Add(toHead,toChest);
      if(MotionMath.Dot(delta,delta)>.0025f)
       primary.Offer(new LampKey.Sample(identities[i],MotionMath.Normal(delta),a,b));
     }
    }
    if(TraceSky)TraceLamp(s,l,traceClip??(environmentMask==0?"AcceptedNoTest":
     scanned||retest?"AcceptedVisible":"AcceptedCached"),col,power);
    accepted[count]=identities[i];
    axis[count]=new Vector4(f.x,f.y,f.z,cone);
    rgb[count++]=new Vector4(col.r,col.g,col.b,power);
   }
   if(track)Projection=primary.Resolve(solar);
   if(count>0){
    cb.SetGlobalVectorArray(Positions,pos);cb.SetGlobalVectorArray(Directions,axis);cb.SetGlobalVectorArray(Colors,rgb);
   }
   return count;
  }
 }
}
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CharacterBridge {
// Energy and cone changes are never filtered. Only the direction used by
// the two self-shadow maps has an owner, per tracked surface. Use elapsed
// engine time so a second camera cannot count as a second simulation step.
internal struct LampKey {
 internal const float Hold=.1f;
 internal struct Sample {
  internal int id;
  internal float head,chest,score;
  internal Vector3 axis;
  internal Sample(int id,Vector3 axis,float head,float chest){
   this.id=id;this.axis=axis;this.head=head;this.chest=chest;
   // A local highlight on just the chest or just the eyes cannot rotate
   // the whole character. The weaker anchor limits the vote.
   score=Mathf.Min(head,chest);
  }
 }
 internal struct Result {
  internal Vector3 axis;
  internal float strength,head,chest;
  internal int id;
 }
 int current,pending;
 float since,previous;
 Sample owner,first,second;
 internal void Begin(float now){
  if(now<previous||now-previous>.25f)this=default;
  owner=first=second=default;
  previous=now;
 }
 internal void Offer(Sample candidate){
  if(!(candidate.score>.025f&&candidate.score<65504)||candidate.id==0)return;
  if(candidate.id==current)owner=candidate;
  if(candidate.score>first.score){second=first;first=candidate;}
  else if(candidate.score>second.score)second=candidate;
 }
 internal Result Resolve(float solar){
  float competing=Mathf.Max(.042f,solar);
  if(owner.id==0||owner.score<competing*.84f){current=0;owner=default;}
  bool challenge=first.id!=0&&first.id!=current&&first.score>1.2f*Mathf.Max(competing,owner.score);
  if(!challenge)pending=0;
  else if(pending!=first.id){since=previous;pending=first.id;}
  else if(previous-since>=Hold-.00001f){
   current=first.id;pending=0;owner=first;
  }
  Sample selected=current!=0?owner:first;
  if(selected.id==0)return default;
  // Do not select a direction by averaging opposing vectors. Keep a stable
  // axis while lowering the projected shadow's contrast at the crossover.
  var other=selected.id==first.id?second:first;
  float opposing=other.id==0?0:MotionMath.Smooth(.18f,.94f,-MotionMath.Dot(other.axis,selected.axis))
    *MotionMath.Smooth(.50f,.98f,other.score/selected.score);
  return new Result{id=current,axis=owner.axis,head=selected.head,chest=selected.chest,
   strength=(1-.72f*opposing)*Mathf.Lerp(.54f,1,MotionMath.Smooth(.025f,.44f,selected.score))};
 }
 // Split visibility is a single smooth angular cutoff, never a switch per
 // material. The bisector of two rays passes through the emitter. This is
 // an estimate of one occluding edge, not a replacement for a shadow map.
 internal static bool ClipBeam(Vector3 visibleRay,Vector3 hiddenRay,ref Vector3 axis,ref float edge){
  var lit=MotionMath.Normal(visibleRay);
  var dark=MotionMath.Normal(hiddenRay);
  if(!(MotionMath.Dot(lit,lit)>.99f&&MotionMath.Dot(dark,dark)>.99f))return false;
  var diff=MotionMath.Sub(lit,dark);
  float length2=MotionMath.Dot(diff,diff);
  if(!(length2>1e-6f))return false;
  var normal=diff/System.MathF.Sqrt(length2);
  if(edge<0){
   // With edge=0 the existing shader evaluates smoothstep(0,.6,dot).
   // The magnitude is the ramp slope, not an intensity multiplier.
   // The lit anchor reaches full energy. The dark side is exactly zero.
   axis=normal*System.Math.Min(64f,1.2f/System.MathF.Sqrt(length2));
   edge=0;return true;
  }
  // Fit a smaller circular spot inside both the original cone and the
  // visible hemisphere. Rotating outwards without shrinking would leak.
  float side=System.Math.Clamp(MotionMath.Dot(axis,normal),-1,1);
  float radius=System.MathF.Acos(System.Math.Clamp(edge,0,1));
  float offset=System.MathF.Asin(side);
  if(offset>=radius)return true;
  if(offset<=-radius+.0001f)return false;
  float turn=.5f*(radius-offset);
  var inward=MotionMath.Normal(normal-axis*side);
  axis=axis*System.MathF.Cos(turn)+inward*System.MathF.Sin(turn);
  edge=System.MathF.Cos(radius-turn);
  return edge<1;
 }
 internal static float Coverage(Vector3 ray,Vector3 beam,float edge,float invRange){
  float sq=MotionMath.Dot(ray,ray),q=sq*invRange;
  if(!(q<1&&sq>1e-6f))return 0;
  float gate=edge<0?1:MotionMath.Smooth(edge,edge+(1-edge)*.6f,-MotionMath.Dot(ray,beam)/System.MathF.Sqrt(sq));
  return gate*(1-q)*(1-q)/(1+6*q);
 }
}

// Near portraits share the light axes across a body field and a tighter
// head field. Both use the installed role's own caster and receiver passes.
// No scene camera, game shadow atlas, lighting keywords or light settings are modified.
internal sealed class ActorShadows {
 static readonly int Map=Shader.PropertyToID("_CBSelfMap");
 static readonly int Origin=Shader.PropertyToID("_CBSelfOrigin");
 static readonly int AxisX=Shader.PropertyToID("_CBSelfX");
 static readonly int AxisY=Shader.PropertyToID("_CBSelfY");
 public static void ClearKey(CommandBuffer cb)=>cb.SetGlobalVector(LightAxis,Vector4.zero);
 static readonly int LightAxis=Shader.PropertyToID("_CBSelfLight");
 static readonly int FaceFocus=Shader.PropertyToID("_CBFaceFocus");
 public float faceFocus=1;
 static readonly int Options=Shader.PropertyToID("_CBSelfOptions");
 static readonly Vector3 Key=new Vector3(.26f,.40f,1).normalized;
 readonly int pass,pairedPass;
 static readonly int HeadOrigin=Shader.PropertyToID("_CBHeadOrigin");
 bool paired;
 internal bool SeparateFields;
 public bool Available=>pass>=0;
 readonly Dictionary<int,(Light source,float until)> sources=new Dictionary<int,(Light,float)>();
 public float strength=.31f,softness=.56f;
 public Vector3 overrideLight;
 public ActorShadows(Material portrait){
  pass=SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RFloat)?portrait.FindPass("ActorDepth"):-1;
  pairedPass=pass>=0&&SystemInfo.graphicsDeviceType==GraphicsDeviceType.Direct3D11&&SystemInfo.supportsGeometryShaders
   ?portrait.FindPass("CBPairedDepthV1"):-1;
 }
 static float Power(Light l,int layer){
  if(!l||!l.isActiveAndEnabled||l.type!=LightType.Directional||(l.cullingMask&(1<<layer))==0)return 0;
  return l.intensity*l.color.maxColorComponent;
 }
 static readonly List<Light> lights=new List<Light>();
 // Batch fixtures can replay a sequence inside one editor frame. In a
 // player, every view reads the same monotonic frame time.
#if UNITY_EDITOR
 internal static float? ReplayTime;
 internal static float Now=>ReplayTime??Time.unscaledTime;
#else
 internal static float Now=>Time.unscaledTime;
#endif
 internal static int Revision { get; private set; }
 internal static int SceneRevision { get; private set; }
 internal static void ResetLights(){
  lights.Clear();refresh=-1;nearby.Clear();boundsUntil=0;
  unchecked{Revision++;SceneRevision++;}
 }
 // A known item handoff can expose previously pooled emitters. Merge only
 // these few objects, leaving the global fallback scan on its normal budget.
 // All normal layer, occlusion, activity and range checks still apply.
 internal static void TrackEmitters(Transform root){
  if(!root)return;
  bool changed=false;
  var children=root.GetComponentsInChildren<Light>(true);
  for(int i=0;i<children.Length;i++){
   var source=children[i];
   if(!source||(source.type!=LightType.Point&&source.type!=LightType.Spot))continue;
   if(!lights.Contains(source))lights.Add(source);
   changed=true;
  }
  if(changed){boundsUntil=0;unchecked{Revision++;}}
 }
 // Share a conservative range test across skins, cameras and AI. Avoid
 // fetching Unity properties for distant lamps at every beam selection.
 internal readonly struct LampBounds {
  internal readonly Light source;
  readonly Vector3 center;
  readonly float radiusSquared;
  internal LampBounds(Light light){
   source=light;center=light.transform.position;
   // Body extent plus 2 m of motion between samples. The narrow phase
   // still uses live range, pose, cone, mask, intensity and occlusion.
   float radius=light.range+3.5f;
   radiusSquared=radius*radius;
  }
  internal bool Contains(Vector3 point){
   float x=center.x-point.x,y=center.y-point.y,z=center.z-point.z;
   return x*x+y*y+z*z<=radiusSquared;
  }
 }
 static readonly List<LampBounds> nearby=new List<LampBounds>();
 static float boundsUntil;
 internal static List<LampBounds> LocalLights(float now){
  var all=SceneLights();
  if(now>=boundsUntil||now<boundsUntil-.1f){
   nearby.Clear();
   foreach(var light in all){
    if(!light)continue;
    var type=light.type;
    if(type==LightType.Point||type==LightType.Spot)nearby.Add(new LampBounds(light));
   }
   boundsUntil=now+.1f;
  }
  return nearby;
 }
 static float refresh=-1;
 internal static List<Light> SceneLights(){
  float now=Now;
  if(now>=refresh||now<refresh-.25f){
#if UNITY_6000_5_OR_NEWER || CB_IL2CPP
   var active=Object.FindObjectsByType<Light>();
#else
   var active=Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
#endif
   // IL2CPP returns a native reference array. Retain the wrappers once
   // without implicitly allocating another managed array on each poll.
   int count=active.Length;
   lights.Clear();
   if(lights.Capacity<count)lights.Capacity=count+32;
   for(int i=0;i<count;i++)lights.Add(active[i]);
   refresh=now+.24f;
   boundsUntil=0;
  }
  return lights;
 }
 internal Light Sun(int layer)=>Sun(layer,out _);
 Light Sun(int layer,out float power){
  var sun=RenderSettings.sun;
  power=Power(sun,layer);
  if(power>0)return sun;
  // Cache the fallback identity only. Sun intensity, masks and colour can
  // change every frame. Read them once per direction query across IL2CPP.
  float now=Now;
  if(sources.TryGetValue(layer,out var cache)&&now<cache.until){
   power=Power(cache.source,layer);
   return power>0?cache.source:null;
  }
  Light best=null;power=0;
  foreach(var candidate in SceneLights()){
   var value=Power(candidate,layer);
   if(value>power){best=candidate;power=value;}
  }
  sources[layer]=(best,now+1);
  return best;
 }
 internal Vector3 LastAxis{get;private set;}
 internal int LastLamp{get;private set;}
 internal float LastWeight{get;private set;}
 Vector3 Direction(Camera camera,int layer,bool preview,bool studio,Vector3 skyAxis,LampKey.Result local,out float weight){
  LastLamp=0;
  weight=1;
  if(overrideLight.sqrMagnitude>.0001f)return overrideLight.normalized;
  if(studio)return Portrait.lighting.StudioAxis(camera);
  if(preview)return camera.transform.TransformDirection(new Vector3(-Key.x,Key.y,-Key.z));
  if(local.id!=0){LastLamp=local.id;weight=local.strength;return local.axis;}
  var sun=Sun(layer,out float power);
  if(!(power>0)){
   // Retain a diffuse daytime axis at the zero-power limit of the key.
   if(skyAxis.sqrMagnitude>.5f){weight=.38f;return skyAxis;}
   weight=.65f;return Key;
  }
  weight=Mathf.Lerp(.38f,1,Mathf.Clamp01(power*2));
  return -sun.transform.forward;
 }
 public static void Reset(CommandBuffer cb)=>cb.SetGlobalVector(Options,Vector4.zero);
 static readonly int Body=Shader.PropertyToID("_CBBodyDepthRT");
 static readonly int Detail=Shader.PropertyToID("_CBHeadDepthRT");
 public int quality=1;
 public bool Detailed {get;private set;}
 struct Field {
  public int id,size;
  public Vector4 origin,options;
  public Field(int id,int size,Vector3 center,float width,float strength,float softness){
   this.id=id;this.size=size;
   origin=new Vector4(center.x,center.y,center.z,1/width);
   options=new Vector4(strength,softness,size,width/size);
  }
  public void Bind(CommandBuffer cb){
   cb.SetGlobalVector(Origin,origin);
   cb.SetGlobalVector(Options,options);
   cb.SetGlobalTexture(Map,new RenderTargetIdentifier(id));
  }
 }
 Field body,detail;
 bool usingHead;
 public void Select(CommandBuffer cb,bool head){
  if(!Detailed||head==usingHead)return;
  (head?detail:body).Bind(cb);usingHead=head;
 }
 public void Release(CommandBuffer cb){
  Reset(cb);
  cb.SetGlobalTexture(Map,Texture2D.whiteTexture);
  if(Detailed&&!paired)cb.ReleaseTemporaryRT(Detail);
  cb.ReleaseTemporaryRT(Body);
 }
 void Depth(CommandBuffer cb,Field f,SkinnedMeshRenderer skin,Material[] mats){
  int width=paired?2*f.size:f.size;
  cb.GetTemporaryRT(f.id,width,f.size,0,FilterMode.Point,RenderTextureFormat.RFloat,RenderTextureReadWrite.Linear);
  cb.SetGlobalVector(Origin,f.origin);
  cb.SetGlobalVector(Options,f.options);
  cb.SetRenderTarget(f.id);
  cb.SetViewport(new Rect(0,0,width,f.size));
  cb.ClearRenderTarget(false,true,Color.white);
  // Keep every caster: hands and accessories may pass in front of the face.
  for(int i=0;i<mats.Length;i++)cb.DrawRenderer(skin,mats[i],i,paired?pairedPass:pass);
 }
 // Independent per camera and renderer. Store only the resolution decision,
 // never animated depth. Even a stationary face can receive a moving hand.
 internal sealed class Budget {
  bool smallBody,smallHead;
  internal void Reset(){smallBody=smallHead=false;}
  internal int BodySize(int normal,float distance,float pixels){
   smallBody=normal==512&&distance>=6&&pixels>0&&pixels<(smallBody?240:192);
   return smallBody?256:normal;
  }
  internal int HeadSize(int normal,float distance,float pixels){
   smallHead=normal==1024&&distance>=4&&pixels>0&&pixels<(smallHead?112:88);
   return smallHead?512:normal;
  }
 }
 internal int BodyPixels{get;private set;}
 internal int HeadPixels{get;private set;}
 internal int CasterDraws{get;private set;}
 // The basis is invariant under animation until the key direction changes.
 Vector3 lastLight,axisX,axisY;
 bool axesValid;
 void Axes(CommandBuffer cb,Vector3 light){
  if(!axesValid||light.x!=lastLight.x||light.y!=lastLight.y||light.z!=lastLight.z){
   axisX=Vector3.Cross(Mathf.Abs(light.y)>.985f?Vector3.forward:Vector3.up,light).normalized;
   axisY=Vector3.Cross(light,axisX);
   lastLight=light;axesValid=true;
  }
  cb.SetGlobalVector(AxisX,axisX);cb.SetGlobalVector(AxisY,axisY);
 }
 public bool Record(CommandBuffer cb,Camera camera,SkinnedMeshRenderer skin,Transform anchor,
                    bool preview,Material[] mats,Transform eyeL,Transform eyeR,Transform head,Vector3 headUp,
                    float headWidth,int height,float shadowWeight,bool studio,Vector3 skyAxis,
                    Bounds bounds,Budget budget,LampKey.Result local=default,bool magnified=false){
  Detailed=usingHead=false;
  BodyPixels=HeadPixels=CasterDraws=0;
  // The light also drives the Toon pass when the depth fields are disabled.
  var L=Direction(camera,skin.gameObject.layer,preview,studio,skyAxis,local,out float weight);
  LastAxis=L;LastWeight=weight;
  cb.SetGlobalVector(LightAxis,L);
  if(pass<0||strength<=0||shadowWeight<=0||weight<=0){budget?.Reset();return false;}
  bool anchored=anchor,ortho=camera.orthographic;
  var center=anchored?anchor.position:bounds.center;
  var tr=camera.transform;
  var position=tr.position;
  float meters=ortho?0:Vector3.Distance(center,position);
  float distance=magnified&&meters>3?
    CharacterDetail.FocusRange(meters,Vector3.Dot(tr.forward,center-position),camera.projectionMatrix.m11,height):meters;
  if(distance>=18){budget?.Reset();return false;}
  // The lens restores faded fields. Do not promote the whole body atlas
  // along with the detailed head. The ultra tier can still opt in below.
  int size=meters<4?1024:512;
  float scale=anchored?skin.transform.lossyScale.y:1;
  float width=anchored?Mathf.Max(1f,skin.sharedMesh.bounds.size.y*scale*1.43f)
                      :Mathf.Max(.25f,bounds.size.magnitude*1.05f);
  if(!(width>0&&width<100)){budget?.Reset();return false;}
  float fade=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(10,18,distance));
  float power=strength*fade*weight*shadowWeight;
  if(!(power>0)){budget?.Reset();return false;}
  Axes(cb,L);
  bool pair=eyeL&&eyeR;
  bool canDetail=quality>0&&headWidth>0&&pair&&anchored&&distance<6;
  Vector3 eyes=pair&&(faceFocus>0||canDetail)?(eyeL.position+eyeR.position)*.5f:default;
  Vector4 focus=default;
  if(pair&&faceFocus>0){
   Vector3 brow=eyes;
   if(head)brow+=head.rotation*headUp*.045f;
   focus=brow;
   focus.w=faceFocus*(1-CharacterDetail.Fade(distance,3,7));
  }
  cb.SetGlobalVector(FaceFocus,focus);
  if(canDetail){
   float depth=Vector3.Dot(tr.forward,eyes-position);
   scale=Mathf.Abs(scale);
   float pixels=height*.1f*scale*Mathf.Abs(camera.projectionMatrix.m11)/(ortho?1:Mathf.Max(depth,.01f));
   float mix=Mathf.SmoothStep(0,1,Mathf.InverseLerp(64,155,pixels))*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(3,6,distance)));
   if(depth>0&&mix>0&&headWidth*scale<width){
    int resolution=quality>=2&&pixels>240?2048:1024;
    if(quality>=2&&distance<3&&pixels>155)size=2048;
    if(budget!=null)resolution=budget.HeadSize(resolution,meters,pixels);
    detail=new Field(Detail,resolution,Vector3.Lerp(center,eyes,mix),Mathf.Lerp(width,headWidth*scale,mix),power,softness);
    Detailed=true;
    HeadPixels=resolution*resolution;
   }
  }
  if(!Detailed)budget?.HeadSize(0,0,0);
  if(budget!=null&&distance>=6){
   // Use the nearest possible view depth and the whole animated bounds.
   // Off-axis and zoomed subjects must not be demoted by distance alone.
   float radius=bounds.extents.magnitude;
   float nearest=Vector3.Dot(tr.forward,bounds.center-position)-radius;
   float footprint=nearest>0?height*radius*Mathf.Abs(camera.projectionMatrix.m11)/nearest:float.PositiveInfinity;
   size=budget.BodySize(size,distance,footprint);
  }else budget?.BodySize(0,0,0);
  body=new Field(Body,size,center,width,power,softness);
  BodyPixels=size*size;
  paired=Detailed&&!SeparateFields&&pairedPass>=0&&body.size==detail.size;
  if(paired){
   // V1 stores the body and head side by side. Negative w selects
   // the tile. Positive w retains the old world texel size contract.
   body.options.w=-1;detail.options.w=-2;
   detail.id=body.id;
   cb.SetGlobalVector(HeadOrigin,detail.origin);
  }else if(Detailed)Depth(cb,detail,skin,mats);
  CasterDraws=mats.Length*(Detailed&&!paired?2:1);
  Depth(cb,body,skin,mats);
  body.Bind(cb);
  return true;
 }
}
}

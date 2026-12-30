using CharacterBridge;
using System;
using System.IO;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;
public static class CheckHost {
 static void TestAnimationLease(){
  var go=new GameObject("isolated sequence");
  try{
   var animator=go.AddComponent<Animator>();
   foreach(var mode in new[]{AnimatorCullingMode.AlwaysAnimate,AnimatorCullingMode.CullUpdateTransforms,AnimatorCullingMode.CullCompletely}){
    animator.cullingMode=mode;
    using(var a=new PreviewAnimator())
    using(var b=new PreviewAnimator()){
     a.Bind(animator);a.Bind(animator);b.Bind(animator);
     a.Dispose();
     if(animator.cullingMode!=AnimatorCullingMode.AlwaysAnimate)throw new Exception("culled shared source");
    }
    if(animator.cullingMode!=mode)throw new Exception("culling restore "+mode);
   }
   using(var a=new PreviewAnimator()){
    a.Bind(animator);
    animator.cullingMode=AnimatorCullingMode.CullUpdateTransforms;
   }
   if(animator.cullingMode!=AnimatorCullingMode.CullUpdateTransforms)throw new Exception("foreign culling change lost");
  }finally{Object.DestroyImmediate(go);}
  Debug.Log("ANIMATOR PASS visible and hidden host, shared lease, foreign edit, restore");
 }
 static void TestSpeechChannels(Rig rig,Transform head,SkinnedMeshRenderer source){
  var old=source.sharedMesh;
  var skin=rig.Skin;
  int mouth=new FacePose(skin.sharedMesh,rig.P.art.role.performance).channels.Single(c=>c.key=="open").shape;
  float baseline=skin.GetBlendShapeWeight(mouth);
  void Exercise(string label,string[] names){
   var mesh=new Mesh();
   try{
    var delta=new[]{Vector3.zero};
    mesh.vertices=delta;
    foreach(var name in names)mesh.AddBlendShapeFrame(name,100,delta,null,null);
    source.sharedMesh=mesh;
    for(int i=0;i<names.Length;i++)source.SetBlendShapeWeight(i,0);
    if(names.Length==0){
     if(TraderFace.Locate(new[]{source}))throw new Exception("inert head "+label);
     return;
    }
    var face=new TraderFace(source,rig,head);
    int Find(string suffix)=>Array.FindIndex(names,s=>s.EndsWith("_"+suffix,StringComparison.Ordinal));
    int a=Find("A"),closed=Find("M_B_P");
    if(label=="binding"){
     face.BindChannel("A",-1);
     face.BindChannel("A",names.Length);
     face.BindChannel("A",0);
     face.BindChannel("I",0);
     face.BindChannel("M",1);
     a=0;closed=1;
    }
    if(a<0||closed<0||!face.Speech)throw new Exception("incomplete speech rig "+label);
    foreach(int hz in new[]{30,60,120}){
     source.SetBlendShapeWeight(a,80);
     for(int f=0;f<hz/4;f++){face.Restore();face.Apply(1f/hz);}
     if(skin.GetBlendShapeWeight(mouth)<baseline+45)throw new Exception("silent vowel "+label+" "+hz);
     face.Restore();
     source.SetBlendShapeWeight(a,0);
     source.SetBlendShapeWeight(closed,100);
     face.Apply(1f/hz);
     if(Mathf.Abs(skin.GetBlendShapeWeight(mouth)-baseline)>.001f)throw new Exception("failed lip closure "+label);
     face.Restore();
     source.SetBlendShapeWeight(closed,0);
    }
    Debug.Log("CHANNEL PASS "+label+" "+names[a]+" 30/60/120");
   }finally{source.sharedMesh=old;Object.DestroyImmediate(mesh);}
  }
  var masked=new TraderFace(null,rig,head);
  if(masked.Speech || masked.Blink || masked.Look)throw new Exception("masked face reported native weights");
  var spectrum=new SpeechSpectrum();
  var pcm=new float[1024];
  for(int n=0;n<pcm.Length;n++)pcm[n]=.12f*Mathf.Sin(2*Mathf.PI*820*n/48000)+.08f*Mathf.Sin(2*Mathf.PI*1400*n/48000);
  var vowel=spectrum.Analyze(pcm,pcm.Length,48000);
  masked.Dialogue=()=>vowel;
  for(int f=0;f<12;f++){masked.Restore();masked.Apply(1f/60);}
  if(skin.GetBlendShapeWeight(mouth)<=baseline+10 || (masked.Observed&TraderFace.Signal.Speech)==0)throw new Exception("masked speech");
  vowel=default;
  for(int f=0;f<48;f++){masked.Restore();masked.Apply(1f/60);}
  if(Mathf.Abs(skin.GetBlendShapeWeight(mouth)-baseline)>.001f)throw new Exception("masked silence");
  masked.Restore();
  Debug.Log("MASKED PASS synthetic dialogue, silence and restore");
  Exercise("plural",new[]{"ARKIT_Blendshapes.jawOpen","ARKIT_Blendshapes.Phonemes_M_B_P","ARKIT_Blendshapes.Phonemes_A"});
  Exercise("binding",new[]{"speech_0","speech_1","jawOpen"});
  Exercise("bare",new[]{"Phonemes_A","Phonemes_M_B_P"});
  var path=Path.Combine(Environment.GetEnvironmentVariable("CB_OUT"),"scene.log");
  if(File.Exists(path))foreach(var row in File.ReadLines(path)){
   string[] parts=row.Split(new[]{' '},3);
   if(parts.Length==3 && int.TryParse(parts[1],out int count)){
    var names=count==0?Array.Empty<string>():parts[2].Split('|');
    if(names.Length!=count)throw new Exception("invalid scene fixture");
    Exercise(parts[0],names);
   }
  }
 }
 static void TestFace(Rig rig,Transform head,SkinnedMeshRenderer source){
  var old=source.sharedMesh;
  var mesh=new Mesh();
  mesh.vertices=new[]{Vector3.zero};
  var delta=new[]{Vector3.zero};
  string[] names={"eyeBlinkLeft","eyeBlinkRight","eyeLookOutLeft","eyeLookInRight","eyeLookInLeft","eyeLookOutRight","eyeLookUpLeft","eyeLookDownLeft","eyeLookUpRight","eyeLookDownRight","Phoneme_A","Phoneme_M_B_P","Phoneme_O","jawOpen"};
  foreach(var name in names)mesh.AddBlendShapeFrame("ARKIT_Blendshapes."+name,100,delta,null,null);
  source.sharedMesh=mesh;
  var face=new TraderFace(source,rig,head);
  if(!face.Look || !face.Blink || !face.Head || !face.Speech || TraderFace.Locate(new[]{source})!=source)throw new Exception("missing face channel");
  var skin=rig.Skin;
  var pose=new FacePose(skin.sharedMesh,rig.P.art.role.performance);
  int mouth=pose.channels.Single(c=>c.key=="open").shape;
  int left=pose.channels.Single(c=>c.key=="closeL").shape;
  int gaze=skin.sharedMesh.GetBlendShapeIndex(rig.P.art.role.gaze.channels[0]);
  var mapped=rig.P.joints.First(x=>x.driver=="Base HumanHead").source;
  var dst=skin.bones.First(x=>x.name==mapped);
  var start=head.localRotation;
  var baseRotation=dst.rotation;
  float mouthBase=skin.GetBlendShapeWeight(mouth);
  foreach(int hz in new[]{30,60,120}){
   source.SetBlendShapeWeight(0,72);
   source.SetBlendShapeWeight(2,30);source.SetBlendShapeWeight(3,40);
   source.SetBlendShapeWeight(10,86);
   head.localRotation=start*Quaternion.Euler(0,12,0);
   for(int j=0;j<hz;j++){
    face.Restore();face.Apply(1f/hz);
   }
   if(Mathf.Abs(skin.GetBlendShapeWeight(left)-72)>.01f || Mathf.Abs(skin.GetBlendShapeWeight(gaze)-35)>.01f ||
      skin.GetBlendShapeWeight(mouth)<50 || Mathf.Abs(Quaternion.Angle(baseRotation,dst.rotation)-12)>.1f)
       throw new Exception("trader transfer "+hz);
   if(face.Observed!=(TraderFace.Signal.Speech|TraderFace.Signal.Blink|TraderFace.Signal.Gaze|TraderFace.Signal.Head))
       throw new Exception("missing native signal");
   if(source.GetBlendShapeWeight(10)!=86)throw new Exception("source modified");
   face.Restore();
   source.SetBlendShapeWeight(11,100);
   face.Apply(1f/hz);
   if(Mathf.Abs(skin.GetBlendShapeWeight(mouth)-mouthBase)>.01f)throw new Exception("consonant not closed");
   face.Restore();
   source.SetBlendShapeWeight(11,0);
   head.localRotation=start;
   rig.UpdatePose();
  }
  source.sharedMesh=old;
  Object.DestroyImmediate(mesh);
  Debug.Log("TRADER PASS blink, gaze, head, A, MBP, restore, 30/60/120");
 }
 static void TestBoss(Profile p,Transform root,System.Collections.Generic.Dictionary<string,Matrix4x4> rest,
     System.Collections.Generic.Dictionary<string,(Transform,Matrix4x4)> links,SkinnedMeshRenderer face,
     SkinnedMeshRenderer hair,SkinnedMeshRenderer host){
  const string key="Base HumanLCollarbone";
  var collar=links[key].Item1;
  var pelvis=links["Base HumanPelvis"].Item1;
  var copy=new GameObject(key).transform;
  copy.SetParent(collar.parent,false);
  var side=new GameObject("foreign pelvis").transform;
  var alien=new GameObject(key).transform;
  alien.SetParent(side,false);
  var original=face.bones;
  var skins=new[]{face,hair,host};
  face.bones=new[]{collar};hair.bones=new[]{copy};
  bool Rejected(System.Collections.Generic.Dictionary<string,Transform> table){
   try{HostSkeleton.Map(p,root,rest,skins,table);return false;}
   catch(InvalidOperationException e){return e.Message=="Ambiguous skin joint "+key;}
  }
  if(!Rejected(null))throw new Exception("failed to reproduce duplicate collar");
  var body=new System.Collections.Generic.Dictionary<string,Transform>{{pelvis.name,pelvis},{key,alien}};
  if(!Rejected(body))throw new Exception("foreign skeleton accepted");
  body[key]=collar;
  if(HostSkeleton.Map(p,root,rest,skins,body)[key].Item1!=collar)throw new Exception("skeleton table mismatch");
  copy.SetAsFirstSibling();
  body.Remove(key);
  HostSkeleton.AddChain(body,links["Base HumanLUpperarm"].Item1,pelvis);
  if(HostSkeleton.Map(p,root,rest,skins,body)[key].Item1!=collar)throw new Exception("arm ancestry mismatch");
  face.bones=hair.bones=original;
  Object.DestroyImmediate(copy.gameObject);
  Object.DestroyImmediate(side.gameObject);
  Debug.Log("BOSS PASS reproduced ambiguous LCollarbone, native table, arm chain, foreign rig rejected");
 }
 static void TestEquipment(Camera cam,SkinnedMeshRenderer display){
  var torso=new GameObject("torso").transform;
  var go=new GameObject("body");
  go.transform.SetParent(torso,false);
  var part=go.AddComponent<SkinnedMeshRenderer>();
  part.sharedMesh=display.sharedMesh;
  var hat=new GameObject("hat").AddComponent<MeshRenderer>();
  var hidden=new GameObject("foreign hide").AddComponent<MeshRenderer>();
  hidden.forceRenderingOff=true;
  var head=new GameObject("head").AddComponent<SkinnedMeshRenderer>();
  head.gameObject.layer=8;head.sharedMesh=display.sharedMesh;
  var pass=new HostVisibility(new[]{part,head},display,false,torso);
  var gear=new GearVisibility();
  if(pass.Ready(1<<8))throw new Exception("head only");
  part.forceRenderingOff=true;
  if(pass.Ready(-1))throw new Exception("hidden torso");
  part.forceRenderingOff=false;
  head.forceRenderingOff=true;
  if(!pass.Ready(1))throw new Exception("hidden accessory blocked body");
  pass.Commit();
  gear.Hide(cam,new System.Collections.Generic.HashSet<Renderer>{hat,hidden},null);
  if(!hat.forceRenderingOff || !part.forceRenderingOff)throw new Exception("equipment not suppressed");
  gear.Restore();pass.Restore();
  if(hat.forceRenderingOff || !hidden.forceRenderingOff || !head.forceRenderingOff || part.forceRenderingOff)
   throw new Exception("failed camera restore");
  head.forceRenderingOff=false;
  if(!pass.Ready(-1))throw new Exception("mixed AI layers");
  pass.Commit();
  if(!head.forceRenderingOff || !part.forceRenderingOff || hat.forceRenderingOff)throw new Exception("visible gear");
  pass.Restore();
  Object.DestroyImmediate(torso.gameObject);Object.DestroyImmediate(head.gameObject);
  Object.DestroyImmediate(hat.gameObject);Object.DestroyImmediate(hidden.gameObject);
  Debug.Log("GEAR PASS mixed AI layers, hidden torso, worn toggle, camera restore, foreign hide");
 }
 static void TestRaidGrip(Rig rig,Transform wrist,Camera camera){
  var item=new GameObject("held prop").transform;
  var offset=new RenderOffset();
  var tuning=new HandValues();
  var initial=wrist.localRotation;
  float worst=0;
  try{
   foreach(var mode in new[]{HoldMotion.Melee,HoldMotion.Firearm,HoldMotion.Reload,HoldMotion.Inspect,HoldMotion.Throwable}){
    for(int frame=0;frame<15;frame++){
     wrist.localRotation=initial*Quaternion.Euler(0,frame*3,0);
     item.SetPositionAndRotation(wrist.position+wrist.forward*.16f,wrist.rotation);
     var pos=item.position;var rot=item.rotation;
     rig.UpdateInteraction(item,mode,1,.65f,tuning,1f/60,0,MotionContacts.Quality.High);
     if(!rig.HasItemRotation || !rig.MatchesGrip(item))throw new Exception("missing grip "+mode);
     offset.ApplyGrip(camera,item,rig.LocalGripPoint,rig.DisplayGripPoint,rig.ItemRotation,Mathf.Lerp(1,rig.ItemScale,rig.P.ik));
     float error=Vector3.Distance(item.TransformPoint(rig.LocalGripPoint),rig.DisplayGripPoint);
     if(!(error<.0002f))throw new Exception("primary grip drift "+mode+" "+error);
     worst=Mathf.Max(worst,error);
     offset.After(camera);
     if(item.position!=pos || item.localScale!=Vector3.one || Quaternion.Angle(rot,item.rotation)>.1f)
      throw new Exception("held item restore "+mode);
    }
   }
   item.SetParent(wrist,false);
   if(rig.MatchesGrip(item))throw new Exception("released item followed");
   Debug.Log("GRIP PASS melee, firearm, reload, inspect, throwable, parent change, restore, worstMm="+(worst*1000));
  }finally{
   offset.Restore();
   wrist.localRotation=initial;
   Object.DestroyImmediate(item.gameObject);
   rig.UpdatePose();
  }
 }
 static void TestProps(Rig rig,System.Collections.Generic.Dictionary<string,(Transform,Matrix4x4)> links){
  var pelvis=links["Base HumanPelvis"].Item1;
  var root=pelvis.parent;
  var tablet=new GameObject("item_000_tablet").transform;
  tablet.SetParent(root,false);
  var mesh=GameObject.CreatePrimitive(PrimitiveType.Cube);
  mesh.transform.SetParent(tablet,false);
  mesh.transform.localScale=new Vector3(.33f,.014f,.24f);
  var cup=GameObject.CreatePrimitive(PrimitiveType.Cube);
  cup.name="prop_001_cup";
  cup.transform.SetParent(root,false);
  cup.transform.localScale=Vector3.one*.072f;
  var paper=new GameObject("prop_002_newspaper").transform;
  paper.SetParent(root,false);
  var page=new GameObject("paper sibling").AddComponent<SkinnedMeshRenderer>();
  page.transform.SetParent(root,false);
  page.sharedMesh=mesh.GetComponent<MeshFilter>().sharedMesh;
  page.rootBone=paper;
  page.localBounds=new Bounds(Vector3.zero,new Vector3(.20f,.02f,.25f));
  page.gameObject.SetActive(false);
  var chair=GameObject.CreatePrimitive(PrimitiveType.Cube);
  chair.name="prop_000_chair";
  chair.transform.SetParent(root,false);
  var all=links.Values.Select(x=>x.Item1).ToArray();
  var rotations=all.Select(x=>x.localRotation).ToArray();
  try{
   var hands=new Rig.TraderContacts(rig,pelvis);
   if(hands.Count!=3 || !rig.SupportsHands)throw new Exception("prop discovery "+hands.Count);
   var spine=links["Base HumanSpine3"].Item1;
   var shoulderL=links["Base HumanLUpperarm"].Item1;
   var shoulderR=links["Base HumanRUpperarm"].Item1;
   var across=(shoulderR.position-shoulderL.position).normalized;
   var up=(spine.position-pelvis.position).normalized;
   var forward=Vector3.Cross(across,up).normalized;
   void Bend(string side,float sign,float wave){
    var arm=links["Base Human"+side+"Upperarm"].Item1;
    var elbow=links["Base Human"+side+"Forearm1"].Item1;
    var palm=links["Base Human"+side+"Palm"].Item1;
    arm.rotation=Quaternion.FromToRotation(elbow.position-arm.position,-up+forward*.22f+across*sign*.07f)*arm.rotation;
    elbow.rotation=Quaternion.FromToRotation(palm.position-elbow.position,forward*.76f+up*(.40f+wave)-across*sign*.22f)*elbow.rotation;
   }
   tablet.gameObject.SetActive(false);cup.SetActive(false);
   Bend("L",-1,-.6f);Bend("R",1,.4f);
   rig.UpdatePose();hands.Apply();
   Bend("L",-1,.4f);Bend("R",1,-.6f);
   rig.UpdatePose();hands.Apply();
   if(hands.Active!=0 || hands.Motion!=15)throw new Exception("free gesture "+hands.Motion);
   Debug.Log("GESTURE PASS moving both hands without visible props");
   tablet.gameObject.SetActive(true);
   float before=0,after=0;
   for(int f=0;f<24;f++){
    Bend("L",-1,.1f*Mathf.Sin(f*.2f));
    Bend("R",1,.1f*Mathf.Cos(f*.2f));
    rig.UpdatePose();
    var l=hands.NativePalm(true);var r=hands.NativePalm(false);
    tablet.position=(l+r)*.5f;
    tablet.rotation=Quaternion.Euler(25,20,9);
    var saved=tablet.localToWorldMatrix;
    cup.SetActive(false);
    float Distance()=>Vector3.Distance(l,hands.DisplayPalm(true))+Vector3.Distance(r,hands.DisplayPalm(false));
    before+=Distance();
    hands.Apply();
    after+=Distance();
    if(hands.Active!=3 || saved!=tablet.localToWorldMatrix || l!=hands.NativePalm(true) || r!=hands.NativePalm(false))
     throw new Exception("two hand tablet "+hands.Active+" separation "+Vector3.Distance(l,r));
   }
   Debug.Log("PROP both beforeMm="+before*1000/48+" afterMm="+after*1000/48);
   if(!(after<before*.5f))throw new Exception("contact correction insufficient");
   tablet.gameObject.SetActive(false);cup.SetActive(true);
   foreach(bool left in new[]{true,false}){
    Bend(left?"L":"R",left?-1:1,.02f);
    Bend(left?"R":"L",left?1:-1,-.85f);
    rig.UpdatePose();
    var free=hands.DisplayPalm(!left);
    cup.transform.position=hands.NativePalm(left);
    if(Vector3.Distance(hands.NativePalm(!left),cup.transform.position)<.2f)throw new Exception("invalid free hand fixture");
    hands.Apply();
    if(hands.Active!=(left?1:2) || free!=hands.DisplayPalm(!left))throw new Exception("free hand affected "+hands.Active);
   }
   rig.UpdatePose();
   var previous=hands.DisplayPalm(true);
   chair.transform.position=hands.NativePalm(true);
   cup.transform.position=Vector3.one*20;
   hands.Apply();
   if(hands.Active!=0 || previous!=hands.DisplayPalm(true))throw new Exception("release or furniture");
   paper.position=hands.NativePalm(true);
   page.gameObject.SetActive(true);
   hands.Apply();
   if(hands.Active!=1)throw new Exception("sibling paper "+hands.Active+" "+page.bounds);
   Debug.Log("PROP PASS tablet motion, independent hands, sibling paper, hidden prop, chair, release and source unchanged");
  }finally{
   for(int i=0;i<all.Length;i++)all[i].localRotation=rotations[i];
   Object.DestroyImmediate(page.gameObject);Object.DestroyImmediate(paper.gameObject);
   Object.DestroyImmediate(tablet.gameObject);Object.DestroyImmediate(cup);Object.DestroyImmediate(chair);
   rig.UpdatePose();
  }
 }
 public static void Run(){
  TestAnimationLease();
  string game=Environment.GetEnvironmentVariable("CB_GAME");
  string file=Path.Combine(game,"EscapeFromTarkov_Data/StreamingAssets/Windows/assets/content/characters/character/skeleton.bundle");
  var skeleton=AssetBundle.LoadFromFile(file);
  foreach(var path in skeleton.GetAllAssetNames()) Debug.Log("PATH "+path);
  var reference=skeleton.LoadAsset<GameObject>("Assets/Content/Characters/Character/Skeleton.fbx");
  var live=Object.Instantiate(reference);
  live.SetActive(true);
  var bones=live.GetComponentsInChildren<Transform>(true);
  string role=Environment.GetEnvironmentVariable("CB_ROLE")??"Perlica";
  var dir=Path.Combine(game,"SPT_Runtime/user/mods/CharacterBridge.Server/Roles",role,"bundles");
  string key="characterbridge/"+role.ToLowerInvariant()+".bundle";
  var bundle=AssetBundle.LoadFromFile(Path.Combine(dir,key));
  var p=CharacterAsset.Read(bundle,key);
  var prefab=bundle.LoadAllAssets<GameObject>().Single();
  var skin=prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
  var shared=AssetBundle.LoadFromFile(Path.Combine(Environment.GetEnvironmentVariable("CB_RES"),"characterbridge-render.bundle"));
  var shader=CharacterAsset.ResolveRenderer(p,bundle,shared,skin);
  var rest=HostSkeleton.Rest(reference.transform);
  var links=HostSkeleton.Map(p,live.transform,rest);
  if(links.Count!=p.joints.Length) throw new Exception("missing links");
  var host=live.AddComponent<SkinnedMeshRenderer>();
  host.sharedMesh=skin.sharedMesh;
  host.rootBone=links["Base HumanPelvis"].Item1;
  var head=links["Base HumanHead"].Item1;
  var helper=new GameObject(head.name).transform;
  var spine=links["Base HumanSpine3"].Item1;
  SkinnedMeshRenderer Part(int layer,Transform driver){
   var go=new GameObject("Part");
   go.layer=layer;
   go.transform.SetParent(live.transform,false);
   var part=go.AddComponent<SkinnedMeshRenderer>();
   part.rootBone=spine;
   part.sharedMesh=new Mesh{bindposes=new[]{Matrix4x4.identity}};
   part.bones=new[]{driver};
   return part;
  }
  var face=Part(8,head);
  var hair=Part(11,head);
  var sources=new[]{hair,face,host};
  TestBoss(p,live.transform,rest,links,face,hair,host);
  helper.SetParent(head,false);
  links=HostSkeleton.Map(p,live.transform,rest,sources);
  if(links["Base HumanHead"].Item1!=head)throw new Exception("helper selected");
  hair.bones=new[]{helper};
  bool ambiguous=false;
  try{HostSkeleton.Map(p,live.transform,rest,sources);}catch(InvalidOperationException){ambiguous=true;}
  if(!ambiguous)throw new Exception("accepted two weighted heads");
  hair.bones=new[]{head};
  Debug.Log("TARGET "+role+" gaze="+string.Join(",",p.art.role?.gaze?.channels??Array.Empty<string>())+" eyes="+string.Join(",",p.art.role?.performance?.eyes??Array.Empty<string>())+" shapes="+string.Join(",",new FacePose(skin.sharedMesh,p.art.role?.performance).channels.Select(x=>x.key))+" blink="+string.Join(",",Enumerable.Range(0,skin.sharedMesh.blendShapeCount).Select(skin.sharedMesh.GetBlendShapeName).Where(x=>x.ToLowerInvariant().Contains("blink"))));
  Debug.Log("DRIVERS "+string.Join("|",p.joints.Select(x=>x.driver)));
  Color32[] baseline=null;
  var sun=new GameObject("Sun").AddComponent<Light>();sun.type=LightType.Directional;
  RenderSettings.sun=sun;sun.transform.rotation=Quaternion.LookRotation(new Vector3(-.45f,-.7f,-.5f));
  var cam=new GameObject("Camera_inventory").AddComponent<Camera>();
  cam.enabled=false;cam.allowHDR=true;cam.allowMSAA=false;cam.useOcclusionCulling=false;
  cam.fieldOfView=38;cam.nearClipPlane=.03f;cam.renderingPath=RenderingPath.DeferredShading;
  cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.12f,.15f,.19f);
  cam.transform.position=new Vector3(0,1,2.9f);cam.transform.LookAt(new Vector3(0,.88f,0));
  var target=new RenderTexture(480,640,24,RenderTextureFormat.ARGBHalf);target.Create();cam.targetTexture=target;
  var tex=new Texture2D(480,640,TextureFormat.RGB24,false);
  for(int cycle=0;cycle<2;cycle++){
   if(cycle==1)links["Base HumanHead"].Item1.localRotation*=Quaternion.Euler(0,35,0);
   var poses=bones.Select(x=>x.localToWorldMatrix).ToArray();
   using(var rig=new Rig(p,prefab,sources,1,links))
   using(var fx=new Portrait(p,shader)){
    rig.Skin.enabled=false;rig.Skin.updateWhenOffscreen=true;rig.Model.SetActive(true);
    fx.Track(rig.Skin,null);fx.SetPreview(rig.Skin,true);fx.Configure(p.art.gain);
    rig.SetPreview(true);
    if(cycle==0){TestFace(rig,head,face);TestSpeechChannels(rig,head,face);TestEquipment(cam,rig.Skin);}
    var pass=new HostVisibility(sources,rig.Skin,true);
    if(pass.Ready(1<<11))throw new Exception("hair-only camera");
    if(!pass.Ready(1 | 1<<8))throw new Exception("body camera");
    pass.Commit();
    if(hair.forceRenderingOff || !host.forceRenderingOff || !face.forceRenderingOff)throw new Exception("masked skin");
    pass.Restore();
    host.forceRenderingOff=true;
    if(pass.Ready(-1))throw new Exception("overrode hidden host");
    pass.Restore();if(!host.forceRenderingOff)throw new Exception("lost foreign state");
    host.forceRenderingOff=false;
    if(pass.Ready(0))throw new Exception("mask");
    rig.UpdatePose();
    if(!pass.Ready(-1)||!(cycle==0 ? fx.PrepareOverview(cam) : fx.PreparePlayer(cam,null,Portrait.Vision.Visible))) throw new Exception("draw "+fx.Status);
    pass.Commit();
    if(!host.forceRenderingOff||!face.forceRenderingOff||!hair.forceRenderingOff||!rig.Skin.enabled||rig.Skin.gameObject.layer!=0)throw new Exception("ownership");
    cam.Render();RenderTexture.active=target;tex.ReadPixels(new Rect(0,0,480,640),0,0,false);tex.Apply();RenderTexture.active=null;
    File.WriteAllBytes(Path.Combine(Environment.GetEnvironmentVariable("CB_OUT"),role+cycle+".png"),tex.EncodeToPNG());
    var pixels=tex.GetPixels32();
    if(cycle==1 && pixels.Where((pixel,i)=>!pixel.Equals(baseline[i])).Count()<500)throw new Exception("stationary clone");
    baseline=pixels;
    pass.Restore();pass.Restore();
    host.sharedMesh=null;
    if(pass.Intact() || pass.Ready(-1))throw new Exception("changed skin accepted");
    host.sharedMesh=skin.sharedMesh;
    if(host.forceRenderingOff||hair.forceRenderingOff||face.forceRenderingOff||rig.Skin.enabled)throw new Exception("restore");
    if(bones.Where((b,i)=>b.localToWorldMatrix!=poses[i]).Any())throw new Exception("source changed");
   }
  }
  // Raid actors spawn well away from the prefab origin. Test the very first
  // camera on an inactive renderer, before a Unity skinning tick has run.
  var spawn=new Vector3(127,13,-42);
  live.transform.position+=spawn;
  cam.transform.position+=spawn;
  using(var raid=new Rig(p,prefab,sources,1,links))
  using(var fx=new Portrait(p,shader)){
   raid.Skin.enabled=false;raid.Skin.updateWhenOffscreen=true;raid.Model.SetActive(true);
   fx.Track(raid.Skin,null);fx.SetPreview(raid.Skin,false);fx.Configure(p.art.gain);
   var visibility=new HostVisibility(sources,raid.Skin,false,live.transform);
   TestProps(raid,links);
   TestRaidGrip(raid,links["Base HumanRPalm"].Item1,cam);
   raid.UpdateHeldPose(0,0);
   if(!visibility.Ready(-1) || !fx.PreparePlayer(cam,null,Portrait.Vision.Visible))
    throw new Exception("raid camera "+visibility.Status+" "+fx.Status+" bounds="+raid.Skin.bounds+" anchor="+raid.Anchor.position);
   visibility.Commit();
   Portrait.SetLighting(new LightingRig{legacy=true});
   sun.intensity=.001f;
   RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;
   RenderSettings.ambientLight=Color.black;
   float Exposure(bool studio){
    fx.SetPerformanceLight(raid.Skin,studio);
    if(!fx.PreparePlayer(cam,null,Portrait.Vision.Visible))throw new Exception("portrait "+fx.Status);
    cam.Render();RenderTexture.active=target;tex.ReadPixels(new Rect(0,0,480,640),0,0,false);tex.Apply();RenderTexture.active=null;
    File.WriteAllBytes(Path.Combine(Environment.GetEnvironmentVariable("CB_OUT"),role+(studio?"-studio":"-scene")+".png"),tex.EncodeToPNG());
    return tex.GetPixels32().Average(pixel=>(float)pixel.r+pixel.g+pixel.b)/3;
   }
   float scene=Exposure(false),studio=Exposure(true);
   if(!(studio>scene+.1f))throw new Exception("studio lighting did not brighten dark raid");
   Debug.Log("LIGHT "+role+" scene="+scene+" studio="+studio);
   Portrait.SetLighting(null);
   visibility.Restore();
   Debug.Log("RAID PASS first draw away from origin "+raid.Skin.bounds);
  }
  cam.transform.position-=spawn;
  live.transform.position-=spawn;
  Object.DestroyImmediate(helper.gameObject);
  Object.DestroyImmediate(face.gameObject);
  Object.DestroyImmediate(hair.gameObject);
  // Exercise two independent instances, repeated held-pose updates and
  // actor recycling with different numbers of samples per one-second arc.
  var twin=Object.Instantiate(live);
  twin.transform.position+=Vector3.right*2;
  var twinHost=twin.GetComponent<SkinnedMeshRenderer>();
  var twinLinks=HostSkeleton.Map(p,twin.transform,rest);
  using(var still=new Rig(p,prefab,new[]{twinHost},1,twinLinks)){
   var origin=live.transform.position;
   var other=still.Skin.rootBone.position;
   foreach(int hz in new[]{30,60,120}){
    using(var moving=new Rig(p,prefab,new[]{host},1,links)){
     var start=moving.Skin.rootBone.position;
     for(int frame=1;frame<=hz;frame++){
      live.transform.position=origin+Vector3.forward*((float)frame/hz);
      moving.UpdateHeldPose(0,0);
      still.UpdatePose();
      if((still.Skin.rootBone.position-other).sqrMagnitude>1e-7f)throw new Exception("cross talk");
      if((moving.Skin.rootBone.position-start-(live.transform.position-origin)).sqrMagnitude>1e-6f)
       throw new Exception("root drift at "+hz+" Hz");
     }
     live.transform.position=origin;
    }
   }
  }
  Object.DestroyImmediate(twin);
  head.name="missing";
  bool refused=false;
  try{HostSkeleton.Map(p,live.transform,rest);}catch(InvalidOperationException){refused=true;}
  if(!refused)throw new Exception("accepted incomplete host");
  Debug.Log("HOST PASS nested head, ambiguous weights, mixed layers, overview/player, joints="+links.Count+" mask, visibility, restore, animated rebind, skin swap, two hosts, 30/60/120 pose sampling, incomplete host");
 }
}

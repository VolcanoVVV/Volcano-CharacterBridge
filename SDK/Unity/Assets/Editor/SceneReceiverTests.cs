using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using CharacterBridge;
using Object=UnityEngine.Object;

// Batch-mode fixture. Run in an empty test project using -executeMethod SceneReceiverTests.Run.
public static class SceneReceiverTests {
 static void Check(bool state,string key){if(!state)throw new Exception("Light fixture "+key);}
 // Exercise the same client code without any role bundle, UV layout or slot names.
 static void LegacyGuides(Shader body){
  var face=new Material(body);
  var other=new Material(body);
  var materials=new[]{other,face};
  var main=new GameObject("main").AddComponent<Camera>();
  var scope=new GameObject("scope").AddComponent<Camera>();
  main.enabled=scope.enabled=false;
  Portrait.FaceGuides group=null;
  try{
   face.SetFloat("_Face",1);face.SetFloat("_Guide",.6f);face.SetVector("_CBKind",new Vector4(1,0,0,0));
   Portrait.FaceGuides.Bind(ref group,materials,-1,1,null);
   Check(group==null,"ambiguous skin must keep the source guide");
   face.SetVector("_CBEye",new Vector4(1,0,0,0));
   Portrait.FaceGuides.Bind(ref group,materials,4,1,null);
   Check(group==null,"explicit body excluded");
   Portrait.FaceGuides.Bind(ref group,materials,-1,1,new[]{new RoleControl{property="_Guide",slot=0,also=new[]{1}}});
   Check(group==null,"guide owned by artist control");
   Portrait.FaceGuides.Bind(ref group,materials,-1,1,null);
   Check(group!=null,"mixed legacy face accepted");
   for(int f=0;f<120;f++){
    bool firstVisible=(f&1)==0;
    float a=firstVisible?.69f:0,b=firstVisible?0:.69f;
    var primary=group.Select(f,main,a);
    float wet=f/120f;
    face.SetFloat("_Wet",wet);
    Check(ReferenceEquals(primary,group.Select(f,main,b))&&ReferenceEquals(primary,group.Select(f,main,a)),
     "re-recording one view reuses its material");
    var alternate=group.Select(f,scope,b);
    Check(primary[1]!=alternate[1]&&primary[0]==alternate[0],"only the face needs isolation");
    Check(Mathf.Abs(primary[1].GetFloat("_Guide")-.6f*(1-a))<.00001f&&
     Mathf.Abs(alternate[1].GetFloat("_Guide")-.6f*(1-b))<.00001f,"dual camera order and drift");
    Check(Mathf.Abs(alternate[1].GetFloat("_Wet")-wet)<.00001f,"secondary surface state");
   }
   var copy=group.Select(119,scope,.69f)[1];
   group.Release();group=null;
   Check(!copy&&face&&other,"release only owned material");
  }finally{
   group?.Release();
   Object.DestroyImmediate(main.gameObject);Object.DestroyImmediate(scope.gameObject);
   Object.DestroyImmediate(face);Object.DestroyImmediate(other);
  }
 }
 static void LegacyResponse(){
  var black=Color.black;var white=Color.white;
  Check(LightingRig.DaylightShare(1,1,white,1) is >0 and <=.75f,"direct blend budget");
  Check(LightingRig.DaylightShare(0,1,white,1)==0&&LightingRig.DaylightShare(1,0,white,1)==0&&
   LightingRig.DaylightShare(1,1,white,-1)==0&&LightingRig.DaylightShare(1,1,black,1)==0,"no phantom sun");
  float Pane(Color lamp,float solar=0)=>LightingRig.TransparentGain(black,black,white,solar,solar,solar,.115f,.72f,lamp);
  float dark=Pane(black),signal=Pane(Color.red),lamp=Pane(white),day=Pane(black,1);
  Check(dark>0&&dark<.15f&&dark<signal&&signal<lamp&&lamp<day&&day<=1,"transparent response");
  Check(LightingRig.TransparentGain(black,black,white,0,0,0,0,1,black)<.002f,"visibility off");
  float Diffuse(float sky,float access,float roof,float side,float ambient,float sun,out float floor)=>
   LightingRig.DiffuseDeficit(sky,1,access,roof,side,ambient,sun,out floor);
  Check(Diffuse(0,1,1,1,0,0,out float floor)==0&&floor==0,"no sky signal");
  Check(Diffuse(.12f,0,1,0,0,0,out floor)==0&&floor==0,"closed room");
  Check(Diffuse(.12f,1,0,0,.15f,0,out _)==0&&Diffuse(.12f,1,0,0,0,1,out _)==0,"no double lighting");
  float outside=Diffuse(.12f,1,0,0,0,0,out _),edge=Diffuse(.12f,0,.92f,.25f,0,0,out floor);
  Check(edge>0&&edge<outside&&outside<.112f&&floor>0&&floor<=.32f,"verified opening");
  float previous=0;
  foreach(int hz in new[]{30,60,120}){
   float side=0;
   for(int i=0;i<hz;i++)side=LightingRig.Approach(side,.5f,1f/hz,.38f);
   for(int i=0;i<hz/2;i++)side=LightingRig.Approach(side,0,1f/hz,.38f*.36f);
   float fill=Diffuse(.12f,0,.92f,side,0,0,out _);
   Check(fill>0&&fill<edge&&(hz==30||Mathf.Abs(fill-previous)<.00001f),"side transition "+hz);
   previous=fill;
  }
  Debug.Log($"LEGACY LIGHT PASS dark={dark:F3} signal={signal:F3} white={lamp:F3} day={day:F3}");
 }
 public static void LocalKey(){
  foreach(int rate in new[]{30,60,120}){
   var key=new LampKey();
   LampKey.Result Vote(float t,float a,float b,float solar=0){
    key.Begin(t);
    key.Offer(new LampKey.Sample(1,Vector3.left,a,a));
    key.Offer(new LampKey.Sample(2,Vector3.right,b,b));
    key.Offer(new LampKey.Sample(3,Vector3.up,0,9));
    return key.Resolve(solar);
   }
   int n=rate/10;
   for(int i=0;i<n;i++){
    Check(Vote((float)i/rate,1,0).id==0,"brief flash");
    Check(Vote((float)i/rate,1,0).id==0,"second view");
   }
   var first=Vote(.1f,1,0);
   Check(first.id==1&&first.axis==Vector3.left,"acquire "+rate);
   for(int i=1;i<=n*2;i++){
    var same=Vote(.1f+(float)i/rate,1,i%2==0?1.18f:.96f);
    Check(same.id==1&&same.strength<first.strength*.45f,"opposed");
   }
   for(int i=0;i<n;i++)Check(Vote(.4f+(float)i/rate,1,1.3f).id==1,"challenger");
   Check(Vote(.5f,1,1.3f).id==2,"switch "+rate);
   Check(Vote(.51f,1,0).id==0,"blocked");
   Check(Vote(.62f,1,0).id==1,"return");
   Check(Vote(.63f,1,0,2).id==0,"sun");
   Check(Vote(.8f,1,0).id==0&&Vote(.91f,1,0).id==1,"second acquisition");
   Check(Vote(1.4f,1,0).id==0,"gap");
   Check(Vote(.2f,float.NaN,0).id==0,"rewind");
  }
  Check(LampKey.Coverage(Vector3.back,Vector3.forward,.9f,.25f)>0&&
   LampKey.Coverage(Vector3.right,Vector3.forward,.9f,.25f)==0&&
   LampKey.Coverage(Vector3.left,Vector3.forward,-2,1)==0,"range/cone");
  var lit=new Vector3(0,-.2f,1).normalized;
  var dark=new Vector3(0,.2f,1).normalized;
  var axis=Vector3.right;float edge=-2;
  Check(!LampKey.ClipBeam(lit,lit,ref axis,ref edge),"collinear");
  Check(LampKey.ClipBeam(lit,dark,ref axis,ref edge)&&
   LampKey.Coverage(-lit,axis,edge,.02f)>.8f&&LampKey.Coverage(-dark,axis,edge,.02f)==0,"point half-space");
  // The cap of a real spot may shrink, but it must not illuminate an
  // originally unlit direction. Test off-axis and near-tangent cases.
  foreach(float half in new[]{7f,18f,43f,78f})foreach(int tilt in new[]{-75,-30,-5,0,11,42,83}){
   var raw=Quaternion.Euler(tilt,18,0)*Vector3.forward;
   float prior=Mathf.Cos(half*Mathf.Deg2Rad);
   edge=prior;axis=raw;
   if(!LampKey.ClipBeam(lit,dark,ref axis,ref edge)){
    Check(tilt+half<=.1f,"spot rejected with overlap");continue;
   }
   Check(edge>=prior-.00001f&&Mathf.Abs(axis.sqrMagnitude-1)<.0001f,"spot radius");
   for(int t=0;t<2048;t++){
    float y=(t+.5f)/1024-1,r=Mathf.Sqrt(1-y*y);
    var ray=new Vector3(Mathf.Cos(2.399963f*t)*r,y,Mathf.Sin(2.399963f*t)*r);
    if(Vector3.Dot(ray,axis)>edge+.00001f)
     Check(Vector3.Dot(ray,raw)>=prior-.00001f&&ray.y<.00001f,"outside original cone or lit hemisphere");
   }
  }
 }
 public static void Run(){
  LocalKey();
  Check(Application.isBatchMode,"batch only");
  var src=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Portrait.shader");
  var body=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Toon.shader");
  var pass=AssetDatabase.LoadAssetAtPath<Shader>("Assets/SceneReceiver.shader");
  Check(src&&body&&pass&&pass.passCount==7&&pass.isSupported,"supported shaders");
  LegacyResponse();LegacyGuides(body);
  var mat=new Material(body);mat.SetTexture("_View",Texture2D.whiteTexture);
  mat.SetFloat("_ViewMix",0);mat.SetColor("_Color",new Color(.64f,.64f,.64f,1));
  var sphere=GameObject.CreatePrimitive(PrimitiveType.Sphere);
  var mesh=Object.Instantiate(sphere.GetComponent<MeshFilter>().sharedMesh);
  Object.DestroyImmediate(sphere);
  var root=new GameObject("fixture");
  var skin=root.AddComponent<SkinnedMeshRenderer>();
  mesh.bindposes=new[]{Matrix4x4.identity};
  mesh.boneWeights=Enumerable.Repeat(new BoneWeight{boneIndex0=0,weight0=1},mesh.vertexCount).ToArray();
  skin.sharedMesh=mesh;skin.bones=new[]{root.transform};skin.rootBone=root.transform;
  skin.sharedMaterial=mat;skin.updateWhenOffscreen=true;
  var camera=new GameObject("Test eye").AddComponent<Camera>();camera.enabled=false;
  camera.transform.position=Vector3.back*2;camera.fieldOfView=41;
  camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;
  camera.renderingPath=RenderingPath.DeferredShading;camera.allowHDR=false;
  var dest=new RenderTexture(256,256,24);camera.targetTexture=dest;dest.Create();
  var heat=new RenderTexture(256,256,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);heat.Create();
  var read=new CommandBuffer{name="Read thermal input"};
  read.Blit(BuiltinRenderTextureType.GBuffer0,heat);read.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
  camera.AddCommandBuffer(CameraEvent.BeforeForwardAlpha,read);
  var image=new Texture2D(1,1,TextureFormat.RGB24,false);
  Color Center(RenderTexture rt){
   var prev=RenderTexture.active;RenderTexture.active=rt;
   image.ReadPixels(new Rect(128,128,1,1),0,0);image.Apply();RenderTexture.active=prev;
   return image.GetPixel(0,0);
  }
  var torch=new GameObject("Spot").AddComponent<Light>();
  torch.type=LightType.Spot;torch.spotAngle=28;torch.intensity=4;torch.range=6;torch.color=Color.red;
  torch.transform.position=Vector3.back*1.7f;
  var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.transform.position=Vector3.back;
  wall.transform.localScale=new Vector3(1,1,.05f);wall.SetActive(false);
  var wallMat=new Material(Shader.Find("Standard"));wallMat.color=Color.black;
  wall.GetComponent<Renderer>().sharedMaterial=wallMat;
  Portrait.SetLighting(new LightingRig{transition=0});Portrait.SetSunZenith(120);
  Portrait.SetEnvironment(1,1,0,0);
  Portrait.SetSceneReceiver(pass);
  using(var fx=new Portrait(new Profile{root="fixture",studioGain=1},src)){
   fx.Track(skin,null);fx.SetPreview(skin,false);
   var opt=new GameObject("Test scope").AddComponent<Camera>();
   opt.CopyFrom(camera);opt.enabled=false;opt.transform.position=camera.transform.position;
   void Sample(Portrait.Vision mode){
    Check(fx.PrepareCamera(camera,0,0,null,mode),"draw "+mode);
    camera.Render();
   }
   torch.enabled=false;
   Sample(Portrait.Vision.Visible);var dim=Center(dest);
   torch.enabled=true;
   fx.SetPreview(skin,true);fx.Prepare(camera,0,0);fx.SetPreview(skin,false);
   Sample(Portrait.Vision.Visible);var lit=Center(dest);
   Check(fx.LastLocalLights==1&&lit.r>dim.r+.05f&&lit.r>lit.g,"spot response "+dim+" "+lit);
   Check(fx.PrepareCamera(opt,0,0,null,Portrait.Vision.Thermal),"scope");
   Check(camera.GetCommandBuffers(CameraEvent.AfterImageEffects).Length==1&&opt.GetCommandBuffers(CameraEvent.AfterImageEffects).Length==0,"camera isolation");
   Sample(Portrait.Vision.Thermal);var hot=Center(heat);
   Check(hot.r>.08f&&Mathf.Abs(hot.r-hot.g)<.006f,"mono");
   wall.SetActive(true);Sample(Portrait.Vision.Thermal);var hidden=Center(heat);
   Check(hidden.r<hot.r*.25f,"depth occlusion "+hot+" "+hidden);
   wall.SetActive(false);Sample(Portrait.Vision.Night);
   Check(camera.GetCommandBuffers(CameraEvent.AfterGBuffer).Length==0&&camera.GetCommandBuffers(CameraEvent.AfterImageEffects).Length==0,"night route");
   Check(fx.PrepareCamera(camera,256,256,null,Portrait.Vision.Night)&&!fx.CompositeTo(camera,dest,256,256),"SSAA double conversion");
   Sample(Portrait.Vision.Visible);var again=Center(dest);
   Check(Mathf.Abs(again.r-lit.r)<.01f,"restore "+again+" "+lit);
   var batch=new Portrait.Batch();
   int tests=0,peak=0;
   var levels=new[]{Portrait.Vision.Visible,Portrait.Vision.Night,Portrait.Vision.Thermal};
   foreach(int hz in new[]{30,60,120}){
    float a=0;
    for(int i=0;i<hz*2;i++){
     a=LightingRig.Approach(a,1,1f/hz,.38f);
     int eyeMode=i/3%3,scopeMode=(eyeMode+1+i%2)%3;
     void Probe(Camera c,int mode){
      batch.Reset();
      Check(fx.PrepareCamera(c,0,0,batch,levels[mode]),"mode "+mode);
      Check(c.GetCommandBuffers(CameraEvent.AfterImageEffects).Length==(mode==0?1:0),"late command");
      Check(c.GetCommandBuffers(CameraEvent.AfterGBuffer).Length==(mode==2?1:0),"thermal command");
      peak=Math.Max(peak,c.commandBufferCount);
     }
     Probe(camera,eyeMode);Probe(opt,scopeMode);
     opt.Render();camera.Render();tests+=2;
     if(eyeMode==2)Check(Mathf.Abs(Center(heat).r-hot.r)<.005f,"thermal leak");
     if(eyeMode==0)Check(Mathf.Abs(Center(dest).r-lit.r)<.005f,"recovered visible");
     if(i%13==0){fx.Detach(opt);Check(opt.commandBufferCount==0,"removed scope");}
    }
    Check(Mathf.Abs(a-(1-Mathf.Exp(-2/.38f)))<.0001f,"frame rate");
    Debug.Log("SCENE RATE "+hz+" smooth="+a);
   }
   Debug.Log($"SCENE SWITCHES draws={tests} peakBuffers={peak}");
   fx.Detach(opt);Object.DestroyImmediate(opt.gameObject);
   Debug.Log($"SCENE FIXTURE dim={dim} lit={lit} heat={hot} blocked={hidden}");
  }
  camera.RemoveCommandBuffer(CameraEvent.BeforeForwardAlpha,read);read.Release();
  Check(camera.commandBufferCount==0,"camera cleanup");
  Portrait.SetSceneReceiver(null);Portrait.SetEnvironment(0,0,0,0);Portrait.SetLighting(null);
  camera.targetTexture=null;dest.Release();heat.Release();
  foreach(var v in new Object[]{wall,wallMat,root,mesh,mat,torch.gameObject,camera.gameObject,image,dest,heat})Object.DestroyImmediate(v);
  Debug.Log("SCENE FIXTURE PASS");
 }
}

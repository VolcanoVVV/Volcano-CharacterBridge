using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using CharacterBridge;
using Object=UnityEngine.Object;

// The CPU light list is deliberately empty. Any measured red / green
// change must come through the opaque camera's deferred lighting stage.
public static class DeferredLightTests {
 static void Check(bool ok,string what){if(!ok)throw new Exception("Deferred fixture "+what);}
 public static void Run(){
  Check(Application.isBatchMode,"batch only");
  var src=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Editor/IncidentFixture.shader");
  var body=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Toon.shader");
  var pass=AssetDatabase.LoadAssetAtPath<Shader>("Assets/SceneReceiver.shader");
  Check(src&&body&&pass&&!ShaderUtil.ShaderHasError(pass),"sources");
  var mat=new Material(body);mat.SetTexture("_View",Texture2D.whiteTexture);
  mat.SetFloat("_ViewMix",0);mat.SetColor("_Color",new Color(.73f,.73f,.73f,1));
  var primitive=GameObject.CreatePrimitive(PrimitiveType.Sphere);
  var mesh=Object.Instantiate(primitive.GetComponent<MeshFilter>().sharedMesh);
  Object.DestroyImmediate(primitive);
  var root=new GameObject("off-centre subject");
  var skin=root.AddComponent<SkinnedMeshRenderer>();
  mesh.bindposes=new[]{Matrix4x4.identity};
  mesh.boneWeights=Enumerable.Repeat(new BoneWeight{boneIndex0=0,weight0=1},mesh.vertexCount).ToArray();
  skin.sharedMesh=mesh;skin.bones=new[]{root.transform};skin.rootBone=root.transform;
  skin.sharedMaterial=mat;skin.updateWhenOffscreen=true;
  var camera=new GameObject("test primary").AddComponent<Camera>();camera.enabled=false;
  camera.transform.position=new Vector3(-.52f,-.48f,-2.7f);camera.fieldOfView=47;
  camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;
  camera.renderingPath=RenderingPath.DeferredShading;camera.allowHDR=true;camera.allowMSAA=false;
  var dest=new RenderTexture(896,608,24,RenderTextureFormat.ARGBHalf);camera.targetTexture=dest;dest.Create();
  var second=new RenderTexture(512,384,24,RenderTextureFormat.ARGBHalf);second.Create();
  var image=new Texture2D(1,1,TextureFormat.RGBAFloat,false,true);
  Color Center(RenderTexture rt){
   var uv=camera.WorldToViewportPoint(root.transform.position);
   var prev=RenderTexture.active;RenderTexture.active=rt;
   image.ReadPixels(new Rect((int)(uv.x*rt.width),(int)(uv.y*rt.height),1,1),0,0);image.Apply();RenderTexture.active=prev;
   return image.GetPixel(0,0);
  }
  foreach(var l in Object.FindObjectsByType<Light>())l.enabled=false;
  RenderSettings.ambientMode=AmbientMode.Flat;
  RenderSettings.ambientLight=Color.black;
  var torch=new GameObject("native point").AddComponent<Light>();
  torch.type=LightType.Point;torch.intensity=5;torch.range=5;torch.color=Color.red;
  torch.transform.position=Vector3.back*1.12f;
  var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.transform.position=Vector3.back;
  wall.transform.localScale=new Vector3(2,2,.05f);wall.SetActive(false);
  var wallMat=new Material(Shader.Find("Standard"));wallMat.color=Color.black;
  wall.GetComponent<Renderer>().sharedMaterial=wallMat;
  var rig=new LightingRig{transition=0};
  Portrait.SetLighting(rig);Portrait.SetSunZenith(120);
  Portrait.SetEnvironment(1,0,0,0);Portrait.SetSceneReceiver(pass);
  using(var fx=new Portrait(new Profile{root="fixture",studioGain=1},src)){
   fx.SetCompositeContract(0);fx.Track(skin,null);fx.SetPreview(skin,false);
   var batch=new Portrait.Batch{Primary=true};
   void Attached(int count){
    Check(camera.GetCommandBuffers(CameraEvent.BeforeLighting).Length==count&&
      camera.GetCommandBuffers(CameraEvent.AfterLighting).Length==count,"attachment "+count+" "+fx.IncidentStatus);
   }
   Color Draw(bool? native,Portrait.Vision vision=Portrait.Vision.Visible){
    batch.Reset();batch.DeferredOverride=native;
    Check(fx.PreparePlayer(camera,batch,vision),"prepare "+vision+" "+fx.Status);
    Check(fx.LastLocalLights==0,"no CPU lights");
    camera.Render();
    return Center(camera.targetTexture);
   }
   var a=Draw(null);Attached(0);
   Check(fx.LastUnified==1,"uniform baseline");
   batch.CheckRound=1;batch.VerifyIncident=true;
   var red=Draw(true);Attached(1);
   int tile=fx.LastIncidentPixels;
   Check(tile>0&&tile<dest.width*dest.height,"crop "+tile);
   AsyncGPUReadback.WaitAllRequests();
   batch.VerifyIncident=false;
   Draw(true);
   Debug.Log($"DEFERRED base={a} red={red} tile={tile} verified={fx.LastIncidentCheck}");
   Check(fx.LastIncidentCheck>0&&red.r>a.r+.013f&&red.r>red.g+.012f,"red measurement");
   var both=new ResolveArea(200,48,520,220).CoverFlip(608);
   Check(both.left==200&&both.right==520&&both.bottom==48&&both.top==560,"backbuffer cover");
   batch.LocalComposite=false;
   var full=Draw(true);
   Check(fx.LastIncidentPixels==dest.width*dest.height&&Mathf.Abs(full.r-red.r)<.002f,"crop alignment");
   batch.LocalComposite=true;
   fx.Detach(camera);Attached(0);
   camera.transform.position=new Vector3(.52f,.48f,-2.7f);
   var opposite=Draw(true);
   Check(fx.LastIncidentPixels==tile&&Mathf.Abs(opposite.r-red.r)<.012f,"opposite corner "+opposite);
   camera.transform.position=new Vector3(-.52f,-.48f,-2.7f);
   torch.color=Color.green;
   var green=Draw(true);
   Check(green.g>a.g+.013f&&green.g>green.r+.012f,"fresh colour "+green);
   torch.enabled=false;
   var dark=Draw(true);
   Check(Mathf.Abs(dark.r-a.r)+Mathf.Abs(dark.g-a.g)<.012f,"blackout "+dark);
   batch.CheckRound=2;batch.VerifyIncident=true;
   for(int i=0;i<4;i++){Draw(true);AsyncGPUReadback.WaitAllRequests();}
   Check(fx.LastIncidentCheck==0,"darkness must not verify");
   batch.VerifyIncident=false;
   torch.enabled=true;wall.SetActive(true);
   var hiddenA=Draw(false);var hiddenB=Draw(true);
   Check(Mathf.Abs(hiddenA.g-hiddenB.g)<.006f,"wall occlusion");
   wall.SetActive(false);
   camera.targetTexture=second;
   var resize=Draw(true);Attached(1);
   Check(resize.g>resize.r+.01f,"resize "+resize);
   foreach(var cb in camera.GetCommandBuffers(CameraEvent.BeforeLighting))camera.RemoveCommandBuffer(CameraEvent.BeforeLighting,cb);
   var repaired=Draw(true);Attached(1);
   Check(Mathf.Abs(repaired.g-resize.g)<.006f,"repair");
   batch.Primary=false;Draw(true);Attached(0);
   batch.Primary=true;Draw(true,Portrait.Vision.Night);Attached(0);
   Draw(true,Portrait.Vision.Thermal);Attached(0);
   camera.allowHDR=false;Draw(true);Attached(0);
   camera.allowHDR=true;camera.renderingPath=RenderingPath.Forward;Draw(true);Attached(0);
   camera.renderingPath=RenderingPath.DeferredShading;
   batch.UnifiedOverride=false;Draw(true);Attached(0);Check(fx.LastUnified==0,"legacy");
   batch.UnifiedOverride=null;fx.SetPerformanceLight(skin,true);Draw(true);Attached(0);
   fx.SetPerformanceLight(skin,false);fx.SetPreview(skin,true);Draw(true);Attached(0);
   fx.SetPreview(skin,false);rig.deferredExperiment=true;Draw(null);Attached(1);
   rig.deferredExperiment=false;Draw(null);Attached(0);
   camera.targetTexture=dest;
   for(int k=0;k<64;k++){
    bool on=(k&1)!=0;
    Draw(on);Attached(on?1:0);
   }
   Check(fx.LastIncidentCheck==0,"no warmup readback left");
   Debug.Log($"DEFERRED green={green} off={dark} wall={hiddenB} resized={resize} switches=64");
  }
  Check(camera.commandBufferCount==0,"all commands released");
  Portrait.SetSceneReceiver(null);Portrait.SetEnvironment(0,0,0,0);Portrait.SetLighting(null);
  camera.targetTexture=null;dest.Release();second.Release();
  foreach(var v in new Object[]{wall,wallMat,root,mesh,mat,torch.gameObject,camera.gameObject,image,dest,second})Object.DestroyImmediate(v);
  Debug.Log("DEFERRED FIXTURE PASS");
 }
}

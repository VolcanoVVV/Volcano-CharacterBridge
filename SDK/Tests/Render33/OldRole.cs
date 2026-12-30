using System;
using System.IO;
using System.Linq;
using CharacterBridge;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

public static partial class RenderBudgetTests {
 // Exercise a copy of a trusted authoring bundle through both client snapshots.
 public static void OldRole(){
  string output=RenderProof.Start("OldRole");
  var id=Environment.GetEnvironmentVariable("CB_OLD_ROLE");
  Require(!string.IsNullOrEmpty(id)&&System.Text.RegularExpressions.Regex.IsMatch(id,@"\A[A-Za-z][A-Za-z0-9]{1,29}\z"),"role");
  var path=Path.Combine(Environment.GetEnvironmentVariable("CB_GAME"),"SPT_Runtime/user/mods/Volcano-"+id,"bundles/characterbridge",id.ToLowerInvariant()+".bundle");
  Require(File.Exists(path),"isolated copy missing");
  var former=Portrait.ObserveLight;var rtBefore=RenderTexture.active;
  using var resources=new PortraitResources(part=>AssetBundle.LoadFromFile(
   Path.GetFullPath("../Build/ClientResources/characterbridge-"+part.ToLowerInvariant()+".bundle")));
  resources.LoadEyes(error=>throw new InvalidOperationException(error));resources.Activate();
  var style=new PortraitStyle();style.rig.transition=0;style.Apply(resources.Contour,1);
  foreach(var existing in Object.FindObjectsByType<Light>())existing.enabled=false;
  RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=Color.black;
  var sun=new GameObject("Sun").AddComponent<Light>();sun.type=LightType.Directional;sun.intensity=1.1f;
  sun.transform.rotation=Quaternion.LookRotation(new Vector3(-.55f,-.55f,-.75f));RenderSettings.sun=sun;
  Portrait.SetEnvironment(.72f,1,0,0);
  const int size=512;
  var camera=new GameObject("Swatch camera").AddComponent<Camera>();
  camera.enabled=false;camera.allowHDR=true;camera.allowMSAA=false;camera.useOcclusionCulling=false;camera.cullingMask=1<<22;
  camera.fieldOfView=36;camera.nearClipPlane=.05f;camera.renderingPath=RenderingPath.DeferredShading;
  camera.transform.position=new Vector3(0,0,2.9f);camera.transform.LookAt(Vector3.zero);
  camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.085f,.120f,.155f);
  var rt=new RenderTexture(size,size,24,RenderTextureFormat.ARGBHalf);rt.Create();camera.targetTexture=rt;
  var image=new Texture2D(size,size,TextureFormat.RGBA32,false);
#if CB_RENDER32_READER
  const string reader="3.2";
#else
  const string reader="3.3";
#endif
  var shared=AssetBundle.LoadFromFile(Path.GetFullPath("../Build/ClientResources/characterbridge-render.bundle"));
  Require(shared,"shared renderer");
  string outcome="rejected";
  try {
   using var subject=new Subject(id,shared,style);
   subject.Place(0);
   float extent=subject.skin.bounds.extents.magnitude;
   Require(extent>.1f&&extent<7,"bounds: "+extent);
   camera.transform.position=new Vector3(0,0,extent*3.25f);
   var fx=subject.fx;var skin=subject.skin;
   var batch=new Portrait.Batch{Primary=true,UnifiedOverride=true,DeferredOverride=false};
   Portrait.LightReport report=default;
   Portrait.ObserveLight=v=>report=v;
   foreach(bool preview in new[]{false,true}){
    fx.SetPreview(skin,preview);
    batch.Reset();
    Require(fx.PreparePlayer(camera,batch,Portrait.Vision.Visible),"prepare "+id);
    camera.Render();RenderTexture.active=rt;
    image.ReadPixels(new Rect(0,0,size,size),0,0,false);image.Apply(false,false);
    var pixels=image.GetPixels32();
    int coverage=pixels.Count(v=>!v.Equals(pixels[0])&&v.r+v.g+v.b>32);
    File.WriteAllBytes(Path.Combine(output,id+(preview?"-studio":"-world")+".png"),image.EncodeToPNG());
    Require(coverage>size*size/60&&coverage<size*size*.85f,"missing image "+id+" "+coverage);
    Require(pixels.Count(v=>v.r>245&&v.b>245&&v.g<8)<40,"shader error "+id);
    Debug.Log("OLD VIEW "+reader+" "+id+" "+preview+" "+coverage+" "+report.path);
   }
   outcome="rendered";
  } catch(Exception ex) {
   File.WriteAllText(Path.Combine(output,"exception.txt"),ex.ToString());
   if(Environment.GetEnvironmentVariable("CB_EXAMINE_LEGACY")!="1")throw;
   Debug.Log("LEGACY READ FAILED "+reader+" "+id+" "+ex.GetType().Name+" "+ex.Message);
  } finally {
   shared.Unload(true);
   Portrait.ObserveLight=former;RenderTexture.active=rtBefore;RenderSettings.sun=null;camera.targetTexture=null;
   rt.Release();Object.DestroyImmediate(rt);Object.DestroyImmediate(image);Object.DestroyImmediate(camera.gameObject);Object.DestroyImmediate(sun.gameObject);
  }
  File.WriteAllText(Path.Combine(output,"outcome.txt"),reader+" "+id+" "+outcome+"\n");
  Debug.Log("OLD ROLE OBSERVED");
 }
}

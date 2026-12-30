using System;
using System.IO;
using System.Linq;
using CharacterBridge;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
using Timer=System.Diagnostics.Stopwatch;

public static partial class RenderBudgetTests {
 // Identical reader harness in both snapshots. The 3.2 side cannot see new contract fields.
 public static void ReadSwatches(){
  // May run in a minimal reader with no other regression fixtures installed.
  static void Require(bool ok,string why){if(!ok)throw new InvalidOperationException(why);}
  Require(Application.isBatchMode,"batch only");
  string output=RenderProof.Start("ReadSwatches");
  using var csv=new StreamWriter(Path.Combine(output,"packages.csv"));
  csv.WriteLine("role,reader,format,renderer,receiver,reported,optional,gearCentre,loadMs,bindMs,firstSyncMs,repeatSyncMedianMs,meshMaterialTextureBytes,coverage");
  var former=Portrait.ObserveLight;var rtBefore=RenderTexture.active;
  using var resources=new PortraitResources(part=>AssetBundle.LoadFromFile(
   Path.GetFullPath("../Build/ClientResources/characterbridge-"+part.ToLowerInvariant()+".bundle")));
  resources.LoadEyes(error=>throw new InvalidOperationException(error));resources.Activate();
  var style=new PortraitStyle();style.rig.transition=0;style.Apply(resources.Contour,1);
#if !CB_RENDER32_READER
  // This pass compares the established reader contract. The current
  // reader must then pass ShadowStudy with the new filter enabled.
  style.rig.smoothSelfShadow=false;
#endif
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
  try{
   foreach(string root in new[]{"CB_OLD_SAMPLES","CB_NEW_SAMPLES"}){
    string dir=Environment.GetEnvironmentVariable(root);
    Require(!string.IsNullOrEmpty(dir)&&Directory.Exists(dir),"swatches path");
    var shared=AssetBundle.LoadFromFile(Path.Combine(dir,"characterbridge-render.bundle"));Require(shared,"render core");
    try{
     var ids=root=="CB_OLD_SAMPLES"?new[]{"OldStyle","OldShared","NoManifest"}:
      new[]{"SameStyle","NewShared","NewInk","HostReceiver","OptMissing","NeedGear","BadCB103","BadCB104","BadCB105","BadCB107","BadCB108"};
     foreach(var id in ids){
      string reject=id.StartsWith("Bad",StringComparison.Ordinal)?id.Substring(3):
       id=="NeedGear"&&reader=="3.2"?"CB107":null;
      var timer=Timer.StartNew();
      var pack=AssetBundle.LoadFromFile(Path.Combine(dir,id.ToLowerInvariant()+".bundle"));Require(pack,"load "+id);
      GameObject avatar=null;
      try{
       var p=CharacterAsset.Read(pack,CharacterAsset.Key(id));
       avatar=Object.Instantiate(pack.LoadAllAssets<GameObject>().Single());avatar.SetActive(true);
       var skin=avatar.GetComponentInChildren<SkinnedMeshRenderer>(true);skin.enabled=true;skin.gameObject.layer=22;skin.updateWhenOffscreen=true;
       var shader=CharacterAsset.ResolveRenderer(p,pack,shared,skin);
       Require(reject==null,"accepted "+id);
       Require((p.package.packageFormat==0)==(id=="NoManifest"),"legacy selected "+id);
       double load=timer.Elapsed.TotalMilliseconds;
       var mats=skin.sharedMaterials;
       var optional=p.package.unavailable;
       Require(optional.Contains("Missing33")== (id=="OptMissing"),"unknown optional "+id);
       Require(optional.Contains("GearStyle1")== (id=="OptMissing"||id=="NewInk"&&reader=="3.2"),"recipe support "+id);
#if CB_RENDER32_READER
       var look=GearPass.Look.From(mats);
       var recipe=typeof(GearPass).GetMethod("Recipe",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
       var gear=(Vector4)recipe.Invoke(null,new object[]{look.game});
#else
       var look=GearPass.Look.From(mats,p.package);
       var gear=look.Resolve(null);
       Require(look.Resolve("Genshin")==new Vector4(.42f,.085f,.98f,.16f),"manual gear "+id);
#endif
       if(id=="NewInk"||id=="NeedGear")Require(look.game=="Gouache"&&gear==(reader=="3.2"?new Vector4(.49f,.143f,1,.13f):new Vector4(.46f,.108f,.72f,.16f)),"style fallback "+id);
       if(id=="OptMissing")Require(gear==new Vector4(.49f,.143f,1,.13f),"missing recipe");
       var probe=new Material(shader);
       string tag=probe.GetTag("CBSceneResponse",false,"");
       Object.DestroyImmediate(probe);
       Require(id=="HostReceiver"?tag=="":tag=="2","scene path "+id+" "+tag);
       long bytes=Profiler.GetRuntimeMemorySizeLong(skin.sharedMesh)+mats.Sum(m=>Profiler.GetRuntimeMemorySizeLong(m))
        +mats.SelectMany(m=>m.GetTexturePropertyNames().Select(n=>m.GetTexture(n))).Where(t=>t).Distinct().Sum(t=>Profiler.GetRuntimeMemorySizeLong(t));
       timer.Restart();
       using var fx=new Portrait(p,shader);
       fx.SetCompositeContract(0);fx.Track(skin,null);fx.SetPreview(skin,false);style.Apply(fx);
       var batch=new Portrait.Batch{Primary=true,UnifiedOverride=true,DeferredOverride=false};
       Portrait.LightReport report=default;
       Portrait.ObserveLight=v=>report=v;
       double bind=timer.Elapsed.TotalMilliseconds;
       var times=new double[10];
       for(int k=0;k<=times.Length;k++){
        bool preview=k==times.Length;
        if(preview)fx.SetPreview(skin,true);
        timer.Restart();batch.Reset();
        Require(fx.PreparePlayer(camera,batch,Portrait.Vision.Visible),"prepare "+id);
        camera.Render();RenderTexture.active=rt;
        image.ReadPixels(new Rect(0,0,size,size),0,0,false);image.Apply(false,false);
        if(!preview)times[k]=timer.Elapsed.TotalMilliseconds;
        if(!preview&&k!=times.Length-1)continue;
        var pixels=image.GetPixels32();
        int coverage=pixels.Count(v=>!v.Equals(pixels[0])&&v.r+v.g+v.b>32);
        File.WriteAllBytes(Path.Combine(output,id+(preview?"-studio":"-world")+".png"),image.EncodeToPNG());
        Require(coverage>size*size/8&&coverage<size*size*.85f,"missing image "+id+" "+coverage);
        Require(pixels.Count(v=>v.r>245&&v.b>245&&v.g<8)<40,"shader error "+id);
        if(preview)continue;
        Require(report.camera==camera,"missing observation "+id);
        if(id=="HostReceiver")Require(report.path=="SceneReceiver","shared response "+report.path);
        double median=times.Skip(1).OrderBy(x=>x).ElementAt(4);
        string missing=string.Join("+",optional);
        string renderer=CharacterAsset.LocalRenderer(pack)?"local":"core";
        csv.WriteLine(FormattableString.Invariant($"{id},{reader},{p.package.packageFormat},{renderer},{tag},{report.path},{missing},{gear.x:F3},{load:F4},{bind:F4},{times[0]:F4},{median:F4},{bytes},{coverage}"));
        Debug.Log("SWATCH READ "+id+" "+reader+" "+tag+" "+report.path+" "+gear);
       }
      }catch(InvalidDataException ex)when(reject!=null&&ex.Message.StartsWith(reject+" ",StringComparison.Ordinal)){
       csv.WriteLine(id+","+reader+",rejected,,,"+reject+",,,,,,,,");
       Debug.Log("SWATCH REJECT "+id+" "+ex.Message);
      }finally{
       Portrait.ObserveLight=former;
       if(avatar)Object.DestroyImmediate(avatar);pack.Unload(true);csv.Flush();
      }
     }
    }finally{shared.Unload(true);}
   }
  }finally{
   Portrait.ObserveLight=former;RenderTexture.active=rtBefore;RenderSettings.sun=null;camera.targetTexture=null;
   rt.Release();Object.DestroyImmediate(rt);Object.DestroyImmediate(image);Object.DestroyImmediate(camera.gameObject);Object.DestroyImmediate(sun.gameObject);
  }
  Debug.Log("SWATCH READ PASS");
 }
}

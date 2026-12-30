using System;
using System.IO;
using System.Linq;
using CharacterBridge;
using UnityEngine;
using Object=UnityEngine.Object;

public static partial class RenderBudgetTests {
 public static void Scopes(){
  Require(Application.isBatchMode,"batch only");
  string dir=RenderProof.Start("Scopes");
  using var csv=new StreamWriter(Path.Combine(dir,"views.csv"));
  csv.WriteLine("actor,view,meters,fov,height,lens,bodyPx,facePx,submissions,range,simulation");
  using var resources=new PortraitResources(part=>AssetBundle.LoadFromFile(
   Path.GetFullPath("../Build/ClientResources/characterbridge-"+part.ToLowerInvariant()+".bundle")));
  resources.LoadEyes(error=>throw new InvalidOperationException(error));resources.Activate();
  var style=new PortraitStyle();style.rig.transition=0;style.Apply(resources.Contour,1);
  var shared=AssetBundle.LoadFromFile(Path.GetFullPath("../Build/ClientResources/characterbridge-render.bundle"));
  var save=RenderTexture.active;
  Camera View(string name){
   var c=new GameObject(name).AddComponent<Camera>();
   c.enabled=false;c.allowHDR=c.allowMSAA=c.useOcclusionCulling=false;
   c.clearFlags=CameraClearFlags.SolidColor;c.backgroundColor=new Color(.24f,.32f,.44f);
   c.renderingPath=RenderingPath.DeferredShading;c.cullingMask=1<<22;
   return c;
  }
  var main=View("Main");var lens=View("Lens");
  var sun=new GameObject("Switched sun").AddComponent<Light>();sun.type=LightType.Directional;
  sun.transform.rotation=Quaternion.LookRotation(new Vector3(-.35f,-.46f,-.75f));RenderSettings.sun=sun;
  var demand=new OverviewMotion.LensDemand();
  int frame=0;
  var problems=new System.Collections.Generic.List<string>();
  void Test(bool valid,string label){if(!valid)problems.Add(label);}
  try{
   const int layer=1<<22;
   foreach(var id in new[]{"Perlica","Daniya"}){
    using var a=new Subject(id,shared,style);a.Place(0);
    var fx=a.fx;fx.SetPreview(a.skin,false);fx.SetShadows(.5f,.56f,new Vector3(.25f,.52f,1));
    fx.AdaptiveShadows=true;
    var batch=new Portrait.Batch{Transient=true};
    float d=20;
    byte[] Draw(Camera camera,string name,int h,float fov,bool enabled=true,int crop=1){
     var target=new RenderTexture(h*crop,h*crop,24,RenderTextureFormat.ARGB32);
     var image=new Texture2D(h*crop,h*crop,TextureFormat.RGBA32,false);
     target.Create();
     try{
      camera.targetTexture=target;
      camera.rect=crop==1?new Rect(0,0,1,1):new Rect(.25f,.25f,.5f,.5f);
      camera.transform.SetPositionAndRotation(new Vector3(0,0,d),Quaternion.LookRotation(Vector3.back));
      camera.fieldOfView=fov;camera.ResetProjectionMatrix();camera.cullingMask=layer;
      fx.LensShadows=enabled;
      batch.Reset();
      Require(fx.PreparePlayer(camera,batch,Portrait.Vision.Visible),"prepare "+name+" "+fx.Status);
      camera.Render();
      RenderTexture.active=target;
      image.ReadPixels(new Rect(0,0,h*crop,h*crop),0,0,false);image.Apply(false,false);
      var data=image.EncodeToPNG();
      File.WriteAllBytes(Path.Combine(dir,id+"-"+name+".png"),data);
      var range=CharacterDetail.FocusRange(d,d,camera.projectionMatrix.m11,h);
      demand.Observe(camera,++frame);
      var request=demand.Merge(d,camera,a.skin,Vector3.zero,frame);
      csv.WriteLine(FormattableString.Invariant($"{id},{name},{d},{fov},{h},{enabled},{fx.BodyPixels},{fx.HeadPixels},{fx.CasterDraws},{range:F4},{request:F4}"));
      var pixels=image.GetPixels32();Test(pixels.Count(p=>!p.Equals(pixels[0])&&p.g>0)>100,id+" visible "+name);
      // Below 10 m the main view already requests full simulation. The
      // motion budget deliberately bypasses the auxiliary camera there.
      Test(Mathf.Abs(request-(d<10?d:range))<.005f,id+" demand "+name+" "+request);
      return data;
     }finally{
      camera.targetTexture=null;RenderTexture.active=save;target.Release();Object.DestroyImmediate(target);Object.DestroyImmediate(image);
     }
    }
    var normal=Draw(main,"normal",1080,60);
    Test(fx.BodyPixels==0,id+" unaided");
    var original=Draw(lens,"disabled",1080,15,false);
    Test(fx.BodyPixels==0,id+" original clip");
    var zoom=Draw(lens,"scope",1080,15);
    Test(fx.BodyPixels>0&&!original.SequenceEqual(zoom),id+" eye relief");
    Draw(lens,"scopeSmall",540,15);
    Draw(lens,"scopeFace",1080,7);
    Test(fx.HeadPixels>0,id+" face field");
    Draw(lens,"subrectFace",540,7,true,2);
    Test(fx.HeadPixels==0,id+" viewport over-allocation");
    Test(normal.SequenceEqual(Draw(main,"normalAgain",1080,60)),id+" main after zoom");
    Test(zoom.SequenceEqual(Draw(lens,"scopeAgain",1080,15)),id+" zoom after main");
    d=5;
    var close=Draw(main,"close",1080,60);
    Test(close.SequenceEqual(Draw(main,"close32",1080,60,false)),id+" close quality");
    fx.SetPerformanceLight(a.skin,true);
    var stage=Draw(main,"stage32",680,25,false);
    Test(stage.SequenceEqual(Draw(main,"stage",680,25)),id+" performance is not a magnifier");
    fx.SetPerformanceLight(a.skin,false);
    d=20;
    lens.rect=new Rect(0,0,1,1);lens.fieldOfView=15;lens.ResetProjectionMatrix();
    var tmp=new RenderTexture(1080,1080,24);tmp.Create();lens.targetTexture=tmp;
    int n=++frame;
    demand.Observe(lens,n);
    float Read(int f)=>demand.Merge(20,lens,a.skin,Vector3.zero,f);
    Test(Read(n)<5&&Read(n+1)<5&&Read(n+2)==20,id+" view age");
    lens.cullingMask=0;demand.Observe(lens,++n);Test(Read(n)==20,id+" layer");
    lens.cullingMask=layer;lens.transform.rotation=Quaternion.identity;demand.Observe(lens,++n);Test(Read(n)==20,id+" outside");
    lens.transform.rotation=Quaternion.LookRotation(Vector3.back);lens.orthographic=true;demand.Observe(lens,++n);Test(Read(n)==20,id+" ortho");
    lens.orthographic=false;lens.targetTexture=null;tmp.Release();Object.DestroyImmediate(tmp);demand.Clear();
    fx.Detach(main);fx.Detach(lens);
    Test(main.commandBufferCount==0&&lens.commandBufferCount==0,id+" stale camera");
   }
  }finally{
   RenderTexture.active=save;RenderSettings.sun=null;Object.DestroyImmediate(sun.gameObject);
   Object.DestroyImmediate(main.gameObject);Object.DestroyImmediate(lens.gameObject);shared.Unload(true);
  }
  if(problems.Count>0){Debug.Log("SCOPE CHECK "+string.Join(" | ",problems));return;}
  Debug.Log("SCOPE PASS");
 }
}

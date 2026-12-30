using System;
using System.IO;
using System.Linq;
using CharacterBridge;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

public static partial class RenderBudgetTests {
 // Build both readers first. Exercise the shared shader and one embedded style.
 public static void ShadowStudy(){
  // May run in a minimal reader with no other regression fixtures installed.
  static void Require(bool ok,string why){if(!ok)throw new InvalidOperationException(why);}
  Require(Application.isBatchMode,"batch only");
  string output=RenderProof.Start("ShadowStudy");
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
  var baseDir=Environment.GetEnvironmentVariable("CB_NEW_SAMPLES");
  var shared=AssetBundle.LoadFromFile(Path.Combine(baseDir,"characterbridge-render.bundle"));
  try{
   foreach(string id in new[]{"NewShared","NewInk"}){
    var pack=AssetBundle.LoadFromFile(Path.Combine(baseDir,id.ToLowerInvariant()+".bundle"));
    GameObject avatar=null;
    try{
     var p=CharacterAsset.Read(pack,CharacterAsset.Key(id));
     avatar=Object.Instantiate(pack.LoadAllAssets<GameObject>().Single());avatar.SetActive(true);
     var skin=avatar.GetComponentInChildren<SkinnedMeshRenderer>(true);
     skin.enabled=true;skin.gameObject.layer=22;skin.updateWhenOffscreen=true;
     var shader=CharacterAsset.ResolveRenderer(p,pack,shared,skin);
     using var fx=new Portrait(p,shader);
     fx.SetCompositeContract(0);fx.Track(skin,null);fx.SetPreview(skin,false);style.Apply(fx);
     var batch=new Portrait.Batch{Primary=true,UnifiedOverride=true,DeferredOverride=false};
     Portrait.LightReport report=default;
     Portrait.ObserveLight=v=>report=v;
     Color32[] Save(string label,float shadow,float soft){
      fx.SetShadows(shadow,soft);
      for(int k=0;k<2;k++){
       batch.Reset();
       Require(fx.PreparePlayer(camera,batch,Portrait.Vision.Visible),"prep "+id);
       camera.Render();RenderTexture.active=rt;
      }
      image.ReadPixels(new Rect(0,0,size,size),0,0,false);image.Apply(false,false);
      File.WriteAllBytes(Path.Combine(output,id+"-"+label+".png"),image.EncodeToPNG());
      return image.GetPixels32();
     }
     style.rig.smoothSelfShadow=false;var before=Save("base",.31f,.56f);
     var baseDraws=fx.CasterDraws;var basePixels=fx.BodyPixels;
     style.rig.smoothSelfShadow=true;var result=Save("on",.31f,.56f);
     Require(baseDraws==fx.CasterDraws&&basePixels==fx.BodyPixels&&baseDraws>0,"changed budget");
     var reference=Save("off",0,.56f);
     Save("soft",.31f,1f);
     Save("again",.31f,.56f);

     Require(File.ReadAllBytes(Path.Combine(output,id+"-on.png")).SequenceEqual(File.ReadAllBytes(Path.Combine(output,id+"-again.png"))),"repeat "+id);
     // Spatial second difference of the self-shadow factor relative to
     // the very same unshadowed capture. Exclude the ink silhouette and
     // the face swatch. Ignore the material ramp shared by both captures.
     float Rough(Color32[] pixels,int cx,int cy){
      float sum=0;int count=0;
      float Tone(Color32 t)=>t.g+.35f*t.r+.15f*t.b;
      float V(int i)=>Tone(pixels[i])/Mathf.Max(4,Tone(reference[i]));
      for(int dy=-89;dy<=89;dy++)for(int dx=-89;dx<=89;dx++){
       int r=dx*dx+dy*dy;
       if(r>89*89||r<50*50||dx+dy<22)continue;
       int i=cx+dx+size*(511-cy-dy);
       float v=V(i)*2;
       float u=V(i+1)+V(i-1)-v,w=V(i+size)+V(i-size)-v;
       sum+=u*u+w*w;count++;
      }
      return Mathf.Sqrt(sum/count);
     }
     foreach(var pt in new[]{new Vector2Int(151,151),new Vector2Int(151,360),new Vector2Int(360,360)}){
      float oldR=Rough(before,pt.x,pt.y),newR=Rough(result,pt.x,pt.y);
      Debug.Log(FormattableString.Invariant($"EDGE {id} {pt.x} {pt.y} {oldR:F7} {newR:F7} draws={baseDraws} px={basePixels}"));
      Require(oldR>.00001f&&newR<oldR*.85f,"grid reduction "+id+" "+pt);
     }
     var cube=GameObject.CreatePrimitive(PrimitiveType.Cube);
     var original=skin;
     var old=skin.sharedMesh;
     var sphere=GameObject.CreatePrimitive(PrimitiveType.Sphere);
     Mesh merged=new Mesh();
     try{
      var parts=new CombineInstance[old.subMeshCount+1];
      for(int j=0;j<old.subMeshCount;j++)parts[j]=new CombineInstance{mesh=sphere.GetComponent<MeshFilter>().sharedMesh,transform=Matrix4x4.TRS(new Vector3((j%2-.5f)*.76f,(.5f-j/2)*.76f,0),Quaternion.identity,Vector3.one*.72f)};
      parts[old.subMeshCount]=new CombineInstance{mesh=cube.GetComponent<MeshFilter>().sharedMesh,transform=Matrix4x4.TRS(new Vector3(-.38f,-.38f,0)-sun.transform.forward*.63f,Quaternion.identity,new Vector3(.078f,.38f,.098f))};
      merged.CombineMeshes(parts,false);
      var tri=merged.GetTriangles(0).Concat(merged.GetTriangles(old.subMeshCount)).ToArray();
      merged.subMeshCount=old.subMeshCount;merged.SetTriangles(tri,0);
      merged.SetUVs(4,merged.vertices.Select(p=>new Vector4(p.x,p.y,p.z,0)).ToArray());
      merged.bindposes=new[]{Matrix4x4.identity};merged.boneWeights=Enumerable.Repeat(new BoneWeight{weight0=1},merged.vertexCount).ToArray();
      merged.RecalculateBounds();merged.name="ShadowProbe";
      var go=new GameObject("Cast");go.layer=22;
      var other=go.AddComponent<SkinnedMeshRenderer>();other.bones=original.bones;other.rootBone=original.rootBone;
      other.sharedMesh=merged;other.sharedMaterials=original.sharedMaterials;other.updateWhenOffscreen=true;other.localBounds=merged.bounds;
      fx.Untrack(original);original.enabled=false;skin=other;
      var temporary=new Mesh();skin.BakeMesh(temporary);Object.DestroyImmediate(temporary);
      fx.Track(skin,null);fx.SetPreview(skin,false);style.Apply(fx);
      style.rig.smoothSelfShadow=false;
      var shadow0=Save("oldstrip",.31f,.56f);
      style.rig.smoothSelfShadow=true;
      var shadow1=Save("strip",.31f,.56f);
      var clear=Save("stripOff",0,.56f);
      int lost=0,dark=0;
      for(int y=280;y<367;y++)for(int x=296;x<348;x++){
       int i=x+size*(511-y);
       if(clear[i].g-shadow0[i].g<16)continue;
       dark++;
       if(shadow1[i].g>shadow0[i].g+3)lost++;
      }
      Debug.Log($"CAST {id} {dark} lost={lost}");
      Require(dark>100&&lost<dark*.02f,"detached shadow "+id);
      }finally{if(skin!=original){fx.Untrack(skin);Object.DestroyImmediate(skin.gameObject);}skin=original;original.enabled=true;fx.Track(skin,null);fx.SetPreview(skin,false);style.Apply(fx);Object.DestroyImmediate(merged);Object.DestroyImmediate(cube);Object.DestroyImmediate(sphere);}
     for(int k=0;k<12;k++){
      sun.transform.rotation=Quaternion.LookRotation(Quaternion.Euler(0,30*k,0)*new Vector3(-.55f,-.55f,-.75f));
      style.rig.smoothSelfShadow=false;Save("oldangle"+k,.31f,.56f);
      style.rig.smoothSelfShadow=true;Save("angle"+k,.31f,.56f);
     }
     sun.transform.rotation=Quaternion.LookRotation(new Vector3(-.55f,-.55f,-.75f));
     fx.SetPreview(skin,true);Save("studio",.31f,.56f);Save("studioOff",0,.56f);
    }finally{
     Portrait.ObserveLight=former;
     if(avatar)Object.DestroyImmediate(avatar);pack.Unload(true);
    }
   }
   Debug.Log("SHADOW STUDY PASS");
  }finally{
   shared.Unload(true);RenderTexture.active=rtBefore;RenderSettings.sun=null;camera.targetTexture=null;
   rt.Release();Object.DestroyImmediate(rt);Object.DestroyImmediate(image);Object.DestroyImmediate(camera.gameObject);Object.DestroyImmediate(sun.gameObject);
  }
 }
}

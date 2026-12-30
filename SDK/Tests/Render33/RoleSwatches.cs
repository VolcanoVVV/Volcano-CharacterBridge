#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CharacterBridge;
using Joint=CharacterBridge.Joint;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

// Only used in the disposable API fixture. All geometry and textures are generated here.
public static class RoleSwatches {
 const string Renderer="characterbridge-render.bundle";
 static void Check(bool ok,string reason){if(!ok)throw new InvalidDataException(reason);}
 static readonly CBStyleProfile.Part[] Parts={CBStyleProfile.Part.Face,CBStyleProfile.Part.Hair,CBStyleProfile.Part.Cloth,CBStyleProfile.Part.Metal};
 static readonly Color[] Colors={new Color(.97f,.76f,.66f),new Color(.40f,.49f,.70f),new Color(.53f,.72f,.57f),new Color(.81f,.70f,.52f)};
 static Texture2D Texture(string path,Color c,bool linear=false){
  var t=new Texture2D(16,16,linear?TextureFormat.RGBA64:TextureFormat.RGBA32,false,linear){wrapMode=TextureWrapMode.Clamp};
  t.SetPixels(Enumerable.Repeat(c,16*16).ToArray());t.Apply();
  AssetDatabase.CreateAsset(t,path+".asset");return t;
 }
 static Mesh Swatches(){
  var src=GameObject.CreatePrimitive(PrimitiveType.Sphere);
  try{
   var combines=new CombineInstance[Parts.Length];
   for(int j=0;j<combines.Length;j++){
    Vector3 center=new Vector3((j%2-.5f)*.76f,(.5f-j/2)*.76f,0);
    combines[j]=new CombineInstance{mesh=src.GetComponent<MeshFilter>().sharedMesh,transform=Matrix4x4.TRS(center,Quaternion.identity,Vector3.one*.72f)};
   }
   var mesh=new Mesh{name="Surface swatches"};
   mesh.CombineMeshes(combines,false);
   mesh.SetUVs(4,mesh.vertices.Select(p=>new Vector4(p.x,p.y,p.z,0)).ToArray());
   mesh.bindposes=new[]{Matrix4x4.identity};
   mesh.boneWeights=Enumerable.Repeat(new BoneWeight{weight0=1},mesh.vertexCount).ToArray();
   mesh.RecalculateBounds();
   return mesh;
  }finally{Object.DestroyImmediate(src);}
 }
 static AssetBundleBuild Make(string id,string look=null,bool receiver=false,bool missing=false,bool legacy=false,string invalid=null){
  bool local=look!=null;
  string folder="Assets/Output/"+id,recipe="Assets/Recipes/"+id;
  Check(!Directory.Exists(folder)&&!Directory.Exists(recipe),"Fixture already exists "+id);
  Directory.CreateDirectory(folder);Directory.CreateDirectory(recipe);AssetDatabase.Refresh();
  var assets=new List<string>();var names=new List<string>();
  void Address(string path,string name=null){assets.Add(path);names.Add(name??path.ToLowerInvariant());}
  void Json(string path,string text,string name=null){
   File.WriteAllText(path,text);
   AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);Address(path,name);
  }
  var profile=new Profile{id=id,root="head",renderApi=2,scale=1,studioGain=1,ik=1,
   selectors=new[]{"Slot"+id},firstPerson="FP"+id,joints=new[]{new Joint{source="head",driver="head"}},
   chains=Array.Empty<Limb>(),art=new ArtistStyle(),outfit=new Outfit(),blinkKeys=Array.Empty<string>(),secondary=Array.Empty<MotionNode>()};
  profile.Validate();
  Json(folder+"/CharacterProfile.json",JsonUtility.ToJson(profile));
  string toon="Assets/Toon.shader",portrait="Assets/Portrait.shader";
  CBStyleProfile style=null;
  if(local){
   style=ScriptableObject.CreateInstance<CBStyleProfile>();
   style.role=id;style.enabledForBuild=true;
   style.style=CBGameShader.Set(CBStyleProfile.Presets.Single(x=>x.name==look),CBGameShader.Generation.Second);
   style.slots=Parts.Select(part=>new CBStyleProfile.Slot{part=part,name=part.ToString()}).ToArray();
   if(look=="原创/淡彩"){
    style.slots[0].layout=CBStyleProfile.Layout.FacePair;
    style.slots[0].packed=Texture(folder+"/Pair",new Color(.25f,.75f,.90f,.12f),true);
   }
   if(receiver)style.style.sceneLight=false;
   AssetDatabase.CreateAsset(style,CBStyleCompiler.ProfilePath(id));AssetDatabase.SaveAssets();
   CBStyleCompiler.Prepare(id);
   toon=CBStyleCompiler.ShaderPath(id,"Toon");portrait=CBStyleCompiler.ShaderPath(id,"Portrait");
   if(receiver){
    // A fixture for a pre-tag renderer. Remove only the explicit opt-out from an unlit variant.
    string source=File.ReadAllText(portrait);
    const string tag="\"CBSceneResponse\"=\"0\"";
    Check(source.Contains(tag)&&!source.Contains("#define CB_STUDIO_SCENE 1"),"expected opt-out fixture");
    File.WriteAllText(portrait,source.Replace(tag,""));
    AssetDatabase.ImportAsset(portrait,ImportAssetOptions.ForceSynchronousImport);
   }
   Json(RoleSettings.PathFor(id),"{\"version\":1,\"label\":\""+id+"\",\"controls\":[]}");
   Address(toon,"assets/toon.shader");Address(portrait,"assets/portrait.shader");
  }
  var shader=AssetDatabase.LoadAssetAtPath<Shader>(toon);
  var screen=AssetDatabase.LoadAssetAtPath<Shader>(portrait);
  Check(shader&&screen&&!ShaderUtil.ShaderHasError(shader)&&!ShaderUtil.ShaderHasError(screen),"bad paint "+id);
  var materials=new Material[Parts.Length];
  var palette=Texture(folder+"/View",Color.white,true);
  for(int j=0;j<Parts.Length;j++){
   var m=new Material(shader);
   var albedo=Texture(folder+"/Color"+j,Colors[j]);
   m.SetTexture("_MainTex",albedo);m.SetTexture("_Shade",albedo);m.SetTexture("_View",palette);
   m.SetFloat("_ViewMix",0);m.SetFloat("_Dark",.88f);m.SetFloat("_Strength",0);m.SetFloat("_Brightness",1);
   m.SetVector("_SkyPos",new Vector4(.75f,.86f,.7f,0));m.SetVector("_SkyNeg",new Vector4(.54f,.47f,.5f,0));
   if(style)CBStyleCompiler.Apply(m,style,j);
   AssetDatabase.CreateAsset(m,folder+"/"+Parts[j]+".mat");materials[j]=m;
  }
  var go=new GameObject("Avatar");
  try{
   var bone=new GameObject("head").transform;bone.SetParent(go.transform,false);
   var sm=go.AddComponent<SkinnedMeshRenderer>();sm.bones=new[]{bone};sm.rootBone=bone;
   var mesh=Swatches();AssetDatabase.CreateAsset(mesh,folder+"/Mesh.asset");
   sm.sharedMesh=mesh;sm.sharedMaterials=materials;sm.localBounds=mesh.bounds;sm.updateWhenOffscreen=true;
   string path=folder+"/Avatar.prefab";go.SetActive(false);
   Check(PrefabUtility.SaveAsPrefabAsset(go,path),"save prefab "+id);Address(path);
  }finally{Object.DestroyImmediate(go);}
  if(!legacy){
#if !CB_RENDER32_READER
   // Same visual recipe as NewInk. Only the gear capability is required.
   // Exercise the real author path and the old reader's CB107 gate.
   if(id=="NeedGear"){
    var spec=PackageContract.Create(id,new[]{"Portrait",PackageContract.GearFeature});
    spec.gearStyle=new[]{.46f,.108f,.72f,.16f};
    var path=recipe+"/CharacterBridge.json";
    File.WriteAllText(path,JsonUtility.ToJson(spec));
    AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
   }
#endif
   if(missing){
    var spec=PackageContract.Create(id,new[]{"Portrait"});spec.optionalFeatures=new[]{"Missing33","GearStyle1"};
    var path=recipe+"/CharacterBridge.json";File.WriteAllText(path,JsonUtility.ToJson(spec));
    AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
   }
   var descriptor=CBPackageWriter.Write(folder,id,local,local,false,screen);
   if(invalid!=null){
    var spec=PackageContract.Parse(File.ReadAllText(descriptor),id);
    switch(invalid){
     case "CB107":spec.requiredFeatures=new[]{"Portrait","FutureRequired"};break;
     case "CB108":spec.requiredFeatures=new[]{"Portrait","EmbeddedRenderer"};break;
     case "CB104":spec.minimumClient="900.0.0";break;
     case "CB105":spec.renderApi=3;break;
     case "CB103":spec.packageFormat=2;break;
     default:throw new InvalidDataException(invalid);
    }
    File.WriteAllText(descriptor,JsonUtility.ToJson(spec));AssetDatabase.ImportAsset(descriptor,ImportAssetOptions.ForceSynchronousImport);
   }
   Address(descriptor,PackageContract.Address);
  }
  AssetDatabase.SaveAssets();
  return new AssetBundleBuild{assetBundleName=id.ToLowerInvariant()+".bundle",assetNames=assets.ToArray(),addressableNames=names.ToArray()};
 }
 public static void Build(){
  Check(Application.isBatchMode&&Environment.GetEnvironmentVariable("CB_SWATCHES")=="1"&&File.Exists("Assets/Editor/RoleSwatches.cs")&&
    !Directory.Exists("../Profiles")&&!Directory.Exists("../Input"),"Disposable fixture only");
  const string output="../Build/Swatches/";
  Check(!Directory.Exists(output),"Use a fresh test project");
  var list=new List<AssetBundleBuild>{new AssetBundleBuild{assetBundleName=Renderer,assetNames=new[]{"Assets/Toon.shader","Assets/Portrait.shader"}}};
  const string stock="风格化卡通/绝区零";
#if CB_RENDER32_READER
  list.Add(Make("OldShared"));list.Add(Make("OldStyle",stock));list.Add(Make("NoManifest",legacy:true));
#else
  list.Add(Make("SameStyle",stock));list.Add(Make("HostReceiver",stock,receiver:true));
  list.Add(Make("NewInk","原创/淡彩"));list.Add(Make("NewShared"));list.Add(Make("OptMissing",missing:true));
  list.Add(Make("NeedGear","原创/淡彩"));
  foreach(string failure in new[]{"CB103","CB104","CB105","CB107","CB108"})list.Add(Make("Bad"+failure,invalid:failure));
#endif
  Directory.CreateDirectory(output);
  var options=BuildAssetBundleOptions.ChunkBasedCompression|BuildAssetBundleOptions.StrictMode|BuildAssetBundleOptions.ForceRebuildAssetBundle;
#if CB_RENDER32_READER
  var manifest=BuildPipeline.BuildAssetBundles(output,list.ToArray(),options,BuildTarget.StandaloneWindows64);
#else
  var manifest=CBRenderReceipt.Build(output,list.ToArray(),options,out var stages);
#endif
  Check(manifest&&manifest.GetAllDependencies(Renderer).Length==0,"renderer dependencies");
  foreach(var item in list.Skip(1)){
   var deps=manifest.GetAllDependencies(item.assetBundleName);
   Check(deps.SequenceEqual(item.addressableNames.Contains("assets/portrait.shader")?new string[0]:new[]{Renderer}),"role dependencies "+item.assetBundleName);
#if !CB_RENDER32_READER
   var path=item.assetNames.Single(p=>p.EndsWith("/CharacterProfile.json",StringComparison.Ordinal));
   string id=JsonUtility.FromJson<Profile>(File.ReadAllText(path)).id;
   if(id.StartsWith("Bad",StringComparison.Ordinal))continue;
   CBRenderReceipt.Write(output,id,Renderer,deps,stages);
   var receipt=JsonUtility.FromJson<CBRenderReceipt.Report>(File.ReadAllText("../Build/RenderReports/"+id+".json"));
   Check(receipt.slots.Length==4&&receipt.slots.All(x=>x.triangles>0)&&receipt.passes.Length>=2&&receipt.bundleSHA256.Length==64,id+" receipt");
   if(id=="NewInk")Check(receipt.optional.Contains("GearStyle1")&&receipt.slots[0].layout==10&&receipt.slots[0].directionalFace&&
     receipt.slots[0].fieldFormat=="R16G16B16A16_UNorm"&&receipt.receiver=="inline","new recipe");
   if(id=="HostReceiver")Check(receipt.receiver=="shared","missing receiver");
   if(id=="NeedGear")Check(receipt.required.Contains("GearStyle1")&&!receipt.optional.Contains("GearStyle1"),"required gear");
   if(id=="OptMissing")Check(receipt.unavailable.Contains("GearStyle1")&&receipt.unavailable.Contains("Missing33"),"optional availability");
#endif
  }
  Debug.Log("SWATCH EXPORT PASS");
 }
}
#endif

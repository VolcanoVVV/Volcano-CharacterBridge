using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using CharacterBridge;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;
using Object=UnityEngine.Object;

// Observes the last SDK build callback. Never strips variants and never edits a loaded asset.
// These are stage compilation inputs, not resident shader programs or GPU timing.
internal sealed class CBRenderReceipt:IPreprocessShaders {
 [Serializable] internal sealed class Stage {
  public string shader,pass,stage,target;
  public int inputs;
 }
 [Serializable] internal sealed class Slot {
  public int index,triangles,feature,layout,inkZone,rain,performanceKind;
  public string name,authorPart,fieldFormat,receiver,draw,depth,ink;
  public bool directionalFace,negativeGuideCandidate,castsActorDepth,veilDepth,fibreShell;
  public string[] keywords;
 }
 [Serializable] internal sealed class Report {
  public int schema=1;
  public string id,bundleSHA256,rendererSHA256,roleVersion,sdkVersion,minimumClient,unity,renderer,portrait,toon;
  public long bundleBytes;
  public int renderApi;
  public string portraitComposite;
  public string[] dependencies,required,optional,unavailable,passes,tags;
  public string receiver,shadowFallback,gearFallback,fieldFallback,variantSource;
  public Stage[] stages;
  public Slot[] slots;
 }
 static List<Stage> collecting;
 public int callbackOrder=>int.MaxValue;
 public void OnProcessShader(Shader shader,ShaderSnippetData snippet,IList<ShaderCompilerData> data){
  var current=collecting;
  if(current==null||!shader||!shader.name.StartsWith("CharacterBridge/",StringComparison.Ordinal))return;
  foreach(var group in data.GroupBy(x=>x.shaderCompilerPlatform))
   current.Add(new Stage{shader=shader.name,pass=snippet.passName,stage=snippet.shaderType.ToString(),target=group.Key.ToString(),inputs=group.Count()});
 }
 internal static AssetBundleManifest Build(string output,AssetBundleBuild[] builds,BuildAssetBundleOptions options,out Stage[] stages){
  if(collecting!=null)throw new InvalidOperationException("Nested role build");
  collecting=new List<Stage>();
  try{
   var manifest=BuildPipeline.BuildAssetBundles(output,builds,options,BuildTarget.StandaloneWindows64);
   stages=collecting.OrderBy(x=>x.shader).ThenBy(x=>x.pass).ThenBy(x=>x.stage).ThenBy(x=>x.target).ToArray();
   return manifest;
  }finally{collecting=null;}
 }
 static string Hash(string path){
  using(var input=File.OpenRead(path))using(var sha=SHA256.Create())
   return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","");
 }
 static string Tag(Material m,string tag)=>m.GetTag(tag,false,"");
 static float Prop(Material m,string prop)=>m.HasProperty(prop)?m.GetFloat(prop):0;
 static Vector4 Vec(Material m,string prop)=>m.HasProperty(prop)?m.GetVector(prop):Vector4.zero;
 static readonly string[] Tags={"CBGameShader","CBComposite","CBInkProvider","CBActorProbes","CBSceneResponse","CBLighting","CBScene31","CBLightModule",
  "CBLightRig","CBFaceProvider","CBFaceShadow","CBFaceLighting","CBWeather","CBRainModule","CBRest","CBVisibility","CBEnvironment"};
 static Slot Inspect(int index,Material src,Shader shader,Report receipt,Profile profile,CBStyleProfile.Slot author){
  var m=new Material(shader);
  try{
   m.CopyPropertiesFromMaterial(src);
   int feature=Mathf.RoundToInt(Prop(m,"_CBFeatureRole")),rain=Mathf.RoundToInt(Prop(m,"_RainMaterial"));
   int zone=Mathf.RoundToInt(Vec(m,"_CBStrokeStyle").x);
   bool glass=Prop(m,"_RainMaterial")==6&&m.FindPass("GlassPortrait")>=0;
   bool brow=feature>=1&&feature<=6&&m.FindPass("BrowFeatures")>=0&&m.FindPass("BrowLayers")>=0;
   bool veil=m.HasProperty("_CBEyeWindow")&&(brow&&feature==6||Vec(m,"_CBEyeWindow").w>0||Vec(m,"_CBVeilUV").z>0)
    &&m.FindPass("SoftVeil")>=0&&m.FindPass("VeilDepth")>=0;
   bool fibre=m.HasProperty("_EF31Detail")&&(Vec(m,"_EF25Layout").x==8||Prop(m,"_EF31Fibre")>.5f)&&
    Vec(m,"_EF31Detail").w>0&&Vec(m,"_EF30Material").z>0&&m.FindPass("FibreShell")>=0;
   var outline=profile.art.role?.outline;
   bool custom=outline!=null&&m.FindPass(outline.pass)>=0;
   bool ink=!custom&&zone>=1&&zone<=7&&m.FindPass("ArtInkGuide")>=0&&m.FindPass("ArtInkTrace")>=0;
   int kind=-1;
   var layers=profile.art.role?.performance?.surfaces;
   if(layers!=null)foreach(var layer in layers)if(layer.slot==index){kind=layer.kind;break;}
   var packed=m.HasProperty("_CBPacked")?m.GetTexture("_CBPacked"):null;
   bool line=Vec(m,"_CBLineColor").w>0&&m.FindPass("TintedContour")>=0;
   return new Slot{index=index,name=src.name,authorPart=author?.part.ToString()??"unclassified",performanceKind=kind,
    feature=feature,rain=rain,layout=Mathf.RoundToInt(Vec(m,"_CBMapOptions").x),fieldFormat=packed?packed.graphicsFormat.ToString():"",
    directionalFace=Vec(m,"_CBPart").x>.5f&&Vec(m,"_CBPaintMode").z>0,keywords=src.shaderKeywords,
    receiver=glass&&receipt.receiver=="shared"?Tag(m,"CBLightRig")=="1"?"shared rig before blend (unified)":"material (no opaque relight)":receipt.receiver,
    draw=glass?(m.FindPass("GlassPortraitBack")>=0?"glass back + front":"glass front"):brow?(feature==6?"fringe":"feature"):"body",
    depth=glass?"post-opaque blend":veil?"body + veil":"body",veilDepth=veil,fibreShell=fibre,
    ink=glass?"post-ink":custom?outline.pass:ink?"ArtInk":line?"TintedContour":"host eligibility at bind",
    inkZone=zone,negativeGuideCandidate=zone==8||kind==3||feature>=1&&feature<=5||Vec(m,"_CBPaintMode").y>.5f,
    castsActorDepth=m.FindPass("ActorDepth")>=0};
  }finally{Object.DestroyImmediate(m);}
 }
 internal static Report Read(string id,AssetBundle bundle,AssetBundle shared,string bundleFile,string sharedFile,
                             string[] dependencies,Stage[] stages,CBStyleProfile style=null){
  var profile=CharacterAsset.Read(bundle,CharacterAsset.Key(id));
  if(profile.id!=id)throw new InvalidDataException("Role ID mismatch "+id);
  var contract=profile.package;
  bool local=CharacterAsset.LocalRenderer(bundle);
  var prefab=bundle.LoadAsset<GameObject>("assets/output/"+id.ToLowerInvariant()+"/avatar.prefab");
  if(!prefab)throw new InvalidDataException("Missing packaged avatar "+id);
  var skin=prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
  var shader=CharacterAsset.ResolveRenderer(profile,bundle,shared,skin);
  var screen=new Material(shader);
  try{
   if(screen.FindPass("VisiblePortrait")!=0||screen.FindPass("CompositePortrait")!=1||!screen.HasProperty("_Fabric"))
    throw new InvalidDataException("Render API 2 pass order "+id);
   var materials=skin.sharedMaterials;
   string version=Tag(screen,"CBSceneResponse");
   string roleHash=Hash(bundleFile);
   var r=new Report{id=id,roleVersion=contract.version,sdkVersion=contract.sdkVersion,minimumClient=contract.minimumClient,
    bundleSHA256=roleHash,rendererSHA256=local?roleHash:Hash(sharedFile),bundleBytes=new FileInfo(bundleFile).Length,
    unity=Application.unityVersion,renderer=local?"embedded":"shared",dependencies=dependencies,renderApi=contract.renderApi,
    portraitComposite=contract.portraitComposite,
    portrait=shader.name,toon=materials[0].shader.name,required=contract.requiredFeatures,optional=contract.optionalFeatures,unavailable=contract.unavailable,
    receiver=version=="2"?"inline":version=="0"?"opt-out":"shared",
    passes=Enumerable.Range(0,screen.passCount).Select(i=>i+" "+screen.GetPassName(i)).ToArray(),
    tags=Tags.Select(t=>t+"="+Tag(screen,t)).ToArray(),
    shadowFallback=screen.FindPass("ActorDepth")<0?"no ActorDepth":screen.FindPass("CBPairedDepthV1")<0?"separate":"paired on eligible D3D11 views, else separate",
    fieldFallback=Tag(screen,"CBFaceShadow")=="2"?"shared plane when field absent, subject to face provider":"material-specific",
    gearFallback=PackageContract.ValidGear(contract.gearStyle)?"manual > GearStyle1 > legacy key > neutral":"manual > legacy key > neutral",
    slots=new Slot[materials.Length]};
   r.stages=stages.Where(x=>x.shader==r.toon||x.shader==r.portrait).ToArray();
   r.variantSource=r.stages.Length>0?"IPreprocessShaders stage inputs (not runtime residency)":"unavailable or cached";
   for(int i=0;i<materials.Length;i++){
    var slot=style&&style.slots!=null&&i<style.slots.Length?style.slots[i]:null;
    r.slots[i]=Inspect(i,materials[i],shader,r,profile,slot);
    r.slots[i].triangles=checked((int)(skin.sharedMesh.GetIndexCount(i)/3));
   }
   return r;
  }finally{Object.DestroyImmediate(screen);}
 }
 internal static void Write(string output,string id,string library,string[] dependencies,Stage[] stages){
  string file=Path.GetFullPath(Path.Combine(output,id.ToLowerInvariant()+".bundle")),common=Path.GetFullPath(Path.Combine(output,library));
  AssetBundle bundle=null,shared=null;
  try{
   if(dependencies.Length!=0){
    shared=AssetBundle.LoadFromFile(common);
    if(!shared)throw new InvalidDataException("Cannot read shared renderer "+id);
   }
   bundle=AssetBundle.LoadFromFile(file);
   if(!bundle)throw new InvalidDataException("Cannot read role for render audit "+id);
   var report=Read(id,bundle,shared,file,common,dependencies,stages,CBStyleCompiler.Active(id));
   var dir="../Build/RenderReports";
   Directory.CreateDirectory(dir);
   var path=dir+"/"+id+".json";
   File.WriteAllText(path,JsonUtility.ToJson(report,true));
   var saved=JsonUtility.FromJson<Report>(File.ReadAllText(path));
   if(saved.id!=id||saved.bundleSHA256!=report.bundleSHA256||saved.slots.Length!=report.slots.Length)
    throw new InvalidDataException("Incomplete render report "+id);
   Debug.Log("RENDER RECEIPT "+id+" slots="+saved.slots.Length+" path="+path);
  }finally{
   if(bundle)bundle.Unload(true);
   if(shared)shared.Unload(true);
  }
 }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CharacterBridge;
using UnityEngine;
using Object=UnityEngine.Object;

// Installed only in TestActionMigration's fresh Editor workspace. Keep all
// split bundles resident together so duplicate dependencies cannot hide.
public static class ActionMigrationTests {
 static void Check(bool ok,string message){
  if(!ok)throw new InvalidDataException("Action comparison failed: "+message);
 }
 static Dictionary<string,byte[]> Tracks(AssetBundle bundle){
  var result=new Dictionary<string,byte[]>(StringComparer.Ordinal);
  foreach(var text in bundle.LoadAllAssets<TextAsset>())
   if(text.name!="Emotes")ClipData.Separate(text.bytes,result);
  return result;
 }
 static bool SameAudio(AudioClip a,AudioClip b){
  return !a?!b:b&&a.channels==b.channels&&a.frequency==b.frequency&&a.samples==b.samples;
 }
 // JsonUtility emits "" for omitted string fields on reserialization.
 // The catalog treats both forms as absent. Keep nonempty values exact.
 static bool SameField(string a,string b)=>(a??"")==(b??"");
 static void SampleProps(Emote item){
  if(item.props==null||item.props.Length==0)return;
  var model=new GameObject("Host");
  var view=new PropView();
  try{
   Transform Hand(string name,float x){
    var bone=new GameObject(name).transform;
    bone.SetParent(model.transform,false);bone.localPosition=new Vector3(x,1f,0f);
    return bone;
   }
   var skin=model.AddComponent<SkinnedMeshRenderer>();
   skin.bones=new[]{Hand("hand_l",-.2f),Hand("hand_r",.2f)};
   void Draw(float t)=>view.Sample(item.props,model.transform,model.transform,skin,t,0f);
   foreach(float t in new[]{0f,item.Seconds*.5f,item.Seconds}){
    Draw(t);
    var renders=model.GetComponentsInChildren<Renderer>().Where(r=>r!=skin).ToArray();
    Check(renders.Length==item.props.Length&&renders.All(r=>r.enabled&&r.sharedMaterial),"prop renderer "+item.clip);
    foreach(var joint in model.GetComponentsInChildren<Transform>())
     Check(joint.position.sqrMagnitude<float.PositiveInfinity,"prop pose "+item.clip);
   }
   skin.forceRenderingOff=true;
   Draw(0f);
   Check(model.GetComponentsInChildren<Renderer>().All(r=>r.forceRenderingOff),"prop visibility "+item.clip);
   view.Dispose();
   Check(model.transform.childCount==2,"prop release "+item.clip);
  }finally{view.Dispose();Object.DestroyImmediate(model);}
 }
 public static void Run(){
  var dir=Path.GetFullPath("../Compare");
  var travel=Path.GetFullPath("../Travel");
  var opened=new List<AssetBundle>();
  AssetBundle Open(string path){
   var bundle=AssetBundle.LoadFromFile(path);
   Check(bundle,Path.GetFileName(path));
   opened.Add(bundle);return bundle;
  }
  try{
   var old=Open(Directory.GetFiles(dir,"cb-actions-*.bundle").Single());
   var before=Library.Read(old,travel);
   var missing=before.items.ToDictionary(i=>i.clip,StringComparer.Ordinal);
   var tracks=Tracks(old);
   int count=0,faces=0,props=0,moved=0,loops=0,intros=0;
   foreach(var path in Directory.GetFiles(Path.Combine(dir,"Modules"),"*.bundle").OrderBy(p=>p,StringComparer.Ordinal)){
    var module=Open(path);
    var key="characterbridge/actions/"+Path.GetFileName(path);
    var library=Library.Read(module,travel);
    library.CheckModule(key);
    var item=library.items.Single();
    string expectedKey=key.StartsWith("characterbridge/actions/dance-",StringComparison.Ordinal)?key:null;
    Check(missing.TryGetValue(item.clip,out var baseline),key+" repeated or unexpected "+item.clip);
    missing.Remove(item.clip);
    Check(library.profile==before.profile&&item.id==baseline.id&&item.name==baseline.name&&item.icon==baseline.icon&&
          item.IsIdle==baseline.IsIdle&&item.module==expectedKey&&item.signature==baseline.signature&&
          key.EndsWith("-"+item.id.ToString("D3",System.Globalization.CultureInfo.InvariantCulture)+".bundle",StringComparison.Ordinal),
          key+" identity");
    Check(SameField(item.audioHash,baseline.audioHash)&&SameField(item.introHash,baseline.introHash)&&
          SameField(item.fit,baseline.fit)&&SameField(item.sync,baseline.sync)&&
          SameAudio(item.sound,baseline.sound)&&SameAudio(item.introSound,baseline.introSound),key+" audio");
    var streams=Tracks(module);
    bool face=tracks.ContainsKey(item.clip+"_Face");
    Check(streams.Count==(face?2:1)&&streams.All(k=>tracks.TryGetValue(k.Key,out var raw)&&k.Value.SequenceEqual(raw))&&
          streams.ContainsKey(item.clip)&&(!face||streams.ContainsKey(item.clip+"_Face")),key+" track bytes");
    Check(item.data.shape.SequenceEqual(baseline.data.shape)&&(!face||item.data.shape.Length>0),key+" face");
    Check((item.data.travel==null)==(baseline.data.travel==null)&&
          (item.data.travel==null||item.data.travel.SequenceEqual(baseline.data.travel)),key+" displacement");
    Check((item.props?.Length??0)==(baseline.props?.Length??0),key+" prop count");
    ActionProps.Verify(baseline,item,module);
    SampleProps(item);
    count++;faces+=face?1:0;props+=item.props?.Length??0;
    moved+=library.restoredTravel;loops+=item.sound?1:0;intros+=item.introSound?1:0;
   }
   Check(missing.Count==0&&count==before.items.Length,"incomplete set, missing="+missing.Count);
   Check(moved==before.restoredTravel,"travel count");
   Debug.Log($"CB MIGRATION tracks={count} faces={faces} props={props} loops={loops} intros={intros} travel={moved}");
   Debug.Log("CB MIGRATION PASS "+count);
  }finally{
   foreach(var bundle in opened)bundle.Unload(true);
  }
 }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CharacterBridge;
using UnityEngine;

// Optional offline path in TestActionModules. This exercises actual library
// loading and wheel ownership. No player data, rendering or UI input required.
public static class ActionSetTests {
 static void Check(bool ok,string why){
  if(!ok)throw new InvalidDataException("Action set: "+why);
 }
 static void TestProfile(Profile profile,Mesh mesh,Dictionary<string,ClipData> original,
                         Dictionary<string,Library> extras,Dictionary<string,Library> books){
  var expected=books.Where(x=>x.Value.Compatible(x.Value.items.Single(),profile,mesh)).ToArray();
  var companions=extras.Values.Sum(b=>b.items.Count(m=>m.clip!="SideBeat"&&b.Compatible(m,profile,mesh)));
  Emote[] Merge(string skip=null){
   var clips=new Dictionary<string,ClipData>(original);
   var moves=Library.Merge(profile,mesh,clips,Array.Empty<Emote>(),extras.Concat(books.Where(x=>x.Key!=skip)),message=>{
    if(message.Contains(" duplicate ")||message.Contains(" no free slots "))throw new InvalidDataException(message);
   });
   Check(clips.Count==original.Count+moves.Length&&moves.Select(m=>m.id).Distinct().Count()==moves.Length,"overlapping slots");
   return moves;
  }
  var all=Merge();
  Check(all.Length==expected.Length+companions,profile.id+" compatible count");
  foreach(var pair in expected){
   var item=pair.Value.items.Single();
   bool Matches(Emote e)=>e!=null&&item.clip==e.clip&&item.module==e.module&&item.signature==e.signature;
   var current=all.Single(Matches);
   var layout=new WheelLayout();
   if(current.IsIdle){
    foreach(int slot in new[]{0,-1})
     layout.idles.Add(new IdlePin{role=profile.id,module=current.module,clip=current.clip,slot=slot});
   }else{
    layout.slots[0]=current.id;
    layout.actions.Add(ActionPin.For(0,current));layout.actions.Add(ActionPin.For(-1,current));
   }
   var wheel=new WheelState(all,layout,profile.id);
   Check(Matches(wheel.Slot(0))&&wheel.Star(current.id),"initial pin "+pair.Key);
   var without=Merge(pair.Key);
   var removed=new WheelState(without,layout,profile.id);
   Check(without.Length==all.Length-1&&removed.Slot(0)==null&&!without.Any(e=>removed.Star(e.id)),"removed pin "+pair.Key);
   var restored=new WheelState(all,layout,profile.id);
   Check(Matches(restored.Slot(0))&&restored.Star(current.id)&&layout.Valid,"restored pin "+pair.Key);
  }
  Debug.Log($"CB CATALOG {profile.id} available={all.Length} private={all.Count(e=>e.IsIdle)} removalChecks={expected.Length} companionItems={companions}");
 }
 public static void Run(){
  var opened=new List<AssetBundle>();
  var extras=new Dictionary<string,Library>(StringComparer.Ordinal);
  var books=new Dictionary<string,Library>(StringComparer.Ordinal);
  var travel=Path.GetFullPath("../Travel");
  AssetBundle Open(string path){
   var bundle=AssetBundle.LoadFromFile(Path.GetFullPath(path));
   Check(bundle,"cannot open "+path);
   opened.Add(bundle);
   return bundle;
  }
  try{
   foreach(var path in Directory.GetFiles("../examples","*.bundle").OrderBy(p=>p,StringComparer.Ordinal)){
    string key="characterbridge/actions/"+Path.GetFileName(path);
    Check(Library.IsKey(key),"invalid key "+key);
    var book=Library.Read(Open(path),travel);
    book.CheckModule(key);
    var item=book.items.Single();
    Check((item.props?.Length??0)==(item.data.props?.Length??0),"prop fallback "+key);
    books.Add(key,book);
   }
   var profiles=new List<(Profile profile,Mesh mesh,Dictionary<string,ClipData> clips)>();
   foreach(var path in Directory.GetFiles("../Profiles","*.json")){
    var p=JsonUtility.FromJson<Profile>(File.ReadAllText(path));
    Check(p?.id==Path.GetFileNameWithoutExtension(path)&&p.joints?.Length>0,"invalid profile "+path);
    profiles.Add((p,null,new Dictionary<string,ClipData>()));
   }
   // Model assemblies are never loaded. Keep the original meshes, supplied
   // clips and all role libraries resident like DancePlugin.RebuildCatalogs.
   const string sharedPath="../characterbridge-render.bundle";
   var shared=File.Exists(sharedPath)?Open(sharedPath):null;
   foreach(var path in Directory.GetFiles("../Profiles","*.bundle").OrderBy(p=>p,StringComparer.Ordinal)){
    string id=Path.GetFileNameWithoutExtension(path);
    var pack=Open(path);
    var p=CharacterAsset.Read(pack,CharacterAsset.Key(id));
    Check(p.id==id&&p.joints?.Length>0,"invalid model "+id);
    var skin=pack.LoadAllAssets<GameObject>().Single().GetComponentInChildren<SkinnedMeshRenderer>(true);
    Check(skin&&skin.sharedMesh,"missing mesh "+id);
    if(shared)Check(CharacterAsset.ResolveRenderer(p,pack,shared,skin),"renderer "+id);
    var clips=new Dictionary<string,ClipData>(StringComparer.Ordinal);
    string tracks="assets/output/"+id.ToLowerInvariant()+"/tracks.bytes";
    if(pack.Contains(tracks))ClipData.Decode(pack.LoadAsset<TextAsset>(tracks).bytes,clips,true);
    var embedded=Library.Legacy(p,clips);
    if(embedded.Length>0)extras.Add("embedded/"+id,new Library{profile=id,items=embedded});
    string owned="../RoleActions/"+id.ToLowerInvariant()+".bundle";
    if(File.Exists(owned)){
     var library=Library.Read(Open(owned),travel);
     Check(library.profile==id,"role action owner "+id);
     extras.Add(Library.Key(id),library);
    }
    profiles.Add((p,skin.sharedMesh,clips));
   }
   if(shared)Debug.Log("CB CATALOG rendererChecks="+profiles.Count);
   foreach(var entry in profiles)TestProfile(entry.profile,entry.mesh,entry.clips,extras,books);
   Debug.Log($"CB CATALOG restoredTravel={books.Values.Sum(b=>b.restoredTravel)}");
   Debug.Log($"CB CATALOG PASS modules={books.Count} profiles={profiles.Count}");
  }finally{
   foreach(var bundle in opened)bundle.Unload(true);
  }
 }
}

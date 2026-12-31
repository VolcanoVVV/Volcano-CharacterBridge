using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using CharacterBridge;

// One Unity build can compile many independent modules. Every module owns its
// catalog, body, optional matching face, props and explicitly bound audio.
public static class ActionBookBuilder {
 // Fresh staging projects otherwise generate random GUIDs, so rebuilding a
 // single unchanged module would invalidate SPT's content-addressed cache.
 static void Stamp(string path){
  string meta=path+".meta";
  if(File.Exists(meta))return; // Never replace an existing project's identity.
  using var digest=System.Security.Cryptography.SHA256.Create();
  var bytes=digest.ComputeHash(System.Text.Encoding.UTF8.GetBytes("CharacterBridge/Action/1/"+path));
  string guid=BitConverter.ToString(bytes,0,16).Replace("-","").ToLowerInvariant();
  File.WriteAllText(meta,"fileFormatVersion: 2\nguid: "+guid+"\n");
 }
 static string Arg(string key,string fallback){
  var args=Environment.GetCommandLineArgs();
  int index=Array.IndexOf(args,key);
  return index<0?fallback:args[index+1];
 }
 public static void Run(){
  string id=Arg("-cbPack",Environment.GetEnvironmentVariable("CB_BOOK"));
  if(!System.Text.RegularExpressions.Regex.IsMatch(id??"",@"\A[a-z0-9][a-z0-9_-]{0,47}\z"))throw new InvalidDataException("Invalid pack id");
  int only=int.Parse(Arg("-cbAction","0"),System.Globalization.CultureInfo.InvariantCulture);
  string src=Arg("-cbSource","../ActionPacks/"+id);
  string output=Arg("-cbOutput","../Build/Books/"+id+"/Modules");
  var meta=JsonUtility.FromJson<Library>(File.ReadAllText(Path.Combine(src,"Emotes.json")));
  if(meta?.items==null||meta.items.Length<1||meta.items.Length>254||
     !System.Text.RegularExpressions.Regex.IsMatch(meta.profile??"",@"\A(\*|[a-zA-Z][a-zA-Z0-9]{1,29})\z"))
   throw new InvalidDataException("Expected a role ID or * and 1 to 254 items");
  var ids=new HashSet<int>();
  var clips=new HashSet<string>(StringComparer.Ordinal);
  foreach(var item in meta.items){
   if(item==null||item.id<1||item.id>254||!ids.Add(item.id)||string.IsNullOrWhiteSpace(item.clip)||
     !clips.Add(item.clip)||string.IsNullOrWhiteSpace(item.name))throw new InvalidDataException("Invalid or repeated action "+item?.id);
  }
  if(only!=0&&!ids.Contains(only))throw new InvalidDataException("Unknown action "+only);
  var selected=meta.items.Where(x=>only==0||x.id==only).OrderBy(x=>x.id).ToArray();
  var tracks=new Dictionary<string,byte[]>(StringComparer.Ordinal);
  foreach(string file in Directory.GetFiles(src,"*.motion").OrderBy(x=>x,StringComparer.Ordinal))
   ClipData.Separate(File.ReadAllBytes(file),tracks);
  Directory.CreateDirectory(output);
  var builds=new List<AssetBundleBuild>();
  var inputs=new List<List<string>>();
  foreach(var item in selected){
   if(!tracks.TryGetValue(item.clip,out var track))throw new InvalidDataException("Missing track "+item.clip);
   string slug=id+"-"+item.id.ToString("D3",System.Globalization.CultureInfo.InvariantCulture);
   string folder="Assets/Output/Books/"+slug,name="dance-"+slug+".bundle";
   Directory.CreateDirectory(folder);
   string catalog=folder+"/Emotes.json";
   var book=new Library{profile=meta.profile,items=new[]{item}};
   book.CheckModule("characterbridge/actions/"+name);
   File.WriteAllText(catalog,JsonUtility.ToJson(book,true));
   var files=new List<string>{catalog,folder+"/Motion.bytes"};
   File.WriteAllBytes(files[1],track);
   if(tracks.TryGetValue(item.clip+"_Face",out var face)){
    files.Add(folder+"/Face.bytes");File.WriteAllBytes(files[2],face);
   }
   foreach(var file in files)Stamp(file);
   inputs.Add(files);
   builds.Add(new AssetBundleBuild{assetBundleName=name});
  }
  AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
  for(int i=0;i<inputs.Count;i++){
   var files=inputs[i];var build=builds[i];
   string folder=Path.GetDirectoryName(files[0]).Replace('\\','/');
   ActionProps.Include(selected[i],src,folder,files,Stamp);
   EmoteAudio.Include(src,folder,files[0],files,null,Stamp);
   build.assetNames=files.ToArray();builds[i]=build;
  }
  var result=BuildPipeline.BuildAssetBundles(output,builds.ToArray(),BuildAssetBundleOptions.StrictMode|BuildAssetBundleOptions.ChunkBasedCompression|BuildAssetBundleOptions.ForceRebuildAssetBundle,BuildTarget.StandaloneWindows64);
  if(!result||result.GetAllAssetBundles().Length!=builds.Count)throw new InvalidDataException("Action module build failed");
  for(int i=0;i<builds.Count;i++){
   var name=builds[i].assetBundleName;
   if(result.GetAllDependencies(name).Length!=0)throw new InvalidDataException("External dependencies "+name);
   var b=AssetBundle.LoadFromFile(Path.GetFullPath(Path.Combine(output,name)));
   if(!b)throw new InvalidDataException("Cannot load "+name);
   try{
    var library=Library.Read(b);
    library.CheckModule("characterbridge/actions/"+name);
    var item=library.items.Single();
    if(library.profile!=meta.profile||item.id!=selected[i].id||item.clip!=selected[i].clip||
       b.LoadAllAssets<GameObject>().Length!=0)throw new InvalidDataException("Invalid isolated catalog "+name);
    if(tracks.ContainsKey(item.clip+"_Face")&&item.data.shape.Length==0)
     throw new InvalidDataException("Unusable face track "+item.clip);
    ActionProps.Verify(selected[i],item,b);
    var streams=b.LoadAllAssets<TextAsset>().ToDictionary(t=>t.name,t=>t.bytes);
    bool withFace=tracks.TryGetValue(item.clip+"_Face",out var paired);
    if(streams.Count!=(withFace?3:2)||!tracks[item.clip].SequenceEqual(streams["Motion"])||
       (withFace&&!paired.SequenceEqual(streams["Face"])))
     throw new InvalidDataException("Changed or unrelated track in "+name);
    if(item.data.plan!=null)Debug.Log("CB TIMING "+item.id+" "+item.data.plan);
    Debug.Log("CB MODULE PASS "+name+" "+library.profile+" "+item.id+"="+item.clip);
   }finally{b.Unload(true);}
  }
  Debug.Log("CB BOOK PASS "+id+" "+builds.Count);
 }
 public static void Examples(){
  var sample=Path.GetFileNameWithoutExtension(Directory.GetFiles("../Profiles","*.json").Single());
  // SideBeat is retired and cannot be republished as a new action.
  var previous=Environment.GetEnvironmentVariable("CB_BOOK");
  try{
   Environment.SetEnvironmentVariable("CB_BOOK","lobby-idle");
   Run();
  }finally{Environment.SetEnvironmentVariable("CB_BOOK",previous);}
  PackExporter.WriteZip(sample,"../Build/"+sample+"-ModelOnly.zip",true);
 }
}

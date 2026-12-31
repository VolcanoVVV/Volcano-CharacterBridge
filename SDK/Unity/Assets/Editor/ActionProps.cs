using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using CharacterBridge;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

// Assets are scoped to one module. A model can be instanced more than once
// with different animation clips, but cannot have conflicting skin or maps.
internal static class ActionProps {
 const string ShaderPath="Assets/ActionProp.shader";
 static readonly Regex Token=new Regex(@"\A(?!(?i:con|prn|aux|nul|com[1-9]|lpt[1-9])\z)[A-Za-z0-9_-]{1,96}\z");
 static readonly Regex TextureFile=new Regex(@"\A[A-Za-z0-9_-]+_(D|CL|N|E|S|M|CS|DFL|DFLC|STT|Highlight|FX)\.png\z");
 static string Slot(string png){
  var match=TextureFile.Match(png??"");
  if(!match.Success||png.Length>128)throw new InvalidDataException("Invalid prop texture "+png);
  string channel=match.Groups[1].Value;
  return channel=="D"||channel=="CL"?"_MainTex":"_"+channel;
 }
 static string Input(string src,string file){
  var input=new FileInfo(Path.Combine(src,"Props",file));
  if(!input.Exists||(input.Attributes&FileAttributes.ReparsePoint)!=0)
   throw new InvalidDataException("Missing or linked prop source "+file);
  for(var dir=input.Directory;dir!=null;dir=dir.Parent)
   if((dir.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Linked prop inputs "+file);
  return input.FullName;
 }
 static Texture2D ImportMap(string src,string folder,string file,string slot,Action<string> stamp){
  string source=Input(src,file),path=folder+"/"+file;
  File.Copy(source,path);
  stamp(path);
  AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
  var importer=AssetImporter.GetAtPath(path) as TextureImporter;
  if(!importer)throw new InvalidDataException("Invalid prop texture "+file);
  // An image that looks like a cube layout can otherwise import as a
  // cubemap. All supported prop slots use the mesh's two-dimensional UVs.
  importer.textureType=TextureImporterType.Default;
  importer.textureShape=TextureImporterShape.Texture2D;
  importer.maxTextureSize=1024;
  importer.sRGBTexture=slot=="_MainTex"||slot=="_E";
  importer.mipmapEnabled=true;importer.alphaIsTransparency=false;
  importer.SaveAndReimport();
  var result=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
  if(!result)throw new InvalidDataException("Cannot import prop texture "+file+" as 2D, got "+AssetDatabase.GetMainAssetTypeAtPath(path));
  return result;
 }
 internal static void Include(Emote item,string src,string folder,List<string> files,Action<string> stamp){
  if(item.props==null||item.props.Length==0)return;
  if(item.props.Length>12)throw new InvalidDataException("Too many props "+item.clip);
  var shader=AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
  if(!shader||ShaderUtil.ShaderHasError(shader))throw new InvalidDataException("Invalid action prop shader");
  var keys=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  var models=new Dictionary<string,DanceProp>(StringComparer.OrdinalIgnoreCase);
  var maps=new Dictionary<string,Texture2D>(StringComparer.Ordinal);
  string staging=folder+"/Import";
  if(!AssetDatabase.IsValidFolder(staging))AssetDatabase.CreateFolder(folder,"Import");
  void Save(Object asset,string name,string ext){
   asset.name=name;
   string path=folder+"/"+name+ext;
   // CreateAsset generates a random identity. Use its serialization, then
   // import under the stable module GUID. Scratch files stay out of the build.
   string scratch=staging+"/"+name+ext;
   AssetDatabase.CreateAsset(asset,scratch);
   File.Copy(scratch,path);
   stamp(path);
   AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
   files.Add(path);
  }
  foreach(var prop in item.props){
   if(prop==null||!Token.IsMatch(prop.key??"")||!Token.IsMatch(prop.model??"")||!keys.Add(prop.key))
    throw new InvalidDataException("Invalid prop model or duplicate key "+item.clip);
   var paths=ActionPropSource.Paths(prop.parents);
   if(prop.mount!="scene"&&prop.mount!="floor"&&prop.mount!="hand_l"&&prop.mount!="hand_r"&&
      !(prop.mount=="hands"&&prop.parents.Length>=10))throw new InvalidDataException("Invalid prop mount "+prop.key);
   if(prop.animated)Save(ActionPropSource.ReadClip(Input(src,prop.key+".curves"),paths),"Anim_"+prop.key,".anim");
   string[] textures=prop.textures??Array.Empty<string>();
   if(models.TryGetValue(prop.model,out var other)){
    if(other.model!=prop.model||!other.parents.SequenceEqual(prop.parents)||
       !(other.textures??Array.Empty<string>()).OrderBy(x=>x,StringComparer.Ordinal).SequenceEqual(textures.OrderBy(x=>x,StringComparer.Ordinal)))
     throw new InvalidDataException("Conflicting prop model "+prop.model);
    continue;
   }
   models.Add(prop.model,prop);
   Save(ActionPropSource.ReadMesh(Input(src,prop.model+".meshdata"),prop.parents.Length),"Mesh_"+prop.model,".asset");
   var material=new Material(shader);
   var slots=new HashSet<string>();
   if(textures.Length==0)material.SetColor("_Tint",new Color(.23f,.86f,1f,1f));
   foreach(string file in textures){
    string slot=Slot(file);
    if(!material.HasProperty(slot)||!slots.Add(slot))throw new InvalidDataException("Invalid or repeated prop texture slot "+file);
    if(!maps.TryGetValue(file,out var map)){
     map=ImportMap(src,folder,file,slot,stamp);
     maps.Add(file,map);
    }
    material.SetTexture(slot,map);
   }
   Save(material,"Mat_"+prop.model,".mat");
  }
 }
 internal static void Verify(Emote expected,Emote actual,AssetBundle bundle){
  var props=expected.props??Array.Empty<DanceProp>();
  if(props.Length==0)return;
  // Library.Read lets a broken optional prop degrade at runtime. Export
  // must instead fail before any partial module reaches the packaging step.
  int models=props.Select(p=>p.model).Distinct().Count();
  int clips=props.Count(p=>p.animated);
  if(actual.data.props?.Length!=props.Length||bundle.LoadAllAssets<Mesh>().Length!=models||
     bundle.LoadAllAssets<Material>().Length!=models||bundle.LoadAllAssets<AnimationClip>().Length!=clips)
   throw new InvalidDataException("Missing or unrelated props "+expected.clip);
  for(int i=0;i<props.Length;i++){
   var p=props[i];var found=actual.data.props[i] as DanceProp;
   if(found==null||found.key!=p.key||found.model!=p.model||found.mount!=p.mount||
      !found.parents.SequenceEqual(p.parents)||found.mesh.name!="Mesh_"+p.model||
      found.mesh.bindposeCount!=0&&found.mesh.bindposeCount!=p.parents.Length||
      found.material.name!="Mat_"+p.model||!found.material.shader||found.material.shader.name!="CharacterBridge/Prop"||
      found.animated!=p.animated||p.animated&&(!found.clip||!found.clip.legacy||found.clip.name!="Anim_"+p.key||found.clip.empty))
    throw new InvalidDataException("Prop did not round-trip "+p.key);
   foreach(string file in p.textures??Array.Empty<string>()){
    var texture=found.material.GetTexture(Slot(file));
    if(!texture||texture.name!=Path.GetFileNameWithoutExtension(file))throw new InvalidDataException("Lost prop texture "+file);
   }
  }
  Debug.Log("CB PROPS PASS "+expected.id+" instances="+props.Length+" models="+models+" clips="+clips);
 }
}

using CharacterBridge;
using UnityEditor;
using UnityEngine;
using System.Collections.Generic;
using System.IO;
using System.Linq;

internal static class CBPackageWriter {
 // Never infer a lower reader floor from a newer exporter. The validated
 // template floor may only be raised by an author. A future floor fails
 // the exporter's own round trip until tested with a matching reader.
 internal static PackageContract Merge(string id,string[] features,PackageContract spec,CBStyleProfile.Look look){
  var p=PackageContract.Create(id,features);
  if(spec!=null){
   spec.VerifyFeatures(features);
   p.minimumClient=PackageContract.HigherMinimum(p.minimumClient,spec.minimumClient);
   p.version=spec.version;
   p.requiredFeatures=features.Union(spec.requiredFeatures).ToArray();
   p.optionalFeatures=spec.optionalFeatures.Except(features).ToArray();
   if(PackageContract.ValidGear(spec.gearStyle))p.gearStyle=(float[])spec.gearStyle.Clone();
  }
  if(look?.overrideGear==true){
   var v=look.gearStyle;
   var recipe=new[]{v.x,v.y,v.z,v.w};
   if(!PackageContract.ValidGear(recipe))throw new InvalidDataException("CB115 装备风格参数超出范围");
   if(p.gearStyle!=null&&!p.gearStyle.SequenceEqual(recipe))
    throw new InvalidDataException("CB115 装备风格在材质工作室和角色描述中不一致，请只保留一处设置。");
   p.gearStyle=recipe;
   if(!p.requiredFeatures.Contains(PackageContract.GearFeature))
    p.optionalFeatures=p.optionalFeatures.Union(new[]{PackageContract.GearFeature}).ToArray();
  }
  return p;
 }
 public static string Write(string folder,string id,bool local,bool role,bool pmx,Shader portrait){
  var features=new List<string>{"Portrait"};
  if(local)features.Add("EmbeddedRenderer");
  if(role)features.Add("RoleSettings");
  if(pmx)features.Add("PMX");
  if(CBRestStream.Enabled(id))features.Add("RestV2");
  var m=new Material(portrait);
  string composite;
  try{
   if(local&&m.GetTag("CBLighting",false)=="3")features.Add("Lighting3");
   if(m.FindPass("VisiblePortrait")!=0||m.FindPass("CompositePortrait")!=1)
    throw new InvalidDataException("CB118 Portrait pass order");
   composite=PortraitContract.Describe(m.GetTag("CBComposite",false,""));
  }finally{Object.DestroyImmediate(m);}
  var path="Assets/Recipes/"+id+"/CharacterBridge.json";
  var spec=File.Exists(path)?PackageContract.Parse(File.ReadAllText(path),id):null;
  var p=Merge(id,features.ToArray(),spec,CBStyleCompiler.Active(id)?.style);
  if(!string.IsNullOrEmpty(spec?.portraitComposite)&&spec.portraitComposite!=composite)
   throw new InvalidDataException("CB117 recipe portraitComposite does not match exported shader");
  p.portraitComposite=composite;
  var file=folder+"/CharacterBridge.json";
  File.WriteAllText(file,JsonUtility.ToJson(p,true));
  PackageContract.Parse(File.ReadAllText(file),id).VerifyFeatures(features);
  AssetDatabase.ImportAsset(file,ImportAssetOptions.ForceSynchronousImport);
  return file;
 }
}

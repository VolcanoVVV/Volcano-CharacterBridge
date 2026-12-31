using System;
using System.IO;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

// Mutate copies of the synthetic triangles and curves only. A parser that
// passes corrupt data on to Unity or drops a bad prop must fail this test.
public static class ActionPropSourceTests {
 static void Reject(string name,Action check){
  try{check();}
  catch(InvalidDataException){return;}
  catch(EndOfStreamException){return;}
  throw new Exception("Accepted invalid prop "+name);
 }
 static byte[] Set(byte[] bytes,int offset,int value){
  var copy=(byte[])bytes.Clone();
  BitConverter.GetBytes(value).CopyTo(copy,offset);
  return copy;
 }
 public static void Run(){
  var args=Environment.GetCommandLineArgs();
  string source=args[Array.IndexOf(args,"-cbFixture")+1];
  if(!File.Exists(Path.Combine(source,".cb-fixture")))throw new InvalidDataException("Synthetic inputs required");
  var mesh=File.ReadAllBytes(Path.Combine(source,"Props/Skin.meshdata"));
  var curves=File.ReadAllBytes(Path.Combine(source,"Props/Part2.curves"));
  var folder=Directory.CreateDirectory("../NegativeProps").FullName;
  var paths=ActionPropSource.Paths(new[]{-1});
  void BadMesh(string name,byte[] data,int joints=1){
   string path=Path.Combine(folder,name+".meshdata");
   File.WriteAllBytes(path,data);
   Reject(name,()=>Object.DestroyImmediate(ActionPropSource.ReadMesh(path,joints)));
  }
  void BadClip(string name,byte[] data){
   string path=Path.Combine(folder,name+".curves");
   File.WriteAllBytes(path,data);
   Reject(name,()=>Object.DestroyImmediate(ActionPropSource.ReadClip(path,paths)));
  }
  if(ActionPropSource.Paths(new[]{1,-1})[1]!="origin/j1/j0")throw new Exception("Forward reference");
  Reject("cycle",()=>ActionPropSource.Paths(new[]{1,0}));
  Reject("out of range",()=>ActionPropSource.Paths(new[]{-2}));
  Reject("excess joints",()=>ActionPropSource.Paths(new int[257]));
  BadMesh("truncated",mesh.Take(mesh.Length-1).ToArray());
  BadMesh("overlong",mesh.Concat(new byte[1]).ToArray());
  BadMesh("vertex count",Set(mesh,0,int.MaxValue));
  BadMesh("mismatched skeleton",mesh,2);
  BadMesh("position",Set(mesh,12,0x7f800000));
  BadMesh("bone index",Set(mesh,44,1));
  BadMesh("weights",Set(mesh,60,0));
  BadMesh("triangle",Set(mesh,12+3*64,3));
  BadMesh("bind pose",Set(mesh,mesh.Length-4,0x7fc00000));
  BadClip("joint",Set(curves,4,1));
  BadClip("bad count",Set(curves,10,int.MaxValue));
  BadClip("duplicate time",Set(curves,22,0));
  BadClip("bad value",Set(curves,18,0x7fc00000));
  BadClip("truncated",curves.Take(curves.Length-1).ToArray());
  BadClip("overlong",curves.Concat(new byte[1]).ToArray());
  BadClip("duplicate channel",Set(curves.Concat(curves.Skip(4)).ToArray(),0,2));
  var invalid=(byte[])curves.Clone();invalid[8]=(byte)'u';
  BadClip("unknown property",invalid);
  invalid=(byte[])curves.Clone();invalid[9]=3;
  BadClip("axis",invalid);
  var bundle=AssetBundle.LoadFromFile(Path.GetFullPath("../Modules/dance-test-only-011.bundle"));
  if(!bundle)throw new InvalidDataException("No synthetic module");
  try{
   var parent=new GameObject("Root");
   try{
    var origin=new GameObject("origin");
    origin.transform.SetParent(parent.transform,false);
    var child=new GameObject("j0");
    child.transform.SetParent(origin.transform,false);
    var pose=bundle.LoadAsset<AnimationClip>("Anim_Part1");
    var move=bundle.LoadAsset<AnimationClip>("Anim_Part2");
    foreach(float sample in new[]{0f,1f}){
     move.SampleAnimation(parent,sample);
     if(Math.Abs(child.transform.localPosition.x-1f-sample)>.0001f)throw new Exception("Incorrect prop translation");
    }
    pose.SampleAnimation(parent,0);
    if(Math.Abs(child.transform.localPosition.x-1f)>.0001f)throw new Exception("Incorrect constant pose");
   }finally{Object.DestroyImmediate(parent);}
  }finally{bundle.Unload(true);}
  Debug.Log("CB PROP SOURCE PASS");
 }
}

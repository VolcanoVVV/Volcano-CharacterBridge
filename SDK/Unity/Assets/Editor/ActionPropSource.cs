using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

// Editor-only reader for the original little-endian Props interchange.
// Never deserialize scripts, GameObjects or author-provided Unity assets.
internal static class ActionPropSource {
 static float Scalar(BinaryReader reader){
  float value=reader.ReadSingle();
  if(float.IsNaN(value)||float.IsInfinity(value))throw new InvalidDataException("Nonfinite prop value");
  return value;
 }
 static int Index(BinaryReader reader,int length){
  int index=reader.ReadInt32();
  if(index<0||index>=length)throw new InvalidDataException("Prop index outside buffer");
  return index;
 }
 static Vector3 Vector(BinaryReader reader)=>new Vector3(Scalar(reader),Scalar(reader),Scalar(reader));

 internal static Mesh ReadMesh(string path,int jointCount){
  using var reader=new BinaryReader(File.OpenRead(path));
  int vertices=reader.ReadInt32(),indices=reader.ReadInt32(),joints=reader.ReadInt32();
  if(vertices<3||vertices>1000000||indices<3||indices>6000000||indices%3!=0||
     joints<0||joints>256||(joints!=0&&joints!=jointCount)||
     reader.BaseStream.Length!=12L+vertices*(joints==0?32L:64L)+4L*indices+64L*joints)
   throw new InvalidDataException("Invalid prop mesh dimensions or bind count "+path);
  var positions=new Vector3[vertices];
  var normals=new Vector3[vertices];
  var uv=new Vector2[vertices];
  var weights=joints==0?null:new BoneWeight[vertices];
  for(int i=0;i<vertices;i++){
   positions[i]=Vector(reader);normals[i]=Vector(reader);
   uv[i]=new Vector2(Scalar(reader),Scalar(reader));
   if(joints==0)continue;
   var w=new BoneWeight{
    boneIndex0=Index(reader,joints),boneIndex1=Index(reader,joints),
    boneIndex2=Index(reader,joints),boneIndex3=Index(reader,joints),
    weight0=Scalar(reader),weight1=Scalar(reader),weight2=Scalar(reader),weight3=Scalar(reader)
   };
   if(w.weight0<0||w.weight1<0||w.weight2<0||w.weight3<0||
      Math.Abs(w.weight0+w.weight1+w.weight2+w.weight3-1f)>.001f)
    throw new InvalidDataException("Invalid prop skin weights "+path);
   weights[i]=w;
  }
  var faces=new int[indices];
  for(int i=0;i<indices;i++)faces[i]=Index(reader,vertices);
  var binds=new Matrix4x4[joints];
  for(int i=0;i<joints;i++)for(int k=0;k<16;k++)binds[i][k]=Scalar(reader);
  var mesh=new Mesh{
   indexFormat=vertices>65535?IndexFormat.UInt32:IndexFormat.UInt16,
   vertices=positions,normals=normals,uv=uv,triangles=faces
  };
  if(joints>0){mesh.bindposes=binds;mesh.boneWeights=weights;}
  mesh.RecalculateTangents();mesh.RecalculateBounds();
  return mesh;
 }

 // The order need not be topological. The sample target uses these exact
 // relative paths, including origin for joint -1.
 internal static string[] Paths(int[] parents){
  if(parents==null||parents.Length>256)throw new InvalidDataException("Invalid prop joint table");
  var paths=new string[parents.Length+1];
  paths[0]="origin";
  for(int i=0;i<parents.Length;i++){
   int k=i,depth=0;
   string suffix="";
   while(k!=-1){
    if(k<0||k>=parents.Length||++depth>parents.Length)throw new InvalidDataException("Invalid prop hierarchy");
    suffix="/j"+k+suffix;k=parents[k];
   }
   paths[i+1]=paths[0]+suffix;
  }
  return paths;
 }

 internal static AnimationClip ReadClip(string path,string[] paths){
  using var reader=new BinaryReader(File.OpenRead(path));
  int channels=reader.ReadInt32();
  if(channels<1||channels>paths.Length*10||reader.BaseStream.Length>32L*1024*1024)
   throw new InvalidDataException("Invalid prop curves "+path);
  var used=new HashSet<int>();
  var clip=new AnimationClip{legacy=true,frameRate=30,wrapMode=WrapMode.ClampForever};
  try{
   for(int i=0;i<channels;i++){
    int joint=reader.ReadInt32();
    byte kind=reader.ReadByte(),axis=reader.ReadByte();
    int count=reader.ReadInt32();
    if(joint< -1||joint>=paths.Length-1||count<1||count>7201||count*8L>reader.BaseStream.Length-reader.BaseStream.Position||
       axis>(kind=='q'?3:2)||!used.Add(((joint+1)<<10)|(kind<<2)|axis))
     throw new InvalidDataException("Invalid or repeated prop channel "+path);
    string property=kind=='p'?"localPosition.":kind=='q'?"localRotation.":kind=='s'?"localScale.":
     throw new InvalidDataException("Unknown prop curve type "+path);
    var keys=new Keyframe[count];
    for(int k=0;k<count;k++){
     float time=Scalar(reader),value=Scalar(reader);
     if(time<0||time>120||k>0&&time<=keys[k-1].time)throw new InvalidDataException("Invalid prop key time "+path);
     keys[k]=new Keyframe(time,value);
    }
    clip.SetCurve(paths[joint+1],typeof(Transform),property+"xyzw"[axis],new AnimationCurve(keys));
   }
   if(reader.BaseStream.Position!=reader.BaseStream.Length)throw new InvalidDataException("Trailing prop data "+path);
   clip.EnsureQuaternionContinuity();
   return clip;
  }catch{UnityEngine.Object.DestroyImmediate(clip);throw;}
 }
}

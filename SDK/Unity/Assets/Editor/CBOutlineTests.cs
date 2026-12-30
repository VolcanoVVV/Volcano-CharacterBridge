using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using CharacterBridge;
using Object=UnityEngine.Object;
public static class CBOutlineTests {
 static void Need(bool ok,string issue){if(!ok)throw new InvalidDataException("描线自检未通过，"+issue);}
 [MenuItem("CharacterBridge/检查工具/检查线宽烘焙")]
 public static void Run(){
  CheckIndexWindows();
  var mesh=new Mesh();var style=ScriptableObject.CreateInstance<CBStyleProfile>();
  var mask=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
  try{
   var points=new[]{Vector3.zero,Vector3.right,new Vector3(.5f,.05f,0),Vector3.up,Vector3.left,new Vector3(-.5f,.05f,0)};
   mesh.vertices=points;mesh.uv=points.Select(p=>new Vector2(p.x,p.y)).ToArray();
   mesh.normals=Enumerable.Repeat(Vector3.forward,6).ToArray();
   mesh.tangents=Enumerable.Repeat(new Vector4(1,0,0,1),6).ToArray();
   mesh.subMeshCount=2;mesh.SetTriangles(new[]{0,1,2},0);mesh.SetTriangles(new[]{3,4,5},1);
   var names=new[]{"发束","虹膜"};
   style.slots=names.Select(n=>new CBStyleProfile.Slot{name=n}).ToArray();
   style.slots[1].part=CBStyleProfile.Part.Eye;
   List<Vector4> Read(){var g=new List<Vector4>();mesh.GetUVs(5,g);return g;}
   Need(CBOutlineBake.Bake(mesh,names,style),"空网格写入");
   var initial=Read();
   Need(initial.Count==6&&initial[2].w>initial[0].w&&initial[3].w==0,"发尖收线或眼部排除");
   Need(!CBOutlineBake.Bake(mesh,names,style)&&Read().SequenceEqual(initial),"专用通道保护");
   mask.SetPixels(Enumerable.Repeat(Color.black,4).ToArray());mask.Apply();
   style.slots[0].lineMap=mask;CBOutlineBake.Bake(mesh,names,style,true);
   Need(Read().All(d=>d.w==0),"黑色遮罩");
   mask.SetPixels(Enumerable.Repeat(Color.white,4).ToArray());mask.Apply();
   CBOutlineBake.Bake(mesh,names,style,true);
   Need(initial.SequenceEqual(Read())&&points.SequenceEqual(mesh.vertices),"白色遮罩或原始坐标");
   style.slots[0].lineOffset=-1;CBOutlineBake.Bake(mesh,names,style,true);
   Need(Read().All(d=>d.w==0),"线宽关闭");
   Need(CBLabels.Name("joints")=="关节映射","中文标签");
   Debug.Log("KIT OUTLINE PASS · 收尖、眼部、遮罩、原有通道、原始坐标、中文标签");
  }finally{Object.DestroyImmediate(mask);Object.DestroyImmediate(mesh);Object.DestroyImmediate(style);}
 }
 static void CheckIndexWindows(){
  var mesh=new Mesh{indexFormat=IndexFormat.UInt32};
  try{
   var points=new Vector3[70003];
   points[70000]=Vector3.up;points[70001]=Vector3.right;points[70002]=Vector3.forward;
   mesh.vertices=points;mesh.subMeshCount=2;
   mesh.SetTriangles(new[]{0,1,2},0);
   mesh.SetTriangles(new[]{0,65535,70002},1);
   var original=mesh.triangles;
   Need(!BuildBridge.CompactIndices(mesh)&&mesh.indexFormat==IndexFormat.UInt32&&
        mesh.triangles.SequenceEqual(original),"过宽的槽位必须保持原网格");
   mesh.SetTriangles(new[]{70000,70001,70002},1);
   var slot=mesh.GetSubMesh(1);
   slot.bounds=new Bounds(Vector3.up,Vector3.one*3);
   mesh.SetSubMesh(1,slot,MeshUpdateFlags.DontRecalculateBounds);
   original=mesh.triangles;
   var bounds=mesh.bounds;
   Need(BuildBridge.CompactIndices(mesh)&&mesh.indexFormat==IndexFormat.UInt16&&
        mesh.triangles.SequenceEqual(original)&&mesh.bounds.Equals(bounds)&&
        mesh.GetSubMesh(1).bounds.Equals(slot.bounds)&&mesh.GetBaseVertex(1)==70000,"局部索引与槽位包围盒");
   // Keep a reserved material slot between two disjoint vertex windows.
   mesh.indexFormat=IndexFormat.UInt32;
   mesh.subMeshCount=3;
   mesh.SetTriangles(new[]{0,1,2},0);
   mesh.SetTriangles(Array.Empty<int>(),1);
   mesh.SetTriangles(new[]{70000,70001,70002},2);
   Need(BuildBridge.CompactIndices(mesh)&&mesh.subMeshCount==3&&mesh.GetIndexCount(1)==0&&
        mesh.triangles.SequenceEqual(original)&&mesh.GetBaseVertex(2)==70000,"空槽不得使后续局部索引偏移");
   Debug.Log("COMPACT INDEX PASS");
  }finally{Object.DestroyImmediate(mesh);}
 }
}

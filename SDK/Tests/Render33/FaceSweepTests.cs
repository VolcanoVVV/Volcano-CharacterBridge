#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;
using System.IO;
using Layout=CBStyleProfile.Layout;
using Object=UnityEngine.Object;

public static class FaceSweepTests {
 static Texture2D Map(Color color,int n=4,TextureFormat format=TextureFormat.RGBA64){
  var tex=new Texture2D(n,n,format,false,true){filterMode=FilterMode.Point};
  for(int x=0;x<n;x++)for(int y=0;y<n;y++)tex.SetPixel(x,y,color);
  tex.Apply();return tex;
 }
 static int Errors(int mask,int valid){
  int best=5;
  for(int split=0;split<=5;split++){
   int err=0;
   for(int j=0;j<5;j++)if((valid&(1<<j))!=0&&((mask&(1<<j))!=0)!=(j<split))err++;
   best=Math.Min(best,err);
  }
  return best;
 }
 public static void Run(){
  const int n=64;
  var root=RenderProof.Start("FaceSweep");
  var bad=new System.Collections.Generic.List<string>();
  void Test(bool ok,string info){if(!ok&&bad.Count<10)bad.Add(info);}
  var map=Map(new Color(.25f,.75f,.3f,1));
  var labels=new Texture2D[5];
  for(int j=0;j<5;j++){
   labels[j]=Map(Color.clear,n,TextureFormat.RGBA32);
   for(int x=0;x<n;x++)for(int y=0;y<n;y++){
    int bit=1<<j;
    labels[j].SetPixel(x,y,(y&bit)!=0?new Color((x&bit)==0?0:1,(x&bit)==0?1:0,0,1):new Color(.5f,.5f,0,1));
   }
   labels[j].Apply();
  }
  var active=RenderTexture.active;bool async=ShaderUtil.allowAsyncCompilation;
  Color Tile(Texture2D t,int tile,int x=n/2,int y=n/2)=>t.GetPixel(tile%4*n+x,(3-tile/4)*n+y);
  Texture2D Sweep(Texture2D source,bool reverse=false,Mesh mesh=null,float angle=0,Layout layout=Layout.FacePair)
   =>CBFaceSweep.Render(source,labels,layout,reverse,.027f,mesh,0,angle,n);
  var normal=Sweep(map);
  File.WriteAllBytes(root+"/Fields.png",normal.EncodeToPNG());
  var inverted=Sweep(map,true);
  var noBA=Map(new Color(.25f,.75f,1,0));
  var other=Sweep(noBA);
  Test(Hash128.Compute(normal.EncodeToPNG())==Hash128.Compute(other.EncodeToPNG()),"BA altered lighting");
  for(int j=0;j<14;j++)Debug.Log("SWEEP "+j+" "+Tile(normal,j).r+" reverse "+Tile(inverted,j).r);
  Test(Tile(normal,3).r<.01f&&Tile(normal,11).r>.99f,"side or orientation");
  Test(Tile(inverted,3).r>.99f&&Tile(inverted,11).r<.01f,"invert");
  Test(Tile(normal,0).r>.99f&&Tile(normal,6).r<.01f,"front/back");
  Test(Mathf.Abs(Tile(normal,7).r-Tile(normal,8).r)<.005f,"vertical axis");
  int tested=0;
  for(int y=0;y<32;y++)for(int x=0;x<32;x++)for(int side=0;side<2;side++){
   int count=0;for(int k=y;k!=0;k>>=1)count+=k&1;
   int err=Errors(side==0?x:31-x,y);
   var c=Tile(normal,14+side,x,y);
   bool ok=count<2?Mathf.Abs(c.r-c.g)<.01f&&c.r>.15f:err==0?c.g>c.r:err==1?c.r>.8f&&c.g>.35f:c.r>.8f&&c.g<.1f;
   Test(ok,"labels "+x+" "+y+" "+side+" "+c+" expected "+err);tested++;
  }
  var grad=Map(Color.black,n);
  for(int x=0;x<n;x++)for(int y=0;y<n;y++)grad.SetPixel(x,y,new Color(.5f+(x-n/2)*.0002f,.5f,0,1));
  grad.Apply();var fine=Sweep(grad);int steps=0;
  for(int x=1;x<n;x++)if(Tile(fine,3,x).r>Tile(fine,3,x-1).r)steps++;
  Debug.Log("SWEEP format "+grad.graphicsFormat+" ascending="+steps);
  Test(steps>40,"16-bit ramp down-converted");
  var mesh=new Mesh{vertices=new[]{new Vector3(-1,-1,.1f),new Vector3(1,-1,.1f),new Vector3(0,1,-.1f)},
   uv=new[]{Vector2.zero,Vector2.right,Vector2.up},triangles=new[]{0,1,2}};
  mesh.RecalculateBounds();
  var meshFront=Sweep(map,false,mesh);
  var meshTurn=Sweep(map,false,mesh,30);
  Test(Tile(meshFront,3).r<.01f&&Tile(meshTurn,11).r>.99f&&Tile(meshFront,0).r>.99f,"mesh orientation");
  var mirrored=Sweep(grad,false,null,0,Layout.FaceSDF);
  var flipped=Sweep(grad,false,null,0,Layout.FaceSDFReverse);
  Test(Tile(mirrored,3,6).r<Tile(mirrored,11,6).r&&Tile(flipped,3,6).r>Tile(flipped,11,6).r,"mirror");
  var srgb=new Texture2D(4,4,TextureFormat.RGBA32,false,false);
  try{var wrong=Sweep(srgb);Object.DestroyImmediate(wrong);Test(false,"accepted sRGB");}catch(InvalidDataException){}
  foreach(var obj in labels)Object.DestroyImmediate(obj);
  foreach(var obj in new Object[]{map,normal,inverted,noBA,other,grad,fine,mesh,meshFront,meshTurn,mirrored,flipped,srgb})Object.DestroyImmediate(obj);
  Test(RenderTexture.active==active&&async==ShaderUtil.allowAsyncCompilation,"render state leak");
  Debug.Log("SWEEP compared="+tested+" issues="+string.Join(" | ",bad));
  if(bad.Count>0){EditorApplication.Exit(1);return;}
  Debug.Log("FACE SWEEP PASS");
 }
}
#endif

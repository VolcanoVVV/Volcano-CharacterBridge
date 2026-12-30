using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CharacterBridge {
public enum EyeShadowMode { Automatic, Native, Shader, Hybrid }

// Calibrate in the authored head's bind frame. The original skinned renderer
// supplies depth, animation, occlusion and per-vertex optical tags.
public sealed class LidMap {
 internal readonly int[] regions;
 // One UV window per side and material. Only iris vertices contribute, even
 // when skin, sclera and reflections share the same atlas.
 internal readonly Vector4[] irisUV;
 static Vector4 Window(Box uv){
  if(uv.count<3)return Vector4.zero;
  var r=uv.Rect();
  if(!(r.z>.0001f&&r.w>.0001f&&r.x-r.z>=-.002f&&r.y-r.w>=-.002f&&
       r.x+r.z<=1.002f&&r.y+r.w<=1.002f))return Vector4.zero;
  return r;
 }
 internal readonly Vector4 left,right;
 internal readonly Matrix4x4 inverseBind;
 internal readonly int head;
 public bool Mixed {get;private set;}
 public bool White {get;private set;}
 public bool Iris {get;private set;}
 internal readonly bool swap;
 public bool Ready=>regions!=null;
 struct Box {
  Vector3 min,max;
  public int count;
  public void Add(Vector3 v){
   if(count++==0)min=max=v;
   else{min=Vector3.Min(min,v);max=Vector3.Max(max,v);}
  }
  public Vector4 Rect(){
   var c=(min+max)*.5f;var size=max-min;
   return new Vector4(c.x,c.y,size.x*.5f,size.y*.5f);
  }
 }
 static int Tag(float value)=>Mathf.Abs(value-2)<.02f?2:Mathf.Abs(value-4)<.02f?1:0;
 internal LidMap(Profile profile,SkinnedMeshRenderer skin,EyePart[] slots){
  var mesh=skin.sharedMesh;
  if(!mesh||!mesh.isReadable||mesh.subMeshCount!=slots.Length)return;
  Transform[] bones=skin.bones;var bind=mesh.bindposes;
  head=Array.FindIndex(bones,x=>x&&(x.name=="head"||x.name=="Base HumanHead"||x.name==profile.art?.role?.gaze?.head));
  if(head<0||head>=bind.Length)return;
  inverseBind=bind[head].inverse;
  var center=inverseBind.m03;
  var position=mesh.vertices;
  var materials=skin.sharedMaterials;
#if CB_IL2CPP
  var ids=new Il2CppSystem.Collections.Generic.List<int>();
  var tags=new Il2CppSystem.Collections.Generic.List<Vector4>();
#else
  var ids=new List<int>();
  var tags=new List<Vector4>();
#endif
  int[] eligible=new int[slots.Length];
  irisUV=new Vector4[2*slots.Length];
  var uv=mesh.uv;
  var iris=new Box[2];var white=new Box[2];
  for(int j=0;j<slots.Length;j++){
   int plane=slots[j]==EyePart.White?1:slots[j]==EyePart.Iris?2:0;
   if(plane==0){
    var m=materials[j];
    if(!m.HasProperty("_CBEye")||Mathf.Abs(m.GetVector("_CBEye").x)<.5f)continue;
    if(tags.Count==0)mesh.GetUVs(4,tags);
    if(tags.Count!=position.Length)continue;
    plane=3;
   }
   mesh.GetIndices(ids,j);
   int accepted=0;
   Box uvA=default,uvB=default;
   for(int t=0,count=ids.Count;t<count;t++){
    int i=ids[t];
    int kind=plane==3?Tag(tags[i].w):plane;
    if(kind==0)continue;
    Iris|=kind==2;White|=kind==1;
    var v=position[i];int side=v.x<center?0:1;
    if(kind==2){
     iris[side].Add(v);
     if(uv.Length==position.Length){
      if(side==0)uvA.Add(uv[i]);else uvB.Add(uv[i]);
     }
    }else white[side].Add(v);
    accepted++;
   }
   irisUV[2*j]=Window(uvA);irisUV[2*j+1]=Window(uvB);
   if(accepted>0){eligible[j]=plane;Mixed|=plane==3;}
  }
  var source=iris[0].count>=6&&iris[1].count>=6?iris:white;
  if(source[0].count<6||source[1].count<6)return;
  left=source[0].Rect();right=source[1].Rect();
  float gap=right.x-left.x;
  if(!(gap*profile.scale>.012f&&gap*profile.scale<.22f))return;
  foreach(var rect in new[]{left,right})
   if(!(rect.z>gap*.05f&&rect.z<gap*.89f&&rect.w>gap*.04f&&rect.w<gap*.77f))return;
  if(Mathf.Abs(left.y-right.y)>gap*.35f)return;
  // The vertex side of a left wink is exporter-dependent. Resolve this once
  // from the displacement field, never from the viewing direction.
  int wink=mesh.GetBlendShapeIndex("L_blink_pose");
  if(wink>=0&&mesh.GetBlendShapeFrameCount(wink)>0){
#if CB_IL2CPP
   // Unity writes into this array. Never marshal an output argument through a temporary copy.
   var delta=new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(mesh.vertexCount);
   mesh.GetBlendShapeFrameVertices(wink,mesh.GetBlendShapeFrameCount(wink)-1,delta,BlendShapeBuffers.Empty,BlendShapeBuffers.Empty);
#else
   var delta=new Vector3[mesh.vertexCount];
   mesh.GetBlendShapeFrameVertices(wink,mesh.GetBlendShapeFrameCount(wink)-1,delta,null,null);
#endif
   double moment=0;
   for(int j=0;j<position.Length;j++)moment+=(position[j].x-center)*delta[j].sqrMagnitude;
   swap=moment>0;
  }
  regions=eligible;
 }
}
public sealed class LidShade:IDisposable {
 readonly LidMap map;
 readonly EyeSettings settings;
 readonly Transform anchor;
 readonly Material pass;
 readonly bool native;
 readonly int leftId,rightId;
 float left,right,strength;
 public float NativeWeight {get;private set;}=1;
 public float ShaderOpacity=>strength;
 public bool Available=>pass&&anchor;
 static readonly int TransformId=Shader.PropertyToID("_CBLidToBind"),A=Shader.PropertyToID("_CBLidA"),B=Shader.PropertyToID("_CBLidB"),
  Shape=Shader.PropertyToID("_CBLidShape"),Tone=Shader.PropertyToID("_CBLidTone"),Blend=Shader.PropertyToID("_CBLidBlend"),
  Env=Shader.PropertyToID("_CBLidEnv"),Extra=Shader.PropertyToID("_CBLidExtra"),Region=Shader.PropertyToID("_CBLidRegion"),
  Atlas=Shader.PropertyToID("_CBLidAtlas");
 internal LidShade(EyeLayout layout,SkinnedMeshRenderer skin,EyeSettings values,bool attached){
  map=layout.lids;settings=values;native=layout.shadow>=0;
  if(native||!attached||map==null||!map.Ready||!EyeDriver.Filter||EyeDriver.Filter.passCount<2)return;
  var bones=skin.bones;
  if(map.head>=bones.Length||!bones[map.head])return;
  anchor=bones[map.head];
  int l=skin.sharedMesh.GetBlendShapeIndex("L_blink_pose"),r=skin.sharedMesh.GetBlendShapeIndex("R_blink_pose");
  leftId=map.swap?r:l;rightId=map.swap?l:r;
  pass=new Material(EyeDriver.Filter){hideFlags=HideFlags.HideAndDontSave};
  // Some combined corneas sit in front of the depth-writing sclera. Only
  // validated optical tags receive this pass. Foreground hair still occludes it.
  pass.SetInt("_CBLidDepth",(int)(map.Mixed?CompareFunction.LessEqual:CompareFunction.Equal));
 }
 public static float Fraction(EyeShadowMode mode,bool native,bool ready,float mix){
  // Keep the legacy mode values and API. A native slot owns the full opacity budget.
  return native||!ready||mode==EyeShadowMode.Native?0:1;
 }
 public void Begin(SkinnedMeshRenderer skin){
  float share=Fraction(settings.mode,native,Available,settings.hybrid);
  NativeWeight=1-share;
  if(share==0){strength=0;return;}
  strength=share*(settings.opacity<0?.32f:Mathf.Clamp01(settings.opacity));
  float Read(int index)=>index<0?0:Mathf.Clamp01(skin.GetBlendShapeWeight(index)*.01f);
  left=Read(leftId);right=Read(rightId);
 }
 public void FromNative(float alpha){strength=(1-NativeWeight)*Mathf.Clamp01(alpha);}
 internal bool CanRecord(float distance)=>settings.enabled&&strength>.0001f&&distance<28&&Available;
 internal void Record(CommandBuffer cmd,SkinnedMeshRenderer skin,Material mat,int slot,EyeLight light,float distance,bool night,ref bool bound){
  if(slot>=map.regions.Length)return;
  int kind=map.regions[slot];if(kind==0)return;
  var s=settings;
  if(!bound){
   float gain=strength*(1-CharacterDetail.Fade(distance,14,28));
   var color=s.shadowColor;
   float warmth=s.shadowTint;
   cmd.SetGlobalMatrix(TransformId,map.inverseBind*anchor.worldToLocalMatrix);
   cmd.SetGlobalVector(A,map.left);cmd.SetGlobalVector(B,map.right);
   cmd.SetGlobalVector(Shape,new Vector4(s.coverage,s.softness,s.curve,s.offset));
   cmd.SetGlobalVector(Tone,new Vector4(Mathf.Clamp01(color.r+.18f*warmth),Mathf.Clamp01(color.g),Mathf.Clamp01(color.b-.18f*warmth),gain));
   cmd.SetGlobalVector(Blend,new Vector4(s.irisShadow,s.whiteShadow,s.highlightGuard,s.shade));
   cmd.SetGlobalVector(Env,new Vector4(light.direction.x,light.direction.y,light.level,light.beam));
   cmd.SetGlobalVector(Extra,new Vector4(s.socket,s.sphere,s.lash,night?0:s.tear));
   bound=true;
  }
  cmd.SetGlobalVector(Region,new Vector4(kind,left,right,s.cornea));
  var tex=mat.HasProperty("_MainTex")?mat.GetTexture("_MainTex"):null;
  cmd.SetGlobalTexture(Atlas,tex?tex:Texture2D.grayTexture);
  cmd.DrawRenderer(skin,pass,slot,1);
  cmd.SetGlobalTexture(Atlas,Texture2D.grayTexture);
 }
 public void Dispose(){EyeDriver.Free(pass);}
}
public sealed partial class Portrait {
 // Per tracked skin, mounted only on first use. Never modify source materials.
 sealed class ExpressionPaint {
  readonly Material pass;
  readonly Matrix4x4 toBind;
  readonly Transform head;
  readonly Vector4 eyes;
  readonly LidMap lids;
  readonly int[] slots;
  readonly int[] iris;
  readonly bool[] light;
  static readonly int Bind=Shader.PropertyToID("_CBMoodBind"),Eyes=Shader.PropertyToID("_CBMoodEyes"),
   Left=Shader.PropertyToID("_CBMoodLeft"),Right=Shader.PropertyToID("_CBMoodRight"),
   Parameters=Shader.PropertyToID("_CBMoodParams"),Tint=Shader.PropertyToID("_CBMoodColor");
  static readonly int UVLeft=Shader.PropertyToID("_CBMoodUVLeft"),UVRight=Shader.PropertyToID("_CBMoodUVRight"),
   Source=Shader.PropertyToID("_CBMoodSource"),Dye=Shader.PropertyToID("_CBMoodDye"),
   BaseTex=Shader.PropertyToID("_MainTex"),BaseTint=Shader.PropertyToID("_Color");
  float shadow,empty,lastHue=-1;
  Color color;
  internal ExpressionPaint(Surface draw,EyeLayout layout){
   if(!draw.head||!EyeDriver.Filter||draw.host)return;
   int index=Array.IndexOf(draw.skin.bones,draw.head);
   var poses=draw.mesh.bindposes;
   if(index<0||index>=poses.Length)return;
   head=draw.head;
   toBind=poses[index].inverse;
   lids=layout?.lids;
   eyes=draw.socketBind;
   if(lids!=null&&lids.Ready){
    var pair=(lids.left+lids.right)*.5f;
    eyes=new Vector4(pair.x,pair.y,0,(lids.right.x-lids.left.x)*.5f);
   }
   if(eyes.w<=.001f)return;
   var faceSlots=new List<int>();
   var irisSlots=new List<int>();
   for(int i=0;i<draw.paint.Length;i++){
    if(draw.regions[i].x>.5f){
     var b=draw.SlotBounds(i);
     if(b.max.y>=eyes.y-.68f*eyes.w&&b.min.y<=eyes.y+2.6f*eyes.w)faceSlots.Add(i);
    }
    if(lids!=null&&lids.Ready&&lids.Iris&&i<lids.regions.Length&&lids.regions[i]>=2)irisSlots.Add(i);
   }
   slots=faceSlots.ToArray();iris=irisSlots.ToArray();
   if(iris.Length>0&&layout.Has(EyePart.Light)){
    light=new bool[draw.paint.Length];
    for(int i=0;i<light.Length;i++)light[i]=layout.slots[i]==EyePart.Light;
   }
   var m=new Material(EyeDriver.Filter){hideFlags=HideFlags.HideAndDontSave};
   if(m.FindPass("ExpressionShade")!=2||m.FindPass("ExpressionIris")!=3){Free(m);return;}
   m.SetInt("_CBLidDepth",(int)(lids?.Mixed==true?CompareFunction.LessEqual:CompareFunction.Equal));
   pass=m;
  }
  public void Set(float shade,float irisWeight,float hue){
   shadow=shade;empty=irisWeight;
   if(empty>0&&lastHue!=hue){color=Color.HSVToRGB(Mathf.Repeat(.60f+hue,1),.58f,.55f);lastHue=hue;}
  }
  public bool Active(float distance)=> (shadow>0||empty>0)&&distance<28&&pass&&head;
  public bool HideLight(int slot,float distance)=>light!=null&&empty>=.999f&&distance<=18&&light[slot];
  public void Record(CommandBuffer cmd,Surface draw){
   float fade=1-CharacterDetail.Fade(draw.distance,18,28);
   cmd.SetGlobalMatrix(Bind,toBind*head.worldToLocalMatrix);
   cmd.SetGlobalVector(Eyes,eyes);
   var p=new Vector4(shadow*fade,empty*fade,0,draw.stableRest?2:1);
   if(shadow>0){
    cmd.SetGlobalVector(Parameters,p);
    foreach(int i in slots)cmd.DrawRenderer(draw.skin,pass,i,2);
   }
   if(empty<=0||iris.Length==0)return;
   cmd.SetGlobalVector(Left,lids.left);
   cmd.SetGlobalVector(Right,lids.right);
   var env=draw.scene.optic;
   float gain=draw.preview?1:Mathf.Clamp(.26f+env.level+.45f*env.beam,.26f,1);
   if(lastHue>0)cmd.SetGlobalVector(Tint,new Vector4(color.r*gain,color.g*gain,color.b*gain,0));
   bool auto=lastHue<=0;
   foreach(int i in iris){
    if(auto){
     var mat=draw.paint[i];
     var tex=mat.HasProperty(BaseTex)?mat.GetTexture(BaseTex):null;
     var a=lids.irisUV[2*i];var b=lids.irisUV[2*i+1];
     if(tex&&(a.z>0||b.z>0)){
      cmd.SetGlobalTexture(Source,tex);
      cmd.SetGlobalVector(UVLeft,a);
      cmd.SetGlobalVector(UVRight,b);
      cmd.SetGlobalVector(Dye,mat.HasProperty(BaseTint)?mat.GetVector(BaseTint):Vector4.one);
      cmd.SetGlobalVector(Tint,new Vector4(color.r*gain,color.g*gain,color.b*gain,gain));
     }else cmd.SetGlobalVector(Tint,new Vector4(color.r*gain,color.g*gain,color.b*gain,0));
    }
    p.z=lids.regions[i];
    cmd.SetGlobalVector(Parameters,p);
    cmd.DrawRenderer(draw.skin,pass,i,3);
   }
   if(auto)cmd.SetGlobalTexture(Source,Texture2D.grayTexture);
  }
  public void Release(){Free(pass);}
 }
 public void SetExpressionPaint(SkinnedMeshRenderer skin,float shadow,float empty,float hue){
  if(!skin||!tracked.TryGetValue(skin,out var draw)||draw.host)return;
  if(draw.mood==null){
   if(shadow<=0&&empty<=0)return;
   draw.mood=new ExpressionPaint(draw,sceneProfile.optics);
  }
  draw.mood.Set(Mathf.Clamp01(shadow),Mathf.Clamp01(empty),Mathf.Clamp01(hue));
 }
 public void BindLids(SkinnedMeshRenderer skin,LidShade value){
  if(skin&&tracked.TryGetValue(skin,out var draw))draw.lids=value;
 }
}
}

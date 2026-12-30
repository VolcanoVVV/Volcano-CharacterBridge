using System;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterBridge {
// A role owns its controls. Only the per-instance layer below touches a renderer.
public sealed class FacePose {
 public enum Policy { Blend, DefaultOnly, AnimationOnly }
 public sealed class Channel {
  public string key,title,group;
  public int shape,lids,morph;
  public float value;
 }
 public readonly List<Channel> channels=new List<Channel>();
 // These channels never identify mesh shapes or PMX morphs.
 int paintOffset=-1;
 internal void AddPaint(){
  if(paintOffset>=0||channels.Count==0)return;
  paintOffset=channels.Count;
  void Paint(string key,string title)=>channels.Add(new Channel{key=key,title=title,group="特效",shape=-1,morph=-1});
  Paint("upperShadow","上半脸阴影");
  Paint("emptyIris","失神眼 · 去高光");
  Paint("irisHue","失神眼 · 色相");
 }
 internal bool HasPaint=>paintOffset>=0&&(channels[paintOffset].value>0||channels[paintOffset+1].value>0);
 internal void Paint(Portrait portrait,SkinnedMeshRenderer skin,float gain){
  if(paintOffset<0)return;
  portrait.SetExpressionPaint(skin,channels[paintOffset].value*gain,channels[paintOffset+1].value*gain,channels[paintOffset+2].value);
 }
 public Policy mode;
 public float animation=.5f;
 public bool enabled=true;
 public bool selected;
 internal bool skipNative; // Set only by the config synchronizer after scanning all channels.
 public float micro=1f,shortest=3,longest=5;
 // Only channel metadata is shared by convention. Never write live weights to the role.
 internal FacePose Instance(){
  var copy=new FacePose{paintOffset=paintOffset};
  foreach(var c in channels)copy.channels.Add(new Channel{
   key=c.key,title=c.title,group=c.group,lids=c.lids,shape=c.shape,morph=c.morph
  });
  return copy;
 }
 internal static void Examples(HashSet<string> keys,Action<string,string,string,Dictionary<string,float>> emit){
  void Add(string id,string name,string trigger,params (string key,float weight)[] parts){
   var values=new Dictionary<string,float>(StringComparer.Ordinal);
   foreach(var part in parts)if(keys.Contains(part.key))values[part.key]=part.weight;
   if(values.Count>0)emit(id,name,trigger,values);
  }
  string lid = keys.Contains("upperL") && keys.Contains("upperR") ? "upper" : "close";
  Add("focus","凝神","aiming",(lid+"L",.40f),(lid+"R",.40f),("halfEye",.3f),("browFirm",.4f));
  Add("fire","开火压眉","shot",("lowerL",.76f),("lowerR",.76f),("browInL",.50f),("browInR",.50f),
      (keys.Contains("browMad")?"browMad":"browDown",.76f));
  Add("aversion","厌恶",null,("noseWrinkle",.82f),("upperLipUpL",.42f),("frownR",.51f),
      ("upperL",.32f),("upperR",.48f),("squeezeR",.4f),
      ("innerEyeL",.40f),("lowerL",.3f),("lower",.42f),("halfEye",.48f),("browMad",.50f));
  Add("anger","怒目",null,("wideEyeL",.8f),("wideEyeR",.8f),("wideEye",.55f),
      ("browInL",.85f),("browInR",.85f),("browCenterDown",.82f),("lowerL",.74f),
      ("lowerR",.74f),("browMad",.7f),("frownL",.24f),("frownR",.24f),("lower",.28f));
  Add("question","疑惑",null,("raiseL",.98f),("lowerR",.46f),("wideEyeL",.48f),("upperR",.30f),
      ("squeezeR",.35f),("narrowR",.28f),("browSad",.55f),("open",.21f));
 }
 internal FacePose(){}
 public FacePose(Mesh mesh,PmxPerformance data){
  if(!mesh)return;
  var used=new HashSet<int>();
  void Add(string key,string group,string title,int lids,string name,string aliases){
   int morph=-1,id=-1;
   if(data?.morphs!=null&&(name.Length>0||aliases.Length>0)){
    foreach(string candidate in (name.Length==0?aliases:name+"|"+aliases).Split('|')){
     if(candidate.Length==0)continue;
     morph=Array.FindIndex(data.morphs,m=>m.name==candidate&&!string.IsNullOrEmpty(m.shape));
     if(morph>=0)break;
    }
    if(morph>=0)id=mesh.GetBlendShapeIndex(data.morphs[morph].shape);
   }
   if(id<0&&aliases.Length>0)foreach(string candidate in aliases.Split('|')){
    id=mesh.GetBlendShapeIndex(candidate);
    if(id>=0){morph=-1;break;}
   }
   if(id>=0&&used.Add(id))channels.Add(new Channel{key=key,group=group,title=title,lids=lids,shape=id,morph=morph});
  }
  // Semantic MMD names and standard SDK aliases only. Never expose arbitrary
  // non-facial morphs as facial controls.
  void Mouth(string k,string label,string source,string alias="")=>Add(k,"嘴部",label,0,source,alias);
  Mouth("open","张嘴 · 啊","あ|あ２","jaw_open_pose|jawOpen");
  Mouth("i","横向开口 · 咿","い","mouth_i");
  Mouth("u","嘟嘴 · 呜","う","mouth_u|phoneme_oo_pose");
  Mouth("e","扁口 · 诶","え","mouth_e");
  Mouth("o","圆口 · 哦","お","mouth_o");
  Mouth("wide","嘴唇拉宽","口横広げ","lip_corner_wide_pose");
  Mouth("narrow","嘴唇收窄","口横狭め","lip_corner_narrow_pose");
  Mouth("lift","嘴角上扬","口角上げ|にっこり","grin|smile_pose");
  Mouth("lower","嘴角下压","口角下げ|∧","frown|frown_pose");
  Mouth("grin","咧嘴笑","ワ|にやり");
  Mouth("cat","弯嘴","ω");Mouth("tongue","吐舌","ぺろっ|てへぺろ","tongue");
  void Brow(string k,string label,string source,string alias="")=>Add(k,"眉毛",label,0,source,alias);
  Brow("browUp","抬眉","上","brow_up|brow_up_pose");
  Brow("browDown","压眉","下|+下","brow_down|brow_down_pose");
  Brow("browSad","八字眉","困る");Brow("browMad","皱眉","怒り");
  Brow("browFirm","认真眉","真面目");Brow("browJoy","笑眉","にこり");
  Brow("browCenterUp","眉心上提","","C_glabella_up_pose|browInnerUp");
  Brow("browCenterDown","眉心下压","","C_glabella_down_pose");
  Add("noseWrinkle","面颊","皱鼻",0,"","C_nose_wrinkler_pose");
  Add("puff","面颊","鼓腮",0,"ぷくー","cheekPuff");
  Mouth("jawUp","下颌上收","","jaw_up_pose");
  Mouth("jawBack","下颌后收","","jaw_back_pose");
  Mouth("jawForward","下颌前伸","","jaw_forward_pose|jawForward");
  Mouth("jawLeft","下颌左移","","jaw_left_pose|jawLeft");
  Mouth("jawRight","下颌右移","","jaw_right_pose|jawRight");
  Mouth("mouthUp","嘴部上移","","mouth_up_pose");
  Mouth("mouthDown","嘴部下移","","mouth_down_pose");
  Mouth("pucker","撅嘴","","mouthPucker");
  Mouth("funnel","拢唇","","mouthFunnel");
  Mouth("press","抿唇 · M/B/P","","phoneme_mbp_pose");
  Mouth("bite","唇齿 · F/V","","phoneme_fv_pose");
  Mouth("ch","收唇 · CH","","phoneme_ch_pose");
  Mouth("tongueUp","舌尖上抬","","tongue_up_pose");
  Mouth("tongueDown","舌尖下压","","tongue_down_pose");
  Mouth("tongueBack","舌头后收","","tongue_back_pose");
  Mouth("tongueOut","舌头前伸","","tongue_forward_pose|tongueOut");
  foreach(string side in new[]{"L","R"}){
   string s=side=="L"?"左":"右";
   int mask=side=="L"?1:2;
   string end=side=="L"?"Left":"Right";
   string Native(string suffix,string ark="")=>side+"_"+suffix+"_pose"+(ark==""?"":"|"+ark+end);
   Brow("raise"+side,s+"侧抬眉",s+"上",Native("brow_up","browOuterUp"));
   Brow("lower"+side,s+"侧压眉",s+"下",Native("brow_down","browDown"));
   Brow("browIn"+side,s+"眉内收","",Native("brow_squeeze_in"));
   Add("upper"+side,"眼睑",s+"上眼睑下压",mask,"",Native("upper_lid")+"|"+Native("upperLidDown"));
   Add("lowerLid"+side,"眼睑",s+"下眼睑上提",mask,"",Native("lower_lid")+"|"+Native("lowerLidUp"));
   Add("close"+side,"眼睑",s+"眼闭合",mask,"",Native("blink","eyeBlink"));
   Add("wideEye"+side,"眼睑",s+"眼睁大",mask,"",Native("wide","eyeWide"));
   Add("squeeze"+side,"眼睑",s+"眼睑收紧",mask,"",Native("squeeze","eyeSquint"));
   Add("innerEye"+side,"眼睑",s+"眼内侧眯起",mask,"",Native("squint_inner"));
   Add("cheek"+side,"面颊",s+"脸颊上提",0,"",Native("cheek_up","cheekSquint"));
   Add("nose"+side,"面颊",s+"侧皱鼻",0,"",Native("nose_wrinkler","noseSneer"));
   Mouth("lift"+side,s+"嘴角上扬","",Native("smile","mouthSmile"));
   Mouth("frown"+side,s+"嘴角下压","",Native("frown","mouthFrown"));
   Mouth("stretch"+side,s+"嘴角拉宽","",Native("lip_corner_wide","mouthStretch"));
   Mouth("narrow"+side,s+"嘴角内收","",Native("lip_corner_narrow"));
   Mouth("upperLipUp"+side,s+"上唇上提","",Native("upper_lip_raiser","mouthUpperUp"));
   Mouth("upperLipDown"+side,s+"上唇下压","",Native("upper_lip_lower"));
   Mouth("lowerLipUp"+side,s+"下唇上提","",Native("lower_lip_up"));
   Mouth("lowerLipDown"+side,s+"下唇下拉","",Native("lower_lip_down","mouthLowerDown"));
   Mouth("lipPress"+side,s+"侧压唇","",Native("lip_press","mouthPress"));
   Mouth("dimple"+side,s+"侧酒窝","",Native("dimple","mouthDimple"));
  }
  Add("wideEye","眼部","睁大双眼",3,"びっくり","surprise|wide_pose");
  Add("halfEye","眼部","半睁眼",3,"じと目","");
  Add("softEye","眼部","笑眼",3,"笑い|笑い++","");
  Add("sharpEye","眼部","锐利眼神",3,"ｷﾘｯ","");
  Add("pupilSize","眼部","缩小瞳孔",0,"瞳小","");
  Add("catchlight","眼部","减弱眼部高光",0,"ハイライト消","");
 }
 public struct Mix {
  public float manual,clip;
  public static Mix Normal=>new Mix{manual=1,clip=1};
 }
 public Mix Resolve(bool preview,bool dancing,bool authored,float weight){
  if(!enabled&&!preview)return new Mix{clip=1};
  if(!dancing||(!selected&&mode!=Policy.DefaultOnly))return Mix.Normal;
  if(mode==Policy.Blend&&!authored)return Mix.Normal;
  float a=mode==Policy.DefaultOnly?0:mode==Policy.AnimationOnly?1:Mathf.Clamp01(animation);
  return new Mix{manual=Mathf.Lerp(1,1-a,weight),clip=a};
 }
}

// Native channels are restored before the next clip sample. PMX channels join
// the morph graph in PmxPlayer, which already provides easing and restoration.
internal sealed class NativeFace {
 readonly SkinnedMeshRenderer skin;
 readonly int left,right;
 readonly List<(int index,float weight)> restore=new List<(int,float)>();
 public NativeFace(SkinnedMeshRenderer s){
  skin=s;var mesh=s.sharedMesh;
  int Blink(string key,string alias){int i=mesh.GetBlendShapeIndex(key);return i>=0?i:mesh.GetBlendShapeIndex(alias);}
  left=Blink("L_blink_pose","eyeBlinkLeft");right=Blink("R_blink_pose","eyeBlinkRight");
 }
 public void Clear(){
  if(skin)foreach(var pair in restore)skin.SetBlendShapeWeight(pair.index,pair.weight);
  restore.Clear();
 }
 public void Apply(FacePose pose,float gain){
  if(pose==null||pose.skipNative||gain<=0)return;
  // Read a lid at most once and only if a live channel needs it.
  float l=-1,r=-1;
  float Lid(int i,ref float cached){
   if(cached<0)cached=i<0?0:Mathf.Clamp01(skin.GetBlendShapeWeight(i)*.01f);
   return cached;
  }
  for(int pass=0;pass<2;pass++)foreach(var c in pose.channels){
   if(c.shape<0||c.morph>=0||c.value<=0)continue;
   bool closing=c.shape==left||c.shape==right;
   if(closing!=(pass==0))continue;
   float before=skin.GetBlendShapeWeight(c.shape);
   float closed=closing?Mathf.Clamp01(before*.01f):
    Mathf.Max((c.lids&1)!=0?Lid(left,ref l):0,(c.lids&2)!=0?Lid(right,ref r):0);
   if(closed>=1)continue;
   float value=before+100*c.value*gain*(1-closed);
   restore.Add((c.shape,before));skin.SetBlendShapeWeight(c.shape,Mathf.Clamp(value,0,100));
  }
 }
}
}

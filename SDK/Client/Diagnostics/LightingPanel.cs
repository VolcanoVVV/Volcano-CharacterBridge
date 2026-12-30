using BepInEx.Configuration;
using CharacterBridge.Diagnostics;
using UnityEngine;

using KeyboardShortcut=BepInEx.Unity.IL2CPP.Configuration.KeyboardShortcut;
namespace CharacterBridge {
internal sealed partial class WorkshopRuntime {
 ConfigEntry<KeyboardShortcut> lightPanelKey,lightCompareKey,lightPreviousKey;
 ConfigEntry<KeyboardShortcut> dayModeKey,freezeKey,skyTraceKey;
 ConfigEntry<bool> showLighting;
 // Session-only controls. No new persisted defaults on an existing install.
 static readonly KeyboardShortcut ambientModeKey=new(KeyCode.F1,KeyCode.LeftControl);
 AmbientModeP0 ambientMode=AmbientModeP0.Observe;
 internal AmbientObserver Ambient {get; private set;}
 string AmbientLabel => ambientMode switch {
  AmbientModeP0.Selected=>"Selected 未验证 · 回退 Legacy",
  AmbientModeP0.Legacy=>"Legacy · 仅旧表",
  _=>"Observe · 旧版出画"
 };
 Portrait.LightReport lightSample;
 Portrait.SkyReading selectedSky;
 int lightFrame=-1;
 float nextLightText;
 GUIStyle lightStyle;
 string lightText;
 void SetupLightPanel(){
  log("Ambient P0.1 mode=Observe capture=off output=Legacy selected=NoVerifiedWorldSky");
  lightPanelKey=General("诊断","光照面板按键",new KeyboardShortcut(KeyCode.F6,KeyCode.LeftControl),"查看光照 3.5 的输入与当前路径。关闭面板会结束记录并恢复临时设置。");
  lightCompareKey=General("诊断","光照对比按键",new KeyboardShortcut(KeyCode.F7,KeyCode.LeftControl),"面板开启时临时对比旧版光照。关闭面板后恢复配置。");
  lightPreviousKey=General("诊断","光照 3.3 对比按键",new KeyboardShortcut(KeyCode.F5,KeyCode.LeftControl),"光照面板打开时，临时停用平滑自阴影、顶灯、彩灯、点灯高光稳定与夜空调整。关闭面板后恢复。");
  dayModeKey=General("诊断","日间光照对照",new KeyboardShortcut(KeyCode.F4,KeyCode.LeftControl),"打开光照面板后依次切换 3.4、仅漫射、仅开口、组合和当前配置。预设对照使用 0.75 的漫射强度。");
  freezeKey=General("诊断","暂存天光漫射",new KeyboardShortcut(KeyCode.F3,KeyCode.LeftControl),"仅诊断使用。暂时固定当前角色的漫射输入。直射、灯光、投影继续更新。进入密室或离开场景后释放样本。");
  skyTraceKey=General("诊断","记录战局光照",new KeyboardShortcut(KeyCode.F2,KeyCode.LeftControl),"面板开启时记录场景与相机坐标、采样命中和受光值。再按一次写入本地 CharacterBridge/Lighting，最多 1800 组。性能采集时停用。");
  showLighting=General("诊断","显示光照面板",false,"显示实际渲染相机、场景采样和漫反射曝光。默认隐藏。");
 }
 void ResetLightPanel(){
  ResetSkyStudy();
  lastLighting=showLighting.Value;
  Portrait.Compare33=Portrait.CompareV2=false;
  Portrait.ObserveLight=showLighting.Value?CaptureLight:null;
  lightSample=default;lightFrame=-1;lightText=null;nextLightText=0;
 }
 void CaptureLight(Portrait.LightReport sample){
  if(lightFrame==Time.frameCount){
   // Prefer the world actor when a preview camera also draws this frame.
   if(lightSample.preview!=sample.preview){if(sample.preview)return;}
   else if(lightSample.host!=sample.host){if(sample.host)return;}
   else if(lightSample.distance<=sample.distance)return;
  }
  if(sample.dayReading!=null){
   selectedSky??=new Portrait.SkyReading();
   selectedSky.Capture(sample.dayReading,skyTrace!=null);
   sample.dayReading=selectedSky;
  }
  lightFrame=Time.frameCount;lightSample=sample;
 }
 bool lastLighting;
 void LightPanelTick(){
  var result=traceResult;
  if(result!=null){traceResult=null;log(result);Notice(result,9);}
  if(skyTrace!=null&&lightFrame>=0&&Time.frameCount-lightFrame<=4&&skyTrace.Wants(lightSample)
     &&lightSample.camera&&skyTrace.Add(lightSample,lightSample.camera.name))EndSkyTrace();
  if(Ambient?.Log.Full==true)EndSkyTrace();
  if(Application.isFocused&&!Blocks&&(Input.GetKeyDown(lightPanelKey.Value.MainKey)||showLighting.Value&&bench==null&&
     (Input.GetKeyDown(lightCompareKey.Value.MainKey)||Input.GetKeyDown(lightPreviousKey.Value.MainKey)||
      Input.GetKeyDown(dayModeKey.Value.MainKey)||Input.GetKeyDown(freezeKey.Value.MainKey)||Input.GetKeyDown(skyTraceKey.Value.MainKey)||Input.GetKeyDown(ambientModeKey.MainKey)))&&!TypingInGame()){
   if(lightPanelKey.Value.IsDown())showLighting.Value=!showLighting.Value;
   else if(!showLighting.Value||bench!=null)return;
   else if(ambientModeKey.IsDown()){
    if(skyTrace!=null)Notice("先保存本段记录再切换来源");
    else{
     ambientMode=(AmbientModeP0)(((int)ambientMode+1)%3);
     Notice(AmbientLabel);
     log("Ambient P0.1 "+AmbientLabel);
     nextLightText=0;
    }
   }else if(skyTraceKey.Value.IsDown()){
    if(skyTrace!=null)EndSkyTrace();
    else if(!savingSky){
     Ambient=ambientMode==AmbientModeP0.Observe?new AmbientObserver(log):null;
     skyTrace=new SkyTrace();lightFrame=-1;Portrait.TraceSky=true;
     Notice(AmbientLabel+" · 再按一次保存");
    }
    nextLightText=0;
   }else if(dayModeKey.Value.IsDown()){
    Portrait.Compare33=Portrait.CompareV2=Portrait.FreezeSky=false;
    Portrait.DayOverride=(Portrait.DayMode)(((int)Portrait.DayOverride+1)%5);
    lightFrame=-1;nextLightText=0;log("Lighting 3.5 mode="+Portrait.DayOverride);
   }else if(freezeKey.Value.IsDown()&&!Portrait.Compare33&&!Portrait.CompareV2){
    Portrait.FreezeSky=!Portrait.FreezeSky;
    nextLightText=0;
   }else if(lightPreviousKey.Value.IsDown()||lightCompareKey.Value.IsDown()){
    Portrait.FreezeSky=false;Portrait.DayOverride=Portrait.DayMode.Configured;
    bool previous=lightPreviousKey.Value.IsDown();
    Portrait.Compare33=previous&&!Portrait.Compare33;
    Portrait.CompareV2=!previous&&!Portrait.CompareV2;
    lightFrame=-1;nextLightText=0;
    log("Lighting A/B: "+(Portrait.CompareV2?"force V2":Portrait.Compare33?"3.3":"configured"));
   }
  }
  if(lastLighting!=showLighting.Value){lastLighting=showLighting.Value;ResetLightPanel();}
  if(!showLighting.Value||Time.unscaledTime<nextLightText)return;
  nextLightText=Time.unscaledTime+.18f;
  var s=lightSample;
  string label=Portrait.CurrentDay switch {
   Portrait.DayMode.Legacy=>"A · 3.4",Portrait.DayMode.Diffuse=>"B · 仅漫射",
   Portrait.DayMode.Openings=>"C · 仅开口",Portrait.DayMode.Combined=>"D · 组合",_=>"按设置"
  };
  var title="光照 3.5   /   "+(Portrait.CompareV2?"V2 对照":Portrait.Compare33?"3.3 对照":label);
  if(Portrait.FreezeSky)title+=s.dayReading?.frozen==true?"   漫射已固定":"   等待有效漫射";
  if(skyTrace!=null)title+="   记录中 "+skyTrace.Count;
  var project=bench?.Project??comparison?.Value;
  var hint=bench!=null?"性能对照中 · "+project+"    "+compareKey.Value+"  取消":
   dayModeKey.Value+"  A–D    "+freezeKey.Value+"  固定漫射    "+skyTraceKey.Value+(skyTrace==null?"  记录":"  保存")+"\n"+
   lightPreviousKey.Value+"  3.3 对照    "+lightCompareKey.Value+"  V2 对照    "+lightPanelKey.Value+"  关闭"+
   "\n"+compareKey?.Value+"  "+(bench==null?"下次采集":"正在采集")+" · "+project;
  if(bench==null)hint="左 Ctrl + F1   P0   "+AmbientLabel+"\n"+
    (Ambient!=null?Ambient.Status+"\n":"")+hint;
  if(lightFrame<0||Time.frameCount-lightFrame>4||!s.camera){
   lightSample=default;
   lightText=title+"\n等待可见的 Portrait 角色，热成像走原生路径\n"+hint;
   return;
  }
  static string Age(bool valid,float t)=>valid?$"{t*1000:F0} ms":"无样本";
  string meter=s.clipped?"过曝":s.meter<0?"无样本":$"{s.meter:F3} / {Age(true,s.meterAge)}";
  string mode=s.path=="3.0"?$"画面 {meter}   散射 {s.local:F3}   有效光 {s.energy:F3}\n漫反射目标 {s.target:F2}   平滑后 {s.level:F2}":"自适应曝光未参与";
  string path=s.incident?"原生采样":s.unified?"统一受光":s.path;
  if(s.unified&&s.path=="SceneReceiver"){
   var v=s.dayReading;
   string side=v?.measured!=true?"未测":v.rawSide<=0?"实测零":v.rawSide.ToString("P0");
   mode=$"侧向开口 {side}   天光补量 {s.skyFill:F3}   材质日照 {s.dayMix:F2}";
   if(v!=null){
    string source=v.held?"短时沿用":!s.skyValid?"缺样":s.skyAge>.55f?"过期":s.zenith>=97?"夜间":v.skyLevel==0?"实测黑":!v.available?"未接入":"有效";
    mode+=$"\n{v.provider??"场景"} · {source}   天空 {v.skyLevel:F3}   可达 {v.reach:F2}   漫射 {s.shade:F2}"+
     $"\n原始遮阳 {v.rawBlocked:P0}   顶 {v.rawCover:P0}   封闭 {v.rawEnclosure:P0}   侧向平滑 {s.side:P0}"+
     $"\n场强 {v.field:F3}   亮部权重 {v.bright:F2}   本轮 {v.rays} 条射线   t {v.now:F2}";
   }
   if(s.glass>0)mode+=$"   透明 ×{s.glass:F2}";
  }
  if(s.reason!=null)mode+="  ·  "+s.reason;
  string key=s.lamp==0?"场景":$"局部 #{s.lamp}";
  string probe=s.probeValid?$"{s.probe:F3} / {Age(true,s.probeAge)}":"无样本";
  mode+=$"\n天空 {Age(s.skyValid,s.skyAge)}   探针 {probe}   补光下限 {s.minimum:F3}   帧 {s.frame}"+
   $"\n投影 {key}  ({s.axis.x:F2}, {s.axis.y:F2}, {s.axis.z:F2})   权重 {s.weight:F2}"+
   $"\n头 / 胸 {s.head:F2} / {s.chest:F2}   眼部 ({s.eye.x:F2}, {s.eye.y:F2}, {s.eye.z:F2})";
  if(s.unified&&!s.incident&&s.path=="SceneReceiver"){
   static string RGB(Color a)=>$"{a.r:F3}/{a.g:F3}/{a.b:F3}";
   mode+=$"\n顶灯上限 {s.topMix:F2}   本色 {s.dyeMix:F2}   冷色 {s.skyTint:F2}   共享 {s.sharedMix:F2}"+
     $"\n天顶角 {(s.zenith>=0?s.zenith.ToString("F1")+"°":"未知")}   {s.ambientMode}   TOD {RGB(s.dome)}"+
     $"\n上半球 {RGB(s.upper)}   下半球 {RGB(s.lower)}"+
     $"\n天空输出 {RGB(s.skyOut)}   直射 {RGB(s.direct)}";
  }
  lightText=title+"\n"+s.id+"   /   "+path+"   /   "+s.camera.name+$"  {s.width}×{s.height}"+(s.hdr?"  HDR":"  LDR")+
   $"\n天光 {s.sky:F3}   日照 {s.sun:F3}   局部灯 {s.count}   材质增益 {s.gain:F2}"+
   $"\n屋顶 {s.cover:P0}   封闭 {s.enclosure:P0}   遮阳 {s.blocked:P0}   融合 {s.mix:F2}\n"+mode+"\n"+hint;
 }
 void LightPanelGUI(){
  if(showLighting?.Value!=true||string.IsNullOrEmpty(lightText)||Event.current.type!=EventType.Repaint)return;
  lightStyle??=new GUIStyle(GUI.skin.label){fontSize=15,alignment=TextAnchor.MiddleLeft,wordWrap=true,padding=new RectOffset(14,12,10,10)};
  float w=Mathf.Min(565,Screen.width-32);
  lightStyle.fontSize=Screen.height<840?13:15;
  if(w<120)return;
  var content=new GUIContent(lightText);
  while(lightStyle.fontSize>11&&lightStyle.CalcHeight(content,w)>Screen.height-100)lightStyle.fontSize--;
  var bounds=new Rect(Screen.width-w-16,84,w,lightStyle.CalcHeight(content,w));
  var color=GUI.color;
  GUI.color=new Color(.025f,.035f,.05f,.91f);GUI.DrawTexture(bounds,Texture2D.whiteTexture);
  GUI.color=Color.white;GUI.Label(bounds,lightText,lightStyle);GUI.color=color;
 }
}
}

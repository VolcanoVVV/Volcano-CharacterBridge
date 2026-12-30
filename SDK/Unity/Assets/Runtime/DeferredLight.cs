using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CharacterBridge {
public sealed partial class Portrait {
 // Experimental path for the primary opaque deferred view only. Never
 // replace an EFT material or write a mask into the game's attachments.
 // A tile lives across three camera events, so its lifetime belongs to
 // the camera view rather than to one temporary command buffer.
 sealed partial class View {
  static readonly int DiffuseId=Shader.PropertyToID("_CBIncidentBase");
  static readonly int TileId=Shader.PropertyToID("_CBIncident");
  static readonly int TileRect=Shader.PropertyToID("_CBIncidentRect");
  const int MaxTile=2048*1152; // <=18 MiB FP16; one owner per player traversal
  CommandBuffer beforeLight,afterLight;
  RenderTexture tile,check;
  ResolveArea tileArea;
  bool incidentFault,verify,pendingCheck;
  int tileWidth,tileHeight,checkToken,lastRound,attempts;
  public int CheckedPixels{get;private set;}
  public int TilePixels=>tileWidth*tileHeight;
  void ReleaseIncident(){
   if(beforeLight!=null){
    if(camera)camera.RemoveCommandBuffer(CameraEvent.BeforeLighting,beforeLight);
    beforeLight.Release();beforeLight=null;
   }
   if(afterLight!=null){
    if(camera)camera.RemoveCommandBuffer(CameraEvent.AfterLighting,afterLight);
    afterLight.Release();afterLight=null;
   }
   if(tile){tile.Release();Free(tile);}
   if(check){check.Release();Free(check);}
   tile=check=null;tileArea=default;tileWidth=tileHeight=0;
   checkToken++;pendingCheck=verify=false;CheckedPixels=lastRound=attempts=0;
  }
  void RecordTile(CommandBuffer cb,int pass){
   cb.Clear();
   cb.SetGlobalVector(TileRect,tileArea.TileRect);
   cb.SetGlobalTexture(DiffuseId,BuiltinRenderTextureType.GBuffer0);
   cb.Blit(BuiltinRenderTextureType.CameraTarget,tile,receiver,pass);
   cb.SetGlobalTexture(DiffuseId,Texture2D.blackTexture);
   cb.SetGlobalVector(TileRect,Vector4.zero);
   cb.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
  }
  bool AllocateTile(ResolveArea area){
   int Round(int n,int max)=>Math.Min(max,(n+127)&~127);
   int w=Round(area.right-area.left,width),h=Round(area.top-area.bottom,height);
   if(w<=0||h<=0||(long)w*h>MaxTile)return false;
   // Reuse a moving crop without reallocating when its bounds jitter.
   int keepW=Math.Max(w,tileWidth),keepH=Math.Max(h,tileHeight);
   if((long)keepW*keepH<=MaxTile){w=keepW;h=keepH;}
   if(!tile||!tile.IsCreated()||tileWidth!=w||tileHeight!=h){
    ReleaseIncident();
    tile=new RenderTexture(w,h,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear){
     name="CharacterBridge incident light",hideFlags=HideFlags.HideAndDontSave,
     filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
    if(!tile.Create()||tile.format!=RenderTextureFormat.ARGBHalf)throw new NotSupportedException("FP16 tile");
    tileWidth=w;tileHeight=h;
    beforeLight=new CommandBuffer{name=capture.name+" incident before"};
    afterLight=new CommandBuffer{name=capture.name+" incident after"};
    camera.AddCommandBuffer(CameraEvent.BeforeLighting,beforeLight);
    camera.AddCommandBuffer(CameraEvent.AfterLighting,afterLight);
   }
   int x=Math.Clamp((area.left+area.right-w)/2,0,width-w);
   int y=Math.Clamp((area.bottom+area.top-h)/2,0,height-h);
   var crop=new ResolveArea(x,y,x+w,y+h);
   if(!crop.Same(tileArea)){
    tileArea=crop;
    RecordTile(beforeLight,3);RecordTile(afterLight,4);
   }
   return true;
  }
  string IncidentReason(Batch b,in PortraitInput input,List<Surface> draws,ResolveArea area,bool orbit){
   if(incidentFault)return "接口不可用";
   if(b.IncidentOwner)return "已有主视角采样";
   if(!receiver||CompareV2||lighting==null||!(b.UnifiedOverride??lighting.unifiedResponse)||
      !lighting.sceneResponse||environmentMix<=0)return "需统一受光";
   if(early||external||orbit||!input.fixedTarget||camera.orthographic||
      camera.actualRenderingPath!=RenderingPath.DeferredShading||!camera.allowHDR)return "需固定尺寸 HDR 延迟相机";
   if(camera.targetTexture&&PortraitPlatform.Samples(camera.targetTexture)!=1)return "多重采样目标";
   if(!SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf)||
      (PortraitPlatform.BlendFormats&&!SystemInfo.SupportsBlendingOnRenderTextureFormat(RenderTextureFormat.ARGBHalf)))
    return "缺少半精度混合";
   bool eligible=false;
   foreach(var s in draws)
    if(!s.preview&&!s.performanceLight&&!s.host&&s.scene.AcceptsIncident){eligible=true;break;}
   if(!eligible)return "需战局共享接收器";
   // Backbuffer render stacks can invert the intermediate target. Cover
   // both orientations, while addressing the very same native pixel from
   // the capture and the receiver. Do not sample a mirrored silhouette.
   if(!camera.targetTexture)area=area.CoverFlip(height);
   if(!AllocateTile(area))return "区域超过 18 MiB";
   b.IncidentOwner=true;
   if(lastRound!=b.CheckRound){
    checkToken++;pendingCheck=false;attempts=CheckedPixels=0;lastRound=b.CheckRound;
   }
   verify=b.VerifyIncident;
   return null;
  }
  public string Incident(Batch b,in PortraitInput input,List<Surface> draws,ResolveArea area,bool player,bool orbit){
   if(!player||b==null||!b.Primary||!(b.DeferredOverride??lighting?.deferredExperiment??false)){
    if(beforeLight!=null)ReleaseIncident();
    return null;
   }
   try{
    string reason=IncidentReason(b,input,draws,area,orbit);
    if(reason!=null&&beforeLight!=null)ReleaseIncident();
    return reason;
   }catch(Exception e){
    ReleaseIncident();incidentFault=true;
    Debug.LogWarning("CharacterBridge deferred experiment skipped: "+e.Message);
    return "接口不可用";
   }
  }
  void BindTile(){
   capture.SetGlobalVector(TileRect,tileArea.TileRect);
   capture.SetGlobalTexture(TileId,tile);
  }
  void UnbindTile(){
   capture.SetGlobalVector(TileRect,Vector4.zero);
   capture.SetGlobalTexture(TileId,Texture2D.blackTexture);
  }
  // B warmup only. A submitted tile does not prove there was an overlap
  // between visible portrait pixels and useful direct illumination.
  void CheckTile(){
   if(!verify||pendingCheck||attempts>=3||CheckedPixels!=0)return;
   attempts++;
   try{
    if(!SystemInfo.supportsAsyncGPUReadback){CheckedPixels=-1;return;}
    if(!check){
     check=new RenderTexture(32,32,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear){
      name="CharacterBridge incident check",hideFlags=HideFlags.HideAndDontSave};
     if(!check.Create()){CheckedPixels=-1;return;}
    }
    BindTile();
    capture.Blit(visible,check,receiver,6);
    UnbindTile();
    int token=++checkToken;pendingCheck=true;
    capture.RequestAsyncReadback(check,0,TextureFormat.RGBA32,req=>{
     if(checkToken!=token)return;
     pendingCheck=false;
     try{
      if(!req.done||req.hasError){CheckedPixels=-1;return;}
      var data=req.GetData<Color32>();
      if(data.Length!=1024){CheckedPixels=-1;return;}
      int hits=0;
      for(int i=0;i<data.Length;i++)if(data[i].g>127)hits++;
      CheckedPixels=hits;
     }catch{CheckedPixels=-1;}
    });
   }catch{pendingCheck=false;CheckedPixels=-1;UnbindTile();}
  }
 }
}
}

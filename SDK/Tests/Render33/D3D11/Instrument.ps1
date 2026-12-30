param([Parameter(Mandatory)][string]$Workspace)
$ErrorActionPreference='Stop'
# Run only in a disposable clone, before launching the editor. Restore from
# SDK sources before another run. No instrumentation in the player assembly.
. "$PSScriptRoot/Fixture.ps1"
$root=[IO.Path]::GetFullPath($Workspace)
Assert-StudyRoot $root
$dest="$root/Unity/Assets"
$pending=@{};$expected=@{}
foreach($key in 'InkStudy.cs','InkStudy.shader'){
 if((Test-Path -LiteralPath "$dest/$key") -or (Test-Path -LiteralPath "$dest/$key.meta")){throw "Unexpected file $key"}
}
Assert-CbPlainPath "$PSScriptRoot/InkStudy.cs" -IgnorePins
Assert-CbPlainPath "$PSScriptRoot/InkPair.cginc" -IgnorePins
Assert-CbPlainPath "$dest/Portrait.shader"
if((Get-FileHash -LiteralPath "$dest/Portrait.shader").Hash -ne (Get-FileHash -LiteralPath "$kit/Unity/Assets/Portrait.shader").Hash){throw 'Mismatched stock shader'}
$rt="$root/Unity/Assets/Runtime"
function Set-StudyMarker([string]$key,[string]$replacement){
 if(($script:code.Split([string[]]@($key),[StringSplitOptions]::None)).Length -ne 2){throw "Expected one $key in $name"}
 $script:code=$script:code.Replace($key,$replacement)
}
foreach($name in 'Portrait','SceneLights','ActorShadows','GeneralBrush'){
 $file="$rt/$name.cs"
 $baseline="$kit/Unity/Assets/Runtime/$name.cs"
 Assert-CbPlainPath $file
 Assert-CbPlainPath $baseline -IgnorePins
 $expected[$file]=(Get-FileHash -LiteralPath $baseline).Hash
 if((Get-Item -LiteralPath $file).LinkType -or (Get-FileHash -LiteralPath $file).Hash -ne $expected[$file]){throw "Not a fresh copy of $name"}
 $script:code=[IO.File]::ReadAllText($file).Replace("`r","")
 if($name -eq 'Portrait'){
  Set-StudyMarker '   int w=this.width,h=height;
   float fade=1-CharacterDetail.Fade(draw.distance,18,28);' '   int w=this.width,h=height;
   float fade=1-CharacterDetail.Fade(draw.distance,18,28);
   InkStudy.Mark(capture,6);'
  Set-StudyMarker '   capture.ClearRenderTarget(false,true,Color.clear);
   capture.SetViewport(viewport);
   bool useBrush=general;' '   capture.ClearRenderTarget(false,true,Color.clear);
   capture.SetViewport(viewport);
   bool useBrush=general;
   InkStudy.Mark(capture,7);
   bool clipStudy=InkStudy.Clip(capture,w,h);
   InkStudy.BeforeGuide(capture,draw.skin,useBrush);'
  Set-StudyMarker '   InkStudy.BeforeGuide(capture,draw.skin,useBrush);' '   if(InkStudy.Pair!=null){
    if(sampleCount!=1||clipStudy)throw new InvalidOperationException("unsupported MRT study");
    InkStudy.Pair.Begin(capture,viewport);
    int[] visibleSlots=new int[draw.paint.Length];int written=0;
    for(int j=0;j<draw.paint.Length;j++){
     if(draw.glass!=null&&draw.glass[j])continue;
     if(draw.mood!=null&&draw.mood.Active(draw.distance)&&draw.mood.HideLight(j,draw.distance))continue;
     float id=useBrush?draw.brushes[j].GuideIndex(j):j+1;
     if(draw.protectEyes[j]||(useBrush?draw.brushes[j].Protected:
        draw.paint[j].HasProperty("_CBStrokeStyle")&&draw.paint[j].GetVector("_CBStrokeStyle").x>7.5f))id=-4096;
     InkStudy.Pair.Slot(capture,draw.skin,j,draw.paint[j],depth,id);
     visibleSlots[written++]=j;
    }
    InkStudy.Pair.Submit(capture,draw.skin,visibleSlots,viewport);
    capture.SetRenderTarget(new RenderTargetIdentifier(InkBuffer),BuiltinRenderTextureType.CameraTarget);
    capture.SetViewport(viewport);
   }'
  Set-StudyMarker '   BindVisible();
   capture.SetGlobalTexture(InkBuffer,new RenderTargetIdentifier(InkBuffer));' '   InkStudy.Mark(capture,8);
   if(clipStudy)capture.DisableScissorRect();
   InkStudy.Snapshot(capture,InkBuffer);
   BindVisible();
   if(clipStudy)InkStudy.Clip(capture,w,h);
   capture.SetGlobalTexture(InkBuffer,new RenderTargetIdentifier(InkBuffer));'
  Set-StudyMarker '   capture.SetGlobalTexture(InkBuffer,Texture2D.blackTexture);' '   if(clipStudy)capture.DisableScissorRect();
   InkStudy.Mark(capture,9);
   capture.SetGlobalTexture(InkBuffer,Texture2D.blackTexture);'
  Set-StudyMarker '    bool mapped=shadows.Record(' '    InkStudy.Mark(capture,1);
    bool mapped=shadows.Record('
  Set-StudyMarker '    float gain=inkCurve.y>0?' '    InkStudy.Mark(capture,2);
    float gain=inkCurve.y>0?'
  Set-StudyMarker '    mood?.Record(capture,draw);' '    mood?.Record(capture,draw);
    InkStudy.Mark(capture,3);'
  Set-StudyMarker '    if(draw.scene.Relight){' '    InkStudy.Mark(capture,4);
    if(draw.scene.Relight){'
  Set-StudyMarker '    if(mapped&&art&&(general||auditedArt))' '    InkStudy.Mark(capture,5);
    if(mapped&&art&&(general||auditedArt))'
  Set-StudyMarker '     if(!append)capture.ClearRenderTarget(false,true,Color.clear);' '     if(!append&&!InkStudy.Paired)capture.ClearRenderTarget(false,true,Color.clear);'
  Set-StudyMarker '   if(hasGlass)foreach(var draw in draws){' '   InkStudy.Mark(capture,10);
   if(hasGlass)foreach(var draw in draws){'
  Set-StudyMarker '   capture.SetGlobalFloat(RestMode,0);' '   InkStudy.Mark(capture,11);
   capture.SetGlobalFloat(RestMode,0);'
  Set-StudyMarker '  current.Region(area,append,contract);' '  InkStudy.Area=area;
  current.Region(area,append,contract);'
  Set-StudyMarker 'if(draw.protectEyes[i])continue;
    capture.SetGlobalFloat(InkIndex,i+1);' 'if(draw.protectEyes[i]||InkStudy.RemoveFine(draw.paint[i]))continue;
    capture.SetGlobalFloat(InkIndex,i+1);'
  Set-StudyMarker 'draw.brushes[i].Protected||draw.glass' 'draw.brushes[i].Protected||InkStudy.RemoveFine(draw.paint[i])||draw.glass'
  Set-StudyMarker '    float index=useBrush?' '    if(InkStudy.Empty(draw.paint[i]))continue;
    float index=useBrush?'
  $script:code=$script:code.Replace('InkStudy.RemoveFine(draw.paint[i])','InkStudy.RemoveFine(draw.paint[i])||InkStudy.Empty(draw.paint[i])')

  Set-StudyMarker '   capture.GetTemporaryRT(InkBuffer,w,h,0,FilterMode.Point,RenderTextureFormat.RGHalf,RenderTextureReadWrite.Linear,sampleCount);' '   if(!InkStudy.Paired){
   capture.GetTemporaryRT(InkBuffer,w,h,0,FilterMode.Point,RenderTextureFormat.RGHalf,RenderTextureReadWrite.Linear,sampleCount);'
  Set-StudyMarker '   bool useBrush=general;' '   }
   bool useBrush=general;'
  Set-StudyMarker '   if(useBrush)GeneralBrush.Begin(capture,draw);
   for(int i=0;i<draw.paint.Length;i++){' '   if(useBrush)GeneralBrush.Begin(capture,draw);
   if(!InkStudy.Paired)for(int i=0;i<draw.paint.Length;i++){'
  Set-StudyMarker '    if(fused&&hasVeil)capture.SetGlobalFloat(VeilId,2);' '    if(InkStudy.Paired){
     if(fused||append||early||draws.Count!=1||sampleCount!=1||gain<=0||draw.distance>=28||LineStrength<=0)throw new InvalidOperationException("invalid timing case");
     capture.GetTemporaryRT(InkBuffer,this.width,height,0,FilterMode.Point,RenderTextureFormat.RGHalf,RenderTextureReadWrite.Linear,sampleCount);
     InkStudy.Targets[0]=color;InkStudy.Targets[1]=new RenderTargetIdentifier(InkBuffer);
     capture.SetRenderTarget(InkStudy.Targets,BuiltinRenderTextureType.CameraTarget);
     capture.ClearRenderTarget(false,true,Color.clear);
     capture.SetViewport(viewport);
    }
    if(fused&&hasVeil)capture.SetGlobalFloat(VeilId,2);'
  Set-StudyMarker '    if(fused&&hasVeil)capture.SetGlobalFloat(VeilId,0);' '    if(InkStudy.Paired)BindVisible();
    if(fused&&hasVeil)capture.SetGlobalFloat(VeilId,0);'
  foreach($row in @('draw.paint[i],i,draw.artGuide|Guide','draw.paint[i],i,draw.artTrace|Trace','facePaint[i],i,fused?draw.orbitPass:0|Main','draw.paint[i],i,draw.featurePass|Features','draw.paint[i],i,draw.layerPass|Layers','draw.paint[i],i,draw.veilDepth|VeilDepth','draw.paint[i],i,draw.veilPass|Veil','draw.paint[i],i,draw.fleecePass|Fleece','draw.paint[i],i,draw.glassBack|BackGlass','draw.paint[i],i,draw.glassPass|Glass')){
   $args2,$label=$row.Split('|')
   Set-StudyMarker "capture.DrawRenderer(draw.skin,$args2);" "InkStudy.Draw(`"$label`",capture,draw.skin,$args2);"
  }
 }
 if($name -eq 'ActorShadows'){Set-StudyMarker 'cb.DrawRenderer(skin,mats[i],i,paired?pairedPass:pass);' 'InkStudy.Draw("Projection",cb,skin,mats[i],i,paired?pairedPass:pass);'}
 if($name -eq 'SceneLights'){
  Set-StudyMarker 'cmd.DrawRenderer(draw.skin,receiver,i,pass);' 'InkStudy.Draw("Receiver",cmd,draw.skin,receiver,i,pass);'
  Set-StudyMarker 'cmd.DrawRenderer(draw.skin,receiver,i,2);' 'InkStudy.Draw("RaisedIris",cmd,draw.skin,receiver,i,2);'
 }
 if($name -eq 'GeneralBrush'){Set-StudyMarker '   if(!trace){' '   if(!trace||InkStudy.Paired){'
 Set-StudyMarker 'foldMix/.69f,contourParams.w,1' 'foldMix/.69f*InkStudy.Inner,contourParams.w*InkStudy.Inner,1'
 Set-StudyMarker 'cmd.DrawRenderer(s.skin,pen,i,trace?3:2);' 'InkStudy.Draw(trace?"Trace":"Guide",cmd,s.skin,pen,i,trace?3:2);'}
 $pending[$file]=$script:code
}
$shader=[IO.File]::ReadAllText("$root/Unity/Assets/Portrait.shader").Replace("`r","")
$stop=$shader.IndexOf('  Pass {
   Name "CompositePortrait"')
if($stop -lt 0){throw 'Missing SDK pass'}
$pair=$shader.Substring(0,$stop).Replace('Shader "CharacterBridge/Portrait"','Shader "Hidden/CharacterBridge/InkStudy"').Replace(' Properties {',' Properties {
  _ProbeOwner ("Study", Vector)=(0,0,0,0)')+[IO.File]::ReadAllText("$PSScriptRoot/InkPair.cginc")
if(!$pair.Contains('Shader "Hidden/CharacterBridge/InkStudy"') -or !$pair.Contains('_ProbeOwner ("Study"')){throw 'Unexpected stock shader'}
# Check all edit markers before touching any input. Never write through an
# existing hard link. Originals are preserved for inspection outside Assets.
Assert-StudyRoot $root
$run="$root/Build/InkEdits-$([Guid]::NewGuid().ToString('N'))"
[void][IO.Directory]::CreateDirectory($run)
Assert-CbPlainPath $run
foreach($file in $pending.Keys){
 $name=[IO.Path]::GetFileName($file)
 Write-StudyFile "$run/$name" $pending[$file]
}
Write-StudyFile "$dest/InkStudy.shader" $pair
[IO.File]::Copy("$PSScriptRoot/InkStudy.cs","$dest/InkStudy.cs",$false)
foreach($file in $pending.Keys){
 $name=[IO.Path]::GetFileName($file)
 Assert-CbPlainPath $file
 if((Get-FileHash -LiteralPath $file).Hash -ne $expected[$file] -or (Test-Path -LiteralPath "$root/Unity/Temp/UnityLockfile")){throw "Changed $file"}
 [IO.File]::Replace("$run/$name",$file,"$run/$name.original")
}
Write-Output "INK TRACE INSERTED in the isolated copy. Originals in $run"

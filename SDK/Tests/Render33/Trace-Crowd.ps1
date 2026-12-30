#requires -Version 7.0
# Diagnostic split only. Use a fresh, closed test copy produced by TestUnity6Interactions.
# No timing hook is compiled in the shipped client or even in the main crowd baseline.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Workspace)
$ErrorActionPreference='Stop'
$sdk=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
. "$sdk/Tools/WorkspaceCleanup.ps1"
$root=[IO.Path]::GetFullPath($Workspace)
Assert-CbPlainPath $root
if (!$root.StartsWith("$sdk\Build\",[StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath "$root/Unity/Temp/UnityLockfile")) {throw 'Expected a closed test copy under SDK/Build'}
$trial="$root/Unity/Assets"
$paths=@{'Runtime/SecondaryMotion.cs'='Unity/Assets/Runtime/SecondaryMotion.cs';'CrowdStudy.cs'='Tests/Render33/CrowdStudy.cs'}
$old=@{};$expected=@{}
foreach($name in $paths.Keys) {
    $item="$trial/$name"
    Assert-CbPlainPath $item
    $expected[$name]=(Get-FileHash -LiteralPath "$sdk/$($paths[$name])").Hash
    if ((Get-FileHash -LiteralPath $item).Hash -ne $expected[$name] -or (Get-Item -LiteralPath $item).LinkType) {throw "Need clean copy $item"}
    $old[$name]=[IO.File]::ReadAllText($item).Replace("`r`n","`n")
}
function Set-CrowdMarker([string]$token,[string]$value){
    if ($script:body.IndexOf($token,[StringComparison]::Ordinal) -lt 0 -or
        $script:body.LastIndexOf($token,[StringComparison]::Ordinal) -ne $script:body.IndexOf($token,[StringComparison]::Ordinal)) {throw "Unexpected marker $token"}
    $script:body=$script:body.Replace($token,$value)
}
$body=$old['Runtime/SecondaryMotion.cs']
Set-CrowdMarker 'var t=j.bone;' 'long mark=MotionProfile.Now();var t=j.bone;'
Set-CrowdMarker 't.rotation=M.Compose(M.Compose(Quaternion.AngleAxis(Twitch*j.ear,earAxis),rotation),j.rest);continue;' 'var twitch=M.Compose(M.Compose(Quaternion.AngleAxis(Twitch*j.ear,earAxis),rotation),j.rest);CrowdStudy.Mark(ref mark,0);t.rotation=twitch;CrowdStudy.Mark(ref mark,4);continue;'
Set-CrowdMarker 'if(j.gravity>0){' 'CrowdStudy.Mark(ref mark,0);if(j.gravity>0){'
Set-CrowdMarker 't.rotation=bind;continue;' 'CrowdStudy.Mark(ref mark,1);t.rotation=bind;CrowdStudy.Mark(ref mark,4);continue;'
Set-CrowdMarker 'if(locks&&skull.radius>0)' 'CrowdStudy.Mark(ref mark,1);if(locks&&skull.radius>0)'
Set-CrowdMarker 'var free=M.Sub(point,origin);' 'CrowdStudy.Mark(ref mark,2);var free=M.Sub(point,origin);'
Set-CrowdMarker 't.rotation=result;' 'CrowdStudy.Mark(ref mark,3);t.rotation=result;CrowdStudy.Mark(ref mark,4);'
$new=@{'Runtime/SecondaryMotion.cs'=$body}
$body=$old['CrowdStudy.cs']
Set-CrowdMarker 'public static partial class CrowdStudy {' @'
public static partial class CrowdStudy {
    static readonly long[] counts=new long[5];
    internal static void Mark(ref long stamp,int i){
        long next=MotionProfile.Now();
        counts[i]+=next-stamp;stamp=next;
    }
'@
Set-CrowdMarker 'public long pose,' 'public long bindTicks,integrateTicks,pushTicks,limitTicks,commitTicks; public long pose,'
Set-CrowdMarker 'foreach(var actor in actors)actor.Tick(ref r,f,hz,mixed);' @'
Array.Clear(counts,0,5);
                foreach(var actor in actors)actor.Tick(ref r,f,hz,mixed);
                r.bindTicks=counts[0];r.integrateTicks=counts[1];r.pushTicks=counts[2];r.limitTicks=counts[3];r.commitTicks=counts[4];
'@
Set-CrowdMarker 'digest,residualMm";' 'digest,residualMm,readBind,integrate,push,limit,commit";'
Set-CrowdMarker '{residual:F6}");' '{residual:F6},{MotionProfile.Ms(bindTicks):F6},{MotionProfile.Ms(integrateTicks):F6},{MotionProfile.Ms(pushTicks):F6},{MotionProfile.Ms(limitTicks):F6},{MotionProfile.Ms(commitTicks):F6}");'
$new['CrowdStudy.cs']=$body
# Avoid following a hard link in a scratch folder. Replace the directory entry
# atomically from a unique neighbour, never open original inputs for writing.
foreach($name in $paths.Keys) {
    $target="$trial/$name"
    $tmp=$target+'.'+[Guid]::NewGuid().ToString('N')+'.tmp'
    $stream=[IO.File]::Open($tmp,'CreateNew','Write','None')
    try { $stream.Write([Text.Encoding]::UTF8.GetBytes($new[$name])) } finally {$stream.Dispose()}
    Assert-CbPlainPath $target
    if ((Get-FileHash -LiteralPath $target).Hash -ne $expected[$name] -or (Test-Path -LiteralPath "$root/Unity/Temp/UnityLockfile")) {throw "Changed $name"}
    [IO.File]::Replace($tmp,$target,($tmp+'.original'))
}
Write-Output 'CROWD TRACE INSERTED in the isolated copy'

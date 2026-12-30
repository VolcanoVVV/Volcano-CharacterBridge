#requires -Version 7.0
# Test-only helpers. Callers must verify the build copy before modifying it.
$kit=[IO.Path]::GetFullPath("$PSScriptRoot/../../..")
. "$kit/Tools/WorkspaceCleanup.ps1"
function Assert-StudyRoot([string]$root){
 if($env:CB_KEEP_WORKSPACE -eq '1' -or !$root.StartsWith([IO.Path]::GetFullPath("$kit/Build/"),[StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath "$root/Unity/Temp/UnityLockfile")){throw "Invalid, protected or active study workspace"}
 Assert-CbPlainPath "$root/Unity/Assets/RenderBudgetTests.cs"
 foreach($key in 'RenderBudgetTests.cs','Render33/RenderProof.cs'){
  $path="$root/Unity/Assets/$([IO.Path]::GetFileName($key))"
  Assert-CbPlainPath $path
  Assert-CbPlainPath "$kit/Tests/$key" -IgnorePins
  if((Get-FileHash -LiteralPath $path).Hash -ne (Get-FileHash -LiteralPath "$kit/Tests/$key").Hash){throw "Expected a current test fixture with -CaptureLighting"}
 }
 foreach($name in 'Build','Unity/Assets/Plugins','Unity/Assets/Plugins/x86_64'){
  if(Test-Path -LiteralPath "$root/$name"){Assert-CbPlainPath "$root/$name"}
 }
}
function Write-StudyFile([string]$path,[string]$body){
 $out=[IO.File]::Open($path,'CreateNew','Write','None')
 try{$out.Write([Text.Encoding]::UTF8.GetBytes($body))}finally{$out.Dispose()}
}

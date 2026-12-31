#requires -Version 7.0
[CmdletBinding()]
param(
 [Alias('游戏目录')][string]$GameDir=$env:CB_GAME,
 [Alias('程序集')][string]$Assembly="$PSScriptRoot/../Client/bin/Release/net10.0/CharacterBridge.dll",
 [Alias('接口库')][string]$ApiAssembly,
 [Alias('列出签名')][switch]$PrintSurface
)
$ErrorActionPreference='Stop'
if(!$ApiAssembly){$ApiAssembly=Join-Path (Split-Path -Parent $Assembly) 'CharacterBridge.API.dll'}
Add-Type -Path "$GameDir/BepInEx/core/Mono.Cecil.dll"
# The core list covers the legacy hook points and types used by the eight
# original role DLLs. New public API types are automatically included.
$legacy=@(
 'ArtistStyle','FirstPersonContacts','FirstPersonPose','IArmClearance','Joint','JointSettings',
 'MotionContacts','MotionContacts/Quality','MotionNode','MotionSpace','Outfit','Palm',
 'PmxPerformance','PmxPerformance/Panel','Profile','Rig','RoleControl','RoleModule','RoleMotion',
 'RoleSettings','RoleSettings/Gaze','RoleSettings/SoftSlider','RoleSettings/SpringControls'
) | ForEach-Object { "CharacterBridge.$_" }
function Get-CbContractRows([string]$Path,[string]$Name) {
 $dll=[Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath $Path).Path)
 try {
  if($dll.Name.Name -cne $Name){throw "Unexpected assembly $($dll.FullName)"}
  "assembly $($dll.FullName)"
  foreach($t in $dll.MainModule.GetTypes()){
   if(!$t.IsPublic -and !$t.IsNestedPublic){continue}
   if($Name -ceq 'CharacterBridge' -and $t.FullName -cnotin $legacy){continue}
   $interfaces=@($t.Interfaces | ForEach-Object { $_.InterfaceType.FullName } | Sort-Object -CaseSensitive)
   "type $($t.FullName) [$($t.Attributes)] base=$($t.BaseType.FullName) interfaces=$($interfaces -join ',')"
   foreach($m in $t.Methods){
    if(!$m.IsPublic -and !$m.IsFamily -and !$m.IsFamilyOrAssembly){continue}
    $flags=@($m.Parameters | ForEach-Object { "$($_.Name)[$($_.Attributes)]=$($_.Constant)" })
    "method $($m.FullName) [$($m.Attributes)] args=$($flags -join ',')"
   }
   foreach($field in $t.Fields){
    if(!$field.IsPublic -and !$field.IsFamily -and !$field.IsFamilyOrAssembly){continue}
    "field $($field.FullName) [$($field.Attributes)]=$($field.Constant)"
   }
  }
 } finally { $dll.Dispose() }
}
$actual=[string[]]@(
 Get-CbContractRows $Assembly 'CharacterBridge'
 Get-CbContractRows $ApiAssembly 'CharacterBridge.API'
)
[array]::Sort($actual,[StringComparer]::Ordinal)
if($PrintSurface){$actual;return}
$baseline=[IO.File]::ReadAllLines("$PSScriptRoot/RoleContract.abi")
$diff=@(Compare-Object -CaseSensitive -ReferenceObject $baseline -DifferenceObject $actual)
if($diff.Count){
 $sample=($diff | Select-Object -First 8 | ForEach-Object { "$($_.SideIndicator) $($_.InputObject)" }) -join [Environment]::NewLine
 throw "Role binary contract changed. Review compatibility and version before updating RoleContract.abi.$([Environment]::NewLine)$sample"
}
Write-Host "ROLE CONTRACT PASS signatures=$($actual.Count)"

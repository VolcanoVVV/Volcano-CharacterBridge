#requires -Version 7.0
<#
.SYNOPSIS
Compare one local CB-Actions library to a complete set of new single-action
modules. Both sets must be trusted local inputs. No game or server required.
#>
[CmdletBinding()]
param(
 [Parameter(Mandatory)][string]$LegacyBundle,
 [Parameter(Mandatory)][string]$ModuleDirectory,
 [switch]$LegacySingles,
 [string]$TravelDirectory,
 [string]$Editor=$env:CB_UNITY
)
$ErrorActionPreference='Stop'
$sdk=Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot/WorkspaceCleanup.ps1"
. "$PSScriptRoot/Unity6Checks.ps1"
Assert-CbPlainPath $sdk -IgnorePins
if(!$Editor -or (Get-Item -LiteralPath $Editor).VersionInfo.ProductVersion -notmatch '^6000\.5\.7f1([ _]|$)'){
 throw '需要 Unity 6000.5.7f1'
}
$before=Get-Item -LiteralPath $LegacyBundle
if($before.Name -cnotmatch '\Acb-actions-[a-z0-9][a-z0-9_-]{0,47}\.bundle\z'){throw '预期一份 cb-actions-*.bundle 旧动作库'}
Assert-CbUnity6Bundle $before.FullName -LegacyAction
Assert-CbPlainPath $ModuleDirectory -IgnorePins
if(!(Test-Path -LiteralPath $ModuleDirectory -PathType Container)){throw '需要单次导出的 Modules 目录'}
$after=@(Get-ChildItem -LiteralPath $ModuleDirectory -File -Filter '*.bundle' -Force | Sort-Object Name)
if(!$after.Count -or $after.Count -gt 254){throw '需要 1 至 254 个独立动作'}
foreach($file in $after){
 $pattern=if($LegacySingles){'\A'+[regex]::Escape($before.BaseName)+'-[0-9]{3}\.bundle\z'}else{'\Adance-[a-z0-9][a-z0-9_-]{0,47}-[0-9]{3}\.bundle\z'}
 if($file.Name -cnotmatch $pattern){throw "非单动作文件 $($file.Name)"}
 Assert-CbUnity6Bundle $file.FullName -LegacyAction:$LegacySingles
}
if(Test-Path -LiteralPath "$sdk/Build"){Assert-CbPlainPath "$sdk/Build" -IgnorePins}
$work=Join-Path $sdk ("Build/Compare-"+[guid]::NewGuid().ToString('N').Substring(0,12))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Host "Isolated action comparison $work"
Initialize-CbUnity6Project -Sdk $sdk -Work $work -VerifyInputs -BuildBundles
Copy-CbVerifiedSdkSource $sdk 'Tests/Dance27/ActionMigrationTests.cs' "$work/Unity/Assets/Editor/ActionMigrationTests.cs"
$inputs=New-Item -ItemType Directory -Path "$work/Compare"
$modules=New-Item -ItemType Directory -Path "$work/Compare/Modules"
foreach($file in @($before)+$after){
 $target=if($file.FullName -ceq $before.FullName){$inputs}else{$modules}
 $path=Join-Path $target.FullName $file.Name
 [IO.File]::Copy($file.FullName,$path,$false)
 if((Get-FileHash -LiteralPath $file.FullName).Hash -cne (Get-FileHash -LiteralPath $path).Hash){throw "Changed input $path"}
}
if($TravelDirectory){
 . "$PSScriptRoot/Travel.ps1"
 Copy-CbTravel -Directory $TravelDirectory -Destination "$work/Travel"
}
Invoke-CbUnity6 -Editor $Editor -Workspace $work -Step compare -Method 'ActionMigrationTests.Run' -TimeoutSeconds 1800 -Expected "CB MIGRATION PASS $($after.Count)"
Select-String -LiteralPath "$work/compare.log" -Pattern '^CB MIGRATION ' | ForEach-Object Line

#requires -Version 7.0
[CmdletBinding()]
param(
 [Parameter(Mandatory)][string]$RolesDirectory,
 [Parameter(Mandatory)][ValidatePattern('\A[A-Za-z][A-Za-z0-9]{1,29}\z')][string[]]$Id,
 [string]$GameDir=$env:CB_GAME,
 [string]$Editor=$env:CB_UNITY
)
$ErrorActionPreference='Stop'
$sdk=Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot/WorkspaceCleanup.ps1"
. "$PSScriptRoot/Unity6Checks.ps1"
. "$PSScriptRoot/CBLicenses.ps1"
Assert-CbPlainPath $sdk -IgnorePins
foreach($path in "$sdk/Build","$sdk/Build/Characters"){
 if(Test-Path -LiteralPath $path){Assert-CbPlainPath $path -IgnorePins}
}
$source=(Resolve-Path -LiteralPath $RolesDirectory).Path.TrimEnd('\','/')
Assert-CbPlainPath $source -IgnorePins
if(!$Editor -or !(Test-Path -LiteralPath $Editor -PathType Leaf)){throw 'Set CB_UNITY or pass -Editor'}
if((Get-Item -LiteralPath $Editor).VersionInfo.ProductVersion -notmatch '^6000\.5\.7f1([ _]|$)'){throw 'Requires Unity 6000.5.7f1'}
if(!$Id.Count -or @($Id|Sort-Object -Unique).Count -ne $Id.Count){throw 'Missing or duplicate ID'}
foreach($role in $Id){
 $dir=Get-Item -LiteralPath "$source/$role" -Force
 if(!$dir.PSIsContainer -or $dir.Name -cne $role -or ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Invalid role folder $role"}
 foreach($part in Get-ChildItem -LiteralPath $dir.FullName -Force -Recurse){
  if($part.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Linked input $part"}
 }
}
& "$PSScriptRoot/BuildRoleExtensions.ps1" -Id $Id -GameDir $GameDir
$out=Join-Path $sdk ('Build/Characters/'+(Get-Date -Format 'yyyyMMdd-HHmmssfff'))
New-Item -Path $out -ItemType Directory | Out-Null
# Importing a Unity project can rewrite ProjectSettings. Keep the source
# project and its verified input receipt unchanged across repeated exports.
$workspace=Join-Path $sdk ('Build/Export-'+[guid]::NewGuid().ToString('N').Substring(0,12))
$work=Join-Path $workspace 'SDK'
[void][IO.Directory]::CreateDirectory("$work/Tools")
Initialize-CbUnity6Project -Sdk $sdk -Work $work -VerifyInputs -BuildBundles
Copy-CbNotices $work
$list="$sdk/Tools/RoleExtensions.txt"
Assert-CbPlainPath $list -IgnorePins
[IO.File]::Copy($list,"$work/Tools/RoleExtensions.txt")
$registered=Get-Content -LiteralPath $list
foreach($role in $Id){
 if($role -cnotin $registered){continue}
 $rel="$role/bin/Release/net10.0"
 $dll="$sdk/../RolePacks/$rel/LocalRole.$role.dll"
 $license="$sdk/../RolePacks/LICENSE.md"
 Assert-CbPlainPath $dll -IgnorePins
 Assert-CbPlainPath $license -IgnorePins
 [void][IO.Directory]::CreateDirectory("$workspace/RolePacks/$rel")
 [IO.File]::Copy($dll,"$workspace/RolePacks/$rel/LocalRole.$role.dll")
 if(!(Test-Path -LiteralPath "$workspace/RolePacks/LICENSE.md")){[IO.File]::Copy($license,"$workspace/RolePacks/LICENSE.md")}
}
$markers=@($Id | ForEach-Object { "ROLE PACKAGE PASS $_" })
Invoke-CbUnity6 -Workspace $work -Editor $Editor -Step Export -Method PackExporter.PackageRoles -Expected $markers -Parameters @{
 '-cbRoles'=$source; '-cbIds'=($Id -join ','); '-cbOutput'=$out
}
[IO.File]::Copy("$work/Export.log","$out/Export.log")
$hashes=foreach($role in $Id){
 $zip="$out/$role.zip"
 & "$PSScriptRoot/TestRoleZip.ps1" -Archive $zip -Id $role | Out-Host
 (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash+"  $role.zip"
}
$hashes | Set-Content "$out/SHA256SUMS.txt" -Encoding utf8NoBOM
Write-Output $out

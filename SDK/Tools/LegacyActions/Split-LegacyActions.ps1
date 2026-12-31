#requires -Version 7.0
<#
.SYNOPSIS
Offline recovery for the flat, audio-bearing CB-Actions 2022 format only.
Use a trusted local author archive. Prefer New-ActionPack with source tracks.
The WTT SDK helper is optional, pinned and never included in the output ZIPs.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$LegacyBundle,
    [Parameter(Mandatory)][string]$BundleTools,
    [string]$Editor=$env:CB_UNITY,
    [string]$TravelDirectory
)
$ErrorActionPreference='Stop'
$tools=Split-Path -Parent $PSScriptRoot
$sdk=Split-Path -Parent $tools
. "$tools/WorkspaceCleanup.ps1"
. "$tools/Unity6Checks.ps1"
Assert-CbPlainPath $sdk -IgnorePins
if(Test-Path -LiteralPath "$sdk/Build"){Assert-CbPlainPath "$sdk/Build" -IgnorePins}
if(!$Editor -or (Get-Item -LiteralPath $Editor).VersionInfo.ProductVersion -notmatch '^6000\.5\.7f1([ _]|$)'){
    throw '需要 Unity 6000.5.7f1 执行拆分回读'
}
$source=Get-Item -LiteralPath $LegacyBundle
if($source.Name -cnotmatch '\Acb-actions-[a-z0-9][a-z0-9_-]{0,43}\.bundle\z' -or $source.Length -gt 64MB){
    throw '只接受标识不超过 44 个字符且体积不超过 64 MiB 的旧动作库'
}
Assert-CbUnity6Bundle $source.FullName -LegacyAction
$pin='1DD19400A1E0FB2AB1C743FAAE86D515ABE6AC52E488555B01FF8235BBCD408F'
Assert-CbPlainPath $BundleTools -IgnorePins
if((Get-FileHash -LiteralPath $BundleTools).Hash -ne $pin){
    throw '需要已验证的 WTT BundleDumper.AssetsTools.NET 3.0.0.0，详情见 SDK/Docs/Dance.md'
}
$work=Join-Path $sdk ("Build/Split-"+[guid]::NewGuid().ToString('N').Substring(0,12))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Host "Isolated legacy action split $work"
$project=New-Item -ItemType Directory -Path "$work/Tool"
foreach($name in 'LegacyLibrary.cs','LegacyActions.csproj'){
    Copy-CbVerifiedSdkSource $sdk "Tools/LegacyActions/$name" "$project/$name"
}
$reference="$project/BundleDumper.AssetsTools.NET.dll"
[IO.File]::Copy((Get-Item -LiteralPath $BundleTools).FullName,$reference,$false)
if((Get-FileHash -LiteralPath $reference).Hash -ne $pin){throw 'Changed tool input'}
$inputFile=Join-Path $work $source.Name
[IO.File]::Copy($source.FullName,$inputFile,$false)
$original=(Get-FileHash -LiteralPath $source.FullName).Hash
if((Get-FileHash -LiteralPath $inputFile).Hash -ne $original){throw 'Changed archive input'}
& dotnet build "$project/LegacyActions.csproj" -c Release -v:q -warnaserror --nologo
if($LASTEXITCODE){throw "Legacy action helper build failed $work"}
& dotnet "$project/bin/Release/net10.0/LegacyActions.dll" $inputFile "$work/Modules" 2>&1 | Tee-Object -FilePath "$work/split.log"
if($LASTEXITCODE){throw "Unsupported or invalid legacy archive. Keep the original library. See $work/split.log"}
& "$tools/TestActionMigration.ps1" -LegacyBundle $inputFile -ModuleDirectory "$work/Modules" -Editor $Editor -LegacySingles -TravelDirectory $TravelDirectory
if((Get-FileHash -LiteralPath $inputFile).Hash -ne $original -or (Get-FileHash -LiteralPath $source.FullName).Hash -ne $original){
    throw 'Archive changed during verification'
}
$output=New-Item -ItemType Directory -Path "$work/Packages"
$files=@(Get-ChildItem -LiteralPath "$work/Modules" -File -Filter '*.bundle' | Sort-Object Name)
foreach($file in $files){
    $pack=$file.BaseName.Substring('cb-actions-'.Length)
    $batch=(& "$tools/New-ActionPack.ps1" -Pack $pack -UseBuiltBundle -BuiltBundle $file.FullName | Select-Object -Last 1)
    $name=$file.BaseName+'.zip'
    [IO.File]::Copy("$batch/$name","$output/$name",$false)
    if((Get-FileHash -LiteralPath "$output/$name").Hash -ne (Get-FileHash -LiteralPath "$batch/$name").Hash){throw "Changed package $name"}
}
$lines=foreach($file in $files){
    foreach($relative in "Modules/$($file.Name)","Packages/$($file.BaseName).zip"){
        "$((Get-FileHash -LiteralPath "$work/$relative").Hash)  $relative"
    }
}
$lines | Set-Content -LiteralPath "$work/SHA256SUMS.txt" -Encoding utf8NoBOM
Write-Host "LEGACY ACTION SPLIT PASS files=$($files.Count) original=$original"
Write-Output $work

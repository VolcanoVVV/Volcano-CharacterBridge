#requires -Version 7.0
[CmdletBinding()]
param([Alias('游戏目录')][string]$GameDir=$env:CB_GAME,
      [string]$ReferenceGameDir,
      [Alias('动作文件')][string[]]$Bundles, [switch]$UseBuiltClient)
$ErrorActionPreference='Stop'
$sdk=Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot/WorkspaceCleanup.ps1"
. "$PSScriptRoot/SptCompatibility.ps1"
if(!$ReferenceGameDir){$ReferenceGameDir=$GameDir}
$ReferenceGameDir=(Resolve-Path -LiteralPath $ReferenceGameDir).Path
Assert-CbSptTestPair -GameDir $GameDir -ReferenceGameDir $ReferenceGameDir
Assert-CbPlainPath $sdk -IgnorePins
if(Test-Path -LiteralPath "$sdk/Build"){Assert-CbPlainPath "$sdk/Build" -IgnorePins}
$runtime=Join-Path (Resolve-Path -LiteralPath $GameDir).Path 'SPT_Runtime'
$bin='bin/Release/net10.0'
$fixture=Join-Path $sdk ("Build/ActionTest-"+[guid]::NewGuid().ToString('N').Substring(0,12))
$mod="$fixture/SPT_Runtime/user/mods/CharacterBridge.Server"
New-Item -ItemType Directory -Path $fixture | Out-Null
New-Item -ItemType File -Path "$fixture/.cb-fixture" | Out-Null
[void][IO.Directory]::CreateDirectory($mod)
Write-Host "Isolated action fixture $fixture"
$projects=@('Tests/Registration/RegistrationTests')
if(!$UseBuiltClient){$projects+='Dance/CharacterBridge.Dance','Tests/IL2CPP/ClientLifecycleTests'}
foreach($project in $projects){
 & dotnet build "$sdk/$project.csproj" -c Release --nologo -v:q -warnaserror "-p:GameDir=$ReferenceGameDir"
 if($LASTEXITCODE){throw "Failed building $project"}
}
[IO.File]::Copy("$sdk/SharedServer/$bin/CharacterBridge.Server.dll","$mod/CharacterBridge.Server.dll")
foreach($item in $Bundles){
 $file=Get-Item -LiteralPath $item
 Assert-CbPlainPath $file.FullName -IgnorePins
 if($file.Name -cnotmatch '\A(?:dance-|cb-actions-)[a-z0-9][a-z0-9_-]*\.bundle\z'){throw "Invalid action filename $file"}
 [void][IO.Directory]::CreateDirectory("$fixture/examples")
 [IO.File]::Copy($file.FullName,"$fixture/examples/$($file.Name)")
}
& dotnet "$sdk/Tests/Registration/$bin/RegistrationTests.dll" $runtime $fixture --actions 2>&1 |
 Tee-Object -FilePath "$fixture/server.log"
if($LASTEXITCODE){throw "Action registration failed $fixture"}
& dotnet "$sdk/Tests/IL2CPP/$bin/ClientLifecycleTests.dll" $GameDir --action-manifest "$sdk/Dance/$bin/CharacterBridge.Dance.dll" $fixture 2>&1 |
 Tee-Object -FilePath "$fixture/client.log"
if($LASTEXITCODE){throw "Action discovery failed $fixture"}

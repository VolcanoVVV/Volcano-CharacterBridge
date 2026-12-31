#requires -Version 7.0
[CmdletBinding()]
param([Alias('游戏目录')][string]$GameDir=$env:CB_GAME,
      [string]$ReferenceGameDir,
      [Alias('动作文件')][string[]]$Bundles, [switch]$UseBuiltClient,
      [string[]]$Profiles, [string]$TravelDirectory, [string]$Editor=$env:CB_UNITY,
      [string[]]$RoleFolders, [string]$SharedRenderer)
$ErrorActionPreference='Stop'
$sdk=Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot/WorkspaceCleanup.ps1"
. "$PSScriptRoot/SptCompatibility.ps1"
if($Profiles -and $RoleFolders){throw 'Select authoring profiles or complete role folders, not both'}
if($SharedRenderer -and !$RoleFolders){throw 'Renderer verification requires complete role folders'}
$catalog=$Profiles -or $RoleFolders
if($TravelDirectory -and !$catalog){throw 'Travel verification requires profiles or complete role folders'}
if($catalog){
 if(!$Bundles){throw 'Expected single-action bundles for Unity catalog verification'}
 if(!$Editor -or (Get-Item -LiteralPath $Editor).VersionInfo.ProductVersion -notmatch '^6000\.5\.7f1([ _]|$)'){
  throw '需要 Unity 6000.5.7f1 检查实际动作仓库'
 }
 . "$PSScriptRoot/Unity6Checks.ps1"
}
if(!$ReferenceGameDir){$ReferenceGameDir=$GameDir}
$ReferenceGameDir=(Resolve-Path -LiteralPath $ReferenceGameDir).Path
Assert-CbSptTestPair -GameDir $GameDir -ReferenceGameDir $ReferenceGameDir
Assert-CbPlainPath $sdk -IgnorePins
if(Test-Path -LiteralPath "$sdk/Build"){Assert-CbPlainPath "$sdk/Build" -IgnorePins}
$runtime=Join-Path (Resolve-Path -LiteralPath $GameDir).Path 'SPT_Runtime'
$fixture=Join-Path $sdk ("Build/ActionTest-"+[guid]::NewGuid().ToString('N').Substring(0,12))
$mod="$fixture/SPT_Runtime/user/mods/CharacterBridge.Server"
New-Item -ItemType Directory -Path $fixture | Out-Null
New-Item -ItemType File -Path "$fixture/.cb-fixture" | Out-Null
[void][IO.Directory]::CreateDirectory($mod)
Write-Host "Isolated action fixture $fixture"
$projects=@('Tests/Registration/RegistrationTests')
$harness="$fixture/harness"
if($UseBuiltClient){
 # BuildClient is testing the exact Core and Dance binaries with embedded bundles.
 $client="$sdk/Tests/IL2CPP/bin/Release/net10.0/ClientLifecycleTests.dll"
 $dance="$sdk/Dance/bin/Release/net10.0/CharacterBridge.Dance.dll"
}else{
 # An authoring run may lack ClientResources. Keep its binaries and obj
 # files out of every regular build directory, even across SPT patches.
 $projects+='Dance/CharacterBridge.Dance','Tests/IL2CPP/ClientLifecycleTests'
 $client="$harness/bin/ClientLifecycleTests/release/ClientLifecycleTests.dll"
 $dance="$harness/bin/CharacterBridge.Dance/release/CharacterBridge.Dance.dll"
}
foreach($project in $projects){
 & dotnet build "$sdk/$project.csproj" -c Release --nologo -v:q -warnaserror "-p:GameDir=$ReferenceGameDir" --artifacts-path $harness
 if($LASTEXITCODE){throw "Failed building $project"}
}
[IO.File]::Copy("$harness/bin/CharacterBridge.Server/release/CharacterBridge.Server.dll","$mod/CharacterBridge.Server.dll")
foreach($item in $Bundles){
 $file=Get-Item -LiteralPath $item
 Assert-CbPlainPath $file.FullName -IgnorePins
 if($file.Name -cnotmatch '\A(?:dance-|cb-actions-)[a-z0-9][a-z0-9_-]*\.bundle\z'){throw "Invalid action filename $file"}
 if($catalog){Assert-CbUnity6Bundle $file.FullName -LegacyAction}
 [void][IO.Directory]::CreateDirectory("$fixture/examples")
 [IO.File]::Copy($file.FullName,"$fixture/examples/$($file.Name)")
 if((Get-FileHash -LiteralPath $file.FullName).Hash -ne (Get-FileHash -LiteralPath "$fixture/examples/$($file.Name)").Hash){throw "Changed module $file"}
}
if($catalog){
 function Copy-CbCatalogInput([string]$Source,[string]$Target,[switch]$Profile){
  Assert-CbPlainPath $Source -IgnorePins
  if(!$Profile){Assert-CbUnity6Bundle $Source}
  [IO.File]::Copy($Source,$Target,$false)
  if((Get-FileHash -LiteralPath $Source).Hash -ne (Get-FileHash -LiteralPath $Target).Hash){throw "Changed catalog input $Source"}
 }
 [void][IO.Directory]::CreateDirectory("$fixture/Profiles")
 foreach($path in $Profiles){
  $file=Get-Item -LiteralPath $path
  Assert-CbPlainPath $file.FullName -IgnorePins
  if($file.Name -cnotmatch '\A[A-Za-z][A-Za-z0-9]{1,29}\.json\z'){throw "Expected a role profile <ID>.json at $file"}
  Copy-CbCatalogInput $file.FullName "$fixture/Profiles/$($file.Name)" -Profile
 }
 # Read only the selected display bundles and role-owned action libraries.
 # Do not copy or load any client code from a model author or installation.
 foreach($path in $RoleFolders){
  $folder=Get-Item -LiteralPath $path
  Assert-CbPlainPath $folder.FullName -IgnorePins
  $id=$folder.Name
  if(!$folder.PSIsContainer -or $id -cnotmatch '\A[A-Za-z][A-Za-z0-9]{1,29}\z'){throw "Expected Roles/<ID> folder at $path"}
  $root=Join-Path $folder.FullName 'bundles/characterbridge'
  $name=$id.ToLowerInvariant()+'.bundle'
  Copy-CbCatalogInput "$root/$name" "$fixture/Profiles/$id.bundle"
  if(Test-Path -LiteralPath "$root/actions/$name"){
   [void][IO.Directory]::CreateDirectory("$fixture/RoleActions")
   Copy-CbCatalogInput "$root/actions/$name" "$fixture/RoleActions/$name"
  }
 }
 if($SharedRenderer){
  $shared=Get-Item -LiteralPath $SharedRenderer
  if($shared.Name -cne 'characterbridge-render.bundle'){throw 'Expected characterbridge-render.bundle from Core'}
  Copy-CbCatalogInput $shared.FullName "$fixture/characterbridge-render.bundle"
 }
 if($TravelDirectory){
  . "$PSScriptRoot/Travel.ps1"
  Copy-CbTravel -Directory $TravelDirectory -Destination "$fixture/Travel"
 }
 Initialize-CbUnity6Project -Sdk $sdk -Work $fixture -VerifyInputs -BuildBundles
 Copy-CbVerifiedSdkSource $sdk 'Tests/Dance27/ActionSetTests.cs' "$fixture/Unity/Assets/Editor/ActionSetTests.cs"
 $count=if($Profiles){$Profiles.Count}else{$RoleFolders.Count}
 Invoke-CbUnity6 -Workspace $fixture -Editor $Editor -Step catalog -Method ActionSetTests.Run -Expected "CB CATALOG PASS modules=$($Bundles.Count) profiles=$count"
 Select-String -LiteralPath "$fixture/catalog.log" -Pattern '^CB CATALOG ' | ForEach-Object Line
}
& dotnet "$harness/bin/RegistrationTests/release/RegistrationTests.dll" $runtime $fixture --actions 2>&1 |
 Tee-Object -FilePath "$fixture/server.log"
if($LASTEXITCODE){throw "Action registration failed $fixture"}
& dotnet $client $GameDir --action-manifest $dance $fixture 2>&1 |
 Tee-Object -FilePath "$fixture/client.log"
if($LASTEXITCODE){throw "Action discovery failed $fixture"}

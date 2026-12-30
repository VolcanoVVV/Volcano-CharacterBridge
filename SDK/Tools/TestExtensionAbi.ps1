#requires -Version 7.0
param([Alias('游戏目录')][string]$GameDir=$env:CB_GAME,[Alias('程序集')][string]$Assembly="$PSScriptRoot/../Client/bin/Release/net10.0/CharacterBridge.dll",
      [Alias('核对已装接口')][switch]$VerifyInstalledApi)
$ErrorActionPreference='Stop'
Add-Type -Path "$GameDir/BepInEx/core/Mono.Cecil.dll"
$dir="$GameDir/BepInEx/plugins/CharacterBridgeRoles"
$defs=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
function Add-CbVisibleTypes($types,$defs,[bool]$friend=$false){
 foreach($type in $types){
  if(!$type.IsPublic -and !$type.IsNestedPublic -and !($friend -and
   (!$type.IsNested -or $type.IsNestedAssembly -or $type.IsNestedFamilyOrAssembly))){continue}
  [void]$defs.Add($type.FullName)
  foreach($m in $type.Methods){if($m.IsPublic -or $m.IsFamily -or $m.IsFamilyOrAssembly -or ($friend -and $m.IsAssembly)){[void]$defs.Add("$($m.HasThis) $($m.FullName)")}}
  foreach($field in $type.Fields){if($field.IsPublic -or $field.IsFamily -or $field.IsFamilyOrAssembly -or ($friend -and $field.IsAssembly)){[void]$defs.Add($field.FullName)}}
  if($type.HasNestedTypes){Add-CbVisibleTypes $type.NestedTypes $defs $friend}
 }
}
function Assert-CbReferences($module,[string]$scope,$keys){
 $count=0
 foreach($type in $module.GetTypeReferences()){
  if($type.Scope.Name -eq $scope -and !$keys.Contains($type.FullName)){throw "$($module.Name) 缺少公开类型 $type"}
 }
 foreach($member in $module.GetMemberReferences()){
  if($member.DeclaringType.Scope.Name -ne $scope){continue}
  $key=$member.FullName
  if($member -is [Mono.Cecil.MethodReference]){$key="$($member.HasThis) $key"}
  if(!$keys.Contains($key)){throw "$($module.Name) 缺少公开成员 $key"}
  $count++
 }
 return $count
}
$main=[Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath $Assembly).Path)
try{
 if($main.Name.Name -cne 'CharacterBridge'){throw "Not a core client $Assembly"}
 Add-CbVisibleTypes $main.MainModule.Types $defs
 if($VerifyInstalledApi){
  $apiPath="$GameDir/BepInEx/plugins/CharacterBridge/CharacterBridge.API.dll"
  $api=[Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath $apiPath).Path)
  try{
   $ref=@($main.MainModule.AssemblyReferences | Where-Object Name -CEQ 'CharacterBridge.API')
   if($ref.Count -ne 1 -or $ref[0].FullName -cne $api.FullName){throw "API identity mismatch $($api.FullName)"}
   $contracts=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
   Add-CbVisibleTypes $api.MainModule.Types $contracts
   # The core uses the API's registration internals. Never grant this
   # extra visibility to an extension merely because it is installed.
   $friend=@($api.CustomAttributes | Where-Object {
    $_.AttributeType.FullName -ceq 'System.Runtime.CompilerServices.InternalsVisibleToAttribute' -and
    $_.ConstructorArguments[0].Value -ceq $main.Name.Name
   }).Count -gt 0
   $coreKeys=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
   Add-CbVisibleTypes $api.MainModule.Types $coreKeys $friend
   $n=Assert-CbReferences $main.MainModule 'CharacterBridge.API' $coreKeys
   if(!$n){throw 'No API references found'}
   Write-Output "API PASS $($api.FullName) references=$n"
  }finally{$api.Dispose()}
 }
}finally{$main.Dispose()}
$files=@(Get-ChildItem -LiteralPath $dir -Filter 'LocalRole.*.dll' -File -Recurse)
foreach($file in $files){
 $dll=[Mono.Cecil.AssemblyDefinition]::ReadAssembly($file.FullName)
 try{
  $count=Assert-CbReferences $dll.MainModule 'CharacterBridge' $defs
  if($VerifyInstalledApi){[void](Assert-CbReferences $dll.MainModule 'CharacterBridge.API' $contracts)}
  Write-Output "ABI PASS $($file.Name) references=$count"
 }finally{$dll.Dispose()}
}
Write-Output "ABI scanned $($files.Count)"

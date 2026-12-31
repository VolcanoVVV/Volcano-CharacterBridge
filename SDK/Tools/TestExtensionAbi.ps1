#requires -Version 7.0
param([Alias('游戏目录')][string]$GameDir=$env:CB_GAME,[Alias('程序集')][string]$Assembly="$PSScriptRoot/../Client/bin/Release/net10.0/CharacterBridge.dll",
      [Alias('核对已装接口')][switch]$VerifyInstalledApi,
      [Alias('接口库')][string]$ApiAssembly,
      [Alias('扩展文件')][string[]]$ExtensionFile)
$ErrorActionPreference='Stop'
Add-Type -Path "$GameDir/BepInEx/core/Mono.Cecil.dll"
if($VerifyInstalledApi -and $ApiAssembly){throw 'Choose either the installed API or a candidate API'}
$plugins="$GameDir/BepInEx/plugins"
$apiPath=if($VerifyInstalledApi){"$plugins/CharacterBridge/CharacterBridge.API.dll"}
         elseif($ApiAssembly){$ApiAssembly}
         else{Join-Path (Split-Path -Parent $Assembly) 'CharacterBridge.API.dll'}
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
 $coreIdentity=$main.FullName
 $api=[Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath $apiPath).Path)
 try{
  $ref=@($main.MainModule.AssemblyReferences | Where-Object Name -CEQ 'CharacterBridge.API')
  if($ref.Count -ne 1 -or $ref[0].FullName -cne $api.FullName){throw "API identity mismatch $($api.FullName)"}
  $apiIdentity=$api.FullName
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
}finally{$main.Dispose()}
$files=if($PSBoundParameters.ContainsKey('ExtensionFile')){
 if(!$ExtensionFile){throw 'Expected one or more extension files'}
 Get-Item -LiteralPath $ExtensionFile
}else{
 foreach($dir in "$plugins/CharacterBridge/Roles","$plugins/CharacterBridgeRoles"){
  if(Test-Path -LiteralPath $dir -PathType Container){Get-ChildItem -LiteralPath $dir -Filter 'LocalRole.*.dll' -File -Recurse}
 }
}
$files=@($files | Where-Object { $_ })
$seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach($file in $files){
 $dll=[Mono.Cecil.AssemblyDefinition]::ReadAssembly($file.FullName)
 try{
  if($dll.Name.Name -cne $file.BaseName -or $file.Name -cnotmatch '^LocalRole\.[A-Za-z][A-Za-z0-9]{1,29}\.dll$'){throw "Unexpected plugin $file"}
  if(!$seen.Add($dll.Name.Name)){throw "Duplicate role extension $file. Keep one copy in CharacterBridge/Roles."}
  $refs=@($dll.MainModule.AssemblyReferences | Where-Object { $_.Name -match '^(?:CharacterBridge|LocalRole)(?:\.|$)' })
  if($refs.Count -ne 1 -or $refs[0].FullName -cnotin @($coreIdentity,$apiIdentity)){throw "Unexpected dependencies $file"}
  $count=Assert-CbReferences $dll.MainModule 'CharacterBridge' $defs
  $apiCount=Assert-CbReferences $dll.MainModule 'CharacterBridge.API' $contracts
  if($count+$apiCount -eq 0){throw "No role contract references $file"}
  Write-Output "ABI PASS $($file.Name) core=$count api=$apiCount"
 }finally{$dll.Dispose()}
}
Write-Output "ABI scanned $($files.Count)"

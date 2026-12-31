#requires -Version 7.0
[CmdletBinding()]
param(
 [Parameter(Mandatory)][string]$Archive,
 [Parameter(Mandatory)][string]$Id
)
$ErrorActionPreference='Stop'
$sdk=Split-Path -Parent $PSScriptRoot
$validate="$sdk/Tools/TestRoleZip.ps1"
& $validate -Archive $Archive -Id $Id
$prefix="BepInEx/plugins/CharacterBridge/Roles/$Id/"
$expected=$prefix+"LocalRole.$Id.dll"
$work=Join-Path $sdk ('Logs/RoleZipTests/'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
$source=[IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Archive).Path)
try{
 if(!$source.GetEntry($expected)){throw 'Use a package containing a registered client extension.'}
 # The original archive, including optional portrait payloads, passed validation above.
 # A miniature model cannot retain the original CRC-bound cards. Keep them in a
 # separate negative case on runtimes exposing ZipArchiveEntry.Crc32.
 $stem=$Id.ToLowerInvariant()
 $cards="BepInEx/plugins/CharacterBridge/Portraits/volcano_$stem/"
 $model=$source.GetEntry("SPT_Runtime/user/mods/CharacterBridge.Server/Roles/$Id/bundles/characterbridge/$stem.bundle")
 $cases=[ordered]@{
  valid=$null
  missing='缺少对应角色扩展或许可'
  wrongId='禁止的角色包条目'
  legacy='禁止的角色包条目'
  mixed='禁止的角色包条目'
  tampered='扩展校验失败'
  missingLicense='缺少对应角色扩展或许可'
  extraDll='禁止的角色包条目'
  serverDll='禁止的角色包条目'
 }
 if($source.GetEntry($cards+'cards.txt') -and $model.PSObject.Properties['Crc32']){
  $cases['staleModel']='缩略图与模型版本不符'
 }
 foreach($case in $cases.Keys){
  $path=Join-Path $work "$case.zip"
  $zip=[IO.Compression.ZipFile]::Open($path,'Create')
  try{
   foreach($entry in $source.Entries){
    $key=$entry.FullName
     if($case -ne 'staleModel' -and $key.StartsWith($cards,[StringComparison]::Ordinal)){continue}
    if($case -eq 'missing' -and $key -ceq $expected){continue}
    if($case -eq 'missingLicense' -and $key -ceq ($prefix+'LICENSE.md')){continue}
    if($case -eq 'wrongId' -and $key -ceq $expected){$key='BepInEx/plugins/CharacterBridge/Roles/Other/LocalRole.Other.dll'}
    if($case -eq 'legacy' -or ($case -eq 'mixed' -and $key -ceq $expected)){
     $key=$key.Replace($prefix,"BepInEx/plugins/CharacterBridgeRoles/$Id/")
    }
    $out=$zip.CreateEntry($key).Open()
    $inStream=$entry.Open()
    try{
     # Metadata validation only. Keep these fixtures independent of the size of the original models.
     if($key.EndsWith('.bundle')){
      # CRC32 of a single 0x01 byte is A505DF1B. Make the stale case deterministic.
      if($case -eq 'staleModel' -and $model.Crc32 -eq 0xA505DF1Bu){$out.WriteByte(2)}
      else{$out.WriteByte(1)}
      continue
     }
     if($case -eq 'tampered' -and $key -ceq $expected){$out.WriteByte($inStream.ReadByte() -bxor 1)}
     $inStream.CopyTo($out)
    }finally{$out.Dispose();$inStream.Dispose()}
   }
   if($case -eq 'extraDll'){[void]$zip.CreateEntry($prefix+'Other.dll')}
   if($case -eq 'serverDll'){[void]$zip.CreateEntry("SPT_Runtime/user/mods/CharacterBridge.Server/Roles/$Id/LocalRole.$Id.dll")}
  }finally{$zip.Dispose()}
  $errorMessage=$null
  try{& $validate -Archive $path -Id $Id | Out-Null}catch{$errorMessage=$_.Exception.Message}
  $reason=$cases[$case]
  if(($reason -and (!$errorMessage -or !$errorMessage.StartsWith("$reason ",[StringComparison]::Ordinal))) -or
     (!$reason -and $errorMessage)){throw "Unexpected result for $case $errorMessage"}
  if($case -eq 'legacy'){& $validate -Archive $path -Id $Id -DataOnly | Out-Null}
  if($case -eq 'mixed'){
   try{& $validate -Archive $path -Id $Id -DataOnly | Out-Null; throw 'Accepted mixed client directories'}
   catch{if($_.Exception.Message -notlike '混合的新旧扩展目录 *'){throw}}
  }
  Write-Host "ROLE EXTENSION TEST PASS $case $errorMessage"
 }
}finally{$source.Dispose()}

#requires -Version 7.0
# Offline. Only the optional wire test reads the SPT runtime assemblies.
[CmdletBinding()]
param([string]$Editor=$env:CB_UNITY,[string]$GameDir=$env:CB_GAME,[switch]$VerifyServer,
      [ValidateRange(2,254)][int]$Count=2)
$ErrorActionPreference='Stop'
$sdk=Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot/WorkspaceCleanup.ps1"
Assert-CbPlainPath $sdk -IgnorePins
if(Test-Path -LiteralPath "$sdk/Build"){Assert-CbPlainPath "$sdk/Build" -IgnorePins}
$source=Join-Path $sdk ("Build/ActionSource-"+[guid]::NewGuid().ToString('N').Substring(0,12))
New-Item -ItemType Directory -Path $source | Out-Null
New-Item -ItemType File -Path "$source/.cb-fixture" | Out-Null
Write-Host "Isolated source $source"

# One source file. The first body has a paired face. Use -Count 254 to
# exercise the maximum 255 TCB1 records without private motion assets.
$entries=@(@{id=11;clip='First';name='First'},@{id=12;clip='Second';name='Second'})
for($offset=2;$offset -lt $Count;$offset++){
 $id=(10+$offset)%254+1
 $entries+=@{id=$id;clip="Body$id";name="Body$id"}
}
$records=@('First','First_Face','Second')
if($Count -gt 2){$records+=@($entries[2..($Count-1)] | ForEach-Object {$_.clip})}
$writer=[IO.BinaryWriter]::new([IO.File]::Open("$source/fixture.motion",'CreateNew'))
try{
 $writer.Write([uint32]0x31424354)
 $writer.Write([byte]$records.Count)
 foreach($name in $records){
  $writer.Write($name)
  $writer.Write([single]1)
  $writer.Write([int]2)
  if($name.EndsWith('_Face')){
   $writer.Write([byte]0)
   $writer.Write([byte]1)
   $writer.Write('Blink_pose')
   $writer.Write([single]0)
   $writer.Write([single]100)
  }else{
   $writer.Write([byte]1)
   $writer.Write([byte]0)
   $writer.Write('joint')
   foreach($component in 0,0,0,1,0,0,0,1){$writer.Write([single]$component)}
  }
 }
}finally{$writer.Dispose()}
function Write-CbTestCatalog {
 @{profile='*';items=$entries}|ConvertTo-Json -Depth 6|Set-Content -LiteralPath "$source/Emotes.json" -Encoding utf8NoBOM
}
Write-CbTestCatalog
$params=@{Pack='test-only';Editor=$Editor;SourceDirectory=$source}
$builder="$PSScriptRoot/New-ActionPack.ps1"
$cases=@('duplicate','audio')
if($Count -lt 254){$cases+='number'}
foreach($case in $cases){
 $entries[1].id=if($case -eq 'duplicate'){11}else{12}
 $entries[0].audio=if($case -eq 'audio'){'../escape.wav'}else{''}
 Write-CbTestCatalog
 $id=if($case -eq 'number'){(10+$Count)%254+1}else{11}
 $failed=$false
 try{& $builder @params -ActionId $id | Out-Null}
 catch{
  $reason=@{number='未找到动作编号';duplicate='动作编号或轨道标识';audio='音频绑定'}
  if(!$_.Exception.Message.StartsWith($reason[$case])){throw}
  $failed=$true
 }
 if(!$failed){throw "Invalid action input accepted $case"}
}
[void]$entries[0].Remove('audio')
Write-CbTestCatalog
$original=(Get-FileHash "$source/fixture.motion").Hash
$both=(& $builder @params | Select-Object -Last 1)
$solo=(& $builder @params -ActionId 11 | Select-Object -Last 1)
if(@(Get-ChildItem -LiteralPath $both -File -Filter '*.zip').Count -ne $Count -or
   @(Get-ChildItem -LiteralPath $solo -File -Filter '*.zip').Count -ne 1){throw 'Unexpected number of packages'}
foreach($file in 'dance-test-only-011.zip','Modules/dance-test-only-011.bundle'){
 if((Get-FileHash "$both/$file").Hash -ne (Get-FileHash "$solo/$file").Hash){throw "Module not reproducible $file"}
}
if((Get-FileHash "$source/fixture.motion").Hash -ne $original){throw 'Modified original motion'}
if($VerifyServer){
 $files=@(Get-ChildItem -LiteralPath "$both/Modules" -File -Filter '*.bundle' | ForEach-Object FullName)
 & "$PSScriptRoot/TestActionModules.ps1" -GameDir $GameDir -Bundles $files
}
Write-Host "ACTION AUTHOR PASS items=$Count validation, split, face, isolated readback, stable ZIP $both"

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

# A neutral rigid triangle and two uses of the same skinned triangle.
# The second skin instance has a constant pose, i.e. a zero-length clip.
$propDir=New-Item -ItemType Directory -Path "$source/Props"
foreach($model in 'Rigid','Skin'){
 $skinned=$model -eq 'Skin'
 $writer=[IO.BinaryWriter]::new([IO.File]::Open("$propDir/$model.meshdata",'CreateNew'))
 try{
  $writer.Write(3);$writer.Write(3);$writer.Write([int]$skinned)
  foreach($id in 0,1,2){
   $u=[int]($id -eq 1);$v=[int]($id -eq 2)
   foreach($c in $u,$v,0,0,0,1,$u,$v){$writer.Write([single]$c)}
   if($skinned){
    foreach($index in 0,0,0,0){$writer.Write($index)}
    foreach($weight in 1,0,0,0){$writer.Write([single]$weight)}
   }
  }
  foreach($index in 0,1,2){$writer.Write($index)}
  if($skinned){foreach($i in 0..15){$writer.Write([single][int]($i%5 -eq 0))}}
 }finally{$writer.Dispose()}
}
foreach($keys in 1,2){
 $writer=[IO.BinaryWriter]::new([IO.File]::Open("$propDir/Part$keys.curves",'CreateNew'))
 try{
  $writer.Write(1);$writer.Write(0);$writer.Write([byte][char]'p');$writer.Write([byte]0);$writer.Write($keys)
  for($i=0;$i -lt $keys;$i++){$writer.Write([single]$i);$writer.Write([single]($i+1))}
 }finally{$writer.Dispose()}
}
$entries[0].props=@(
 @{key='Item';model='Rigid';mount='hand_l';parents=@();textures=@();animated=$false}
 @{key='Part1';model='Skin';mount='scene';parents=@(-1);textures=@();animated=$true}
 @{key='Part2';model='Skin';mount='floor';parents=@(-1);textures=@();animated=$true}
)
function Write-CbTestCatalog {
 @{profile='*';items=$entries}|ConvertTo-Json -Depth 6|Set-Content -LiteralPath "$source/Emotes.json" -Encoding utf8NoBOM
}
Write-CbTestCatalog
$params=@{Pack='test-only';Editor=$Editor;SourceDirectory=$source}
$builder="$PSScriptRoot/New-ActionPack.ps1"
$cases=@('duplicate','audio','model','key','texture','parent','hands','mount')
if($Count -lt 254){$cases+='number'}
foreach($case in $cases){
 $entries[1].id=if($case -eq 'duplicate'){11}else{12}
 $entries[0].audio=if($case -eq 'audio'){'../escape.wav'}else{''}
 $entries[0].props[0].model=if($case -eq 'model'){'..\escape'}else{'Rigid'}
 $entries[0].props[0].key=if($case -eq 'key'){'pArt2'}else{'Item'}
 $entries[0].props[0].textures=@(if($case -eq 'texture'){'../bad_D.png'})
 $entries[0].props[0].parents=@(if($case -eq 'parent'){-0.5})
 $entries[0].props[0].mount=if($case -eq 'mount'){'other'}elseif($case -eq 'hands'){'hands'}else{'hand_l'}
 Write-CbTestCatalog
 $id=if($case -eq 'number'){(10+$Count)%254+1}else{11}
 $failed=$false
 try{& $builder @params -ActionId $id | Out-Null}
 catch{
  $reason=@{number='未找到动作编号';duplicate='动作编号或轨道标识';audio='音频绑定'
            model='道具标识或模型名';key='道具标识重复';texture='道具贴图必须';mount='道具标识重复'
            parent='道具父级必须';hands='道具需提供有效'}
  if(!$_.Exception.Message.StartsWith($reason[$case])){throw}
  $failed=$true
 }
 if(!$failed){throw "Invalid action input accepted $case"}
}
[void]$entries[0].Remove('audio')
$entries[0].props[0].mount='hand_l'
Write-CbTestCatalog
$original=(Get-FileHash "$source/fixture.motion").Hash
$both=(& $builder @params | Select-Object -Last 1)
$solo=(& $builder @params -ActionId 11 | Select-Object -Last 1)
foreach($path in $both,$solo){
 if(!(Select-String -LiteralPath "$path/book.log" -Pattern '^CB PROPS PASS 11 instances=3 models=2 clips=2$' -Quiet)){
  throw "Incomplete prop readback $path"
 }
}
if(@(Get-ChildItem -LiteralPath $both -File -Filter '*.zip').Count -ne $Count -or
   @(Get-ChildItem -LiteralPath $solo -File -Filter '*.zip').Count -ne 1){throw 'Unexpected number of packages'}
foreach($file in 'dance-test-only-011.zip','Modules/dance-test-only-011.bundle'){
 if((Get-FileHash "$both/$file").Hash -ne (Get-FileHash "$solo/$file").Hash){throw "Module not reproducible $file"}
}
if((Get-FileHash "$source/fixture.motion").Hash -ne $original){throw 'Modified original motion'}
# Compile negative tests only in this run's isolated, already-imported Editor.
. "$PSScriptRoot/Unity6Checks.ps1"
$work=Join-Path $sdk ("Build/Book-"+(Split-Path -Leaf $solo))
Assert-CbPlainPath $work -IgnorePins
Copy-CbVerifiedSdkSource $sdk 'Tests/Dance27/ActionPropSourceTests.cs' "$work/Unity/Assets/Editor/ActionPropSourceTests.cs"
Invoke-CbUnity6 -Workspace $work -Editor $Editor -Step propcheck -Method ActionPropSourceTests.Run -Parameters @{
 '-cbFixture'=$source
} -Expected 'CB PROP SOURCE PASS'
if($VerifyServer){
 $files=@(Get-ChildItem -LiteralPath "$both/Modules" -File -Filter '*.bundle' | ForEach-Object FullName)
 & "$PSScriptRoot/TestActionModules.ps1" -GameDir $GameDir -Bundles $files
}
Write-Host "ACTION AUTHOR PASS items=$Count validation, split, face, props, isolated readback, stable ZIP $both"

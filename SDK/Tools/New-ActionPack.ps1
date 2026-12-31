#requires -Version 7.0
[CmdletBinding()]
param(
 [Parameter(Mandatory)][Alias('动作包')][string]$Pack,
 [Alias('编辑器')][string]$Editor=$env:CB_UNITY,
 [Alias('游戏目录')][string]$GameDir,
 [Alias('动作源目录')][string]$SourceDirectory,
 [Alias('动作编号')][ValidateRange(1,254)][int]$ActionId,
 [Alias('使用已有资源包')][switch]$UseBuiltBundle,
 [Alias('旧动作库')][string]$BuiltBundle
)
$ErrorActionPreference='Stop'
if($Pack -cnotmatch '\A[a-z0-9][a-z0-9_-]{0,47}\z' -or $Pack -match '^(con|prn|aux|nul|com[1-9]|lpt[1-9])$'){
 throw '动作标识需为 1 至 48 位小写字母、数字、下划线或连字符，以字母或数字开头，避开设备名。'
}
if($UseBuiltBundle -and ($SourceDirectory -or $ActionId)){throw '旧动作库只能整体迁移。单项导出需要动作源目录。'}
if($BuiltBundle -and !$UseBuiltBundle){throw '指定旧文件时需同时提供 -UseBuiltBundle'}
if($GameDir){
 . "$PSScriptRoot/SptCompatibility.ps1"
 [void](Get-CbSptInstallation -GameDir $GameDir -Server)
}
$root=Split-Path $PSScriptRoot -Parent
. "$PSScriptRoot/WorkspaceCleanup.ps1"
. "$PSScriptRoot/Unity6Checks.ps1"
. "$PSScriptRoot/CBLicenses.ps1"
Assert-CbPlainPath $root -IgnorePins
$books="$root/Build/Books/$Pack"
foreach($parent in "$root/Build","$root/Build/Books",$books){
 if(Test-Path -LiteralPath $parent){Assert-CbPlainPath $parent -IgnorePins}
}
$tag=[guid]::NewGuid().ToString('N').Substring(0,12)
$output=Join-Path $books $tag
$modules=Join-Path $output 'Modules'
$names=@()
if($UseBuiltBundle){
 if(!$BuiltBundle){$BuiltBundle="$books/cb-actions-$Pack.bundle"}
 $old=Get-Item -LiteralPath $BuiltBundle
 if($old.Name -cne "cb-actions-$Pack.bundle"){throw '保留旧动作库的原始标识和文件名'}
 Assert-CbPlainPath $old.FullName -IgnorePins
 $names=@($old.Name)
}else{
 if(!$SourceDirectory){$SourceDirectory="$root/ActionPacks/$Pack"}
 $src=(Get-Item -LiteralPath $SourceDirectory).FullName
 Assert-CbPlainPath $src -IgnorePins
 $catalog=Join-Path $src 'Emotes.json'
 Assert-CbPlainPath $catalog -IgnorePins
 if((Get-Item -LiteralPath $catalog).Length -gt 1048576){throw '动作清单过大'}
 $meta=Get-Content -LiteralPath $catalog -Raw | ConvertFrom-Json -Depth 32
 if($meta.items -isnot [array] -or !$meta.items.Count -or $meta.items.Count -gt 254){throw '动作数量必须在 1 至 254 之间'}
 $ids=[Collections.Generic.HashSet[int]]::new()
 $clips=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
 foreach($row in $meta.items){
  if($row.id -isnot [long] -and $row.id -isnot [int] -or $row.id -lt 1 -or $row.id -gt 254 -or !$ids.Add($row.id) -or
     [string]::IsNullOrWhiteSpace($row.clip) -or !$clips.Add($row.clip)){throw '动作编号或轨道标识无效或重复'}
  if($ActionId -and $ActionId -ne $row.id){continue}
  $names+=('dance-{0}-{1:D3}.bundle' -f $Pack,$row.id)
  if($null -ne $row.props){
   if($row.props -isnot [array] -or $row.props.Count -gt 12){throw '道具列表最多允许 12 项'}
   $propIds=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
   foreach($prop in $row.props){
    foreach($token in $prop.key,$prop.model){
     if($token -isnot [string] -or $token -cnotmatch '\A[A-Za-z0-9_-]{1,96}\z' -or $token -match '^(con|prn|aux|nul|com[1-9]|lpt[1-9])$'){
      throw '道具标识或模型名无效'
     }
    }
    if(!$propIds.Add($prop.key) -or $prop.mount -isnot [string] -or $prop.mount -cnotin 'scene','floor','hand_l','hand_r','hands'){
     throw '道具标识重复或挂点无效'
    }
    if($prop.parents -isnot [array] -or $prop.parents.Count -gt 256 -or ($prop.mount -ceq 'hands' -and $prop.parents.Count -lt 10)){
     throw '道具需提供有效的 parents 数组，双手挂点需包含关节 8 和 9'
    }
    foreach($joint in $prop.parents){
     if(($joint -isnot [long] -and $joint -isnot [int]) -or $joint -lt -1 -or $joint -ge $prop.parents.Count){
      throw '道具父级必须是有效的整数索引或 -1'
     }
    }
    if($null -ne $prop.animated -and $prop.animated -isnot [bool]){throw '道具 animated 需使用布尔值'}
    if($null -ne $prop.textures -and ($prop.textures -isnot [array] -or $prop.textures.Count -gt 11)){throw '道具贴图列表最多允许 11 张'}
    foreach($png in $prop.textures){
     if($png -isnot [string] -or $png -cnotmatch '\A[A-Za-z0-9_-]+_(D|CL|N|E|S|M|CS|DFL|DFLC|STT|Highlight|FX)\.png\z' -or $png.Length -gt 128){
      throw '道具贴图必须是 Props 直属的带有槽位后缀的 PNG 文件'
     }
     Assert-CbPlainPath "$src/Props/$png" -IgnorePins
    }
    Assert-CbPlainPath "$src/Props/$($prop.model).meshdata" -IgnorePins
    if($prop.animated){Assert-CbPlainPath "$src/Props/$($prop.key).curves" -IgnorePins}
   }
  }
  foreach($file in $row.audio,$row.intro){
   if([string]::IsNullOrWhiteSpace($file)){continue}
   if($file -ne [IO.Path]::GetFileName($file) -or $file -notmatch '\.(wav|ogg)$' -or $file.IndexOfAny([IO.Path]::GetInvalidFileNameChars()) -ge 0){
    throw '音频绑定只能指向 Audio 目录内的单个 WAV 或 OGG 文件'
   }
   Assert-CbPlainPath "$src/Audio/$file" -IgnorePins
  }
 }
 if(!$names.Count){throw "未找到动作编号 $ActionId"}
 $tracks=@(Get-ChildItem -LiteralPath $src -Filter '*.motion' -Force -File)
 if(!$tracks.Count){throw '缺少 .motion 轨道'}
 foreach($file in $tracks){Assert-CbPlainPath $file.FullName -IgnorePins}
 if(!$Editor -or (Get-Item -LiteralPath $Editor).VersionInfo.ProductVersion -notmatch '^6000\.5\.7f1([ _]|$)'){throw '需要 Unity 6000.5.7f1'}
}
New-Item -ItemType Directory -Path $output | Out-Null
[void][IO.Directory]::CreateDirectory($modules)
if($UseBuiltBundle){
 [IO.File]::Copy($old.FullName,(Join-Path $modules $old.Name))
}else{
 $workspace=Join-Path $root "Build/Book-$tag"
 New-Item -ItemType Directory -Path $workspace | Out-Null
 Initialize-CbUnity6Project -Sdk $root -Work $workspace -VerifyInputs -BuildBundles
 $raw=Join-Path $workspace 'Modules'
 Invoke-CbUnity6 -Workspace $workspace -Editor $Editor -Step book -Method ActionBookBuilder.Run -TimeoutSeconds 3600 -Parameters @{
  '-cbSource'=$src; '-cbPack'=$Pack; '-cbOutput'=$raw; '-cbAction'="$ActionId"
 } -Expected "CB BOOK PASS $Pack $($names.Count)"
 [IO.File]::Copy("$workspace/book.log","$output/book.log")
 $actual=@(Get-ChildItem -LiteralPath $raw -Filter '*.bundle' -File | ForEach-Object Name)
 if(Compare-Object $names $actual -CaseSensitive){throw '导出的模块与所选的动作清单不一致'}
 foreach($name in $names){[IO.File]::Copy("$raw/$name","$modules/$name")}
}
$prefix='SPT_Runtime/user/mods/CharacterBridge.Server/bundles/characterbridge/actions/'
$notices=Get-CbNoticeFiles
$noticeKeys=[string[]]$notices.Keys
[Array]::Sort($noticeKeys,[StringComparer]::Ordinal)
$hashes=foreach($name in $names){
 $file=Join-Path $modules $name
 Assert-CbUnity6Bundle $file -LegacyAction:$UseBuiltBundle
 $digest=(Get-FileHash -LiteralPath $file).Hash
 $zip=Join-Path $output ([IO.Path]::ChangeExtension($name,'.zip'))
 $archive=[IO.Compression.ZipFile]::Open($zip,'Create')
 try{
  # Timestamps should not turn an identical single-module rebuild into an update.
  $payloads=[ordered]@{($prefix+$name)=$file}
  foreach($entry in $noticeKeys){$payloads.Add("CharacterBridge-Licenses/$entry",$notices[$entry])}
  foreach($key in $payloads.Keys){
   $entry=$archive.CreateEntry($key)
   # SPT indexes by length and mtime. Equal-length updates must not
   # inherit an identical timestamp after extraction. ZIP rounds to 2 s.
   $stamp=[DateTimeOffset]::new(2000,1,1,0,0,0,[TimeSpan]::Zero)
   if($key -ceq ($prefix+$name)){$stamp=$stamp.AddSeconds(2*([Convert]::ToUInt32($digest.Substring(0,8),16)%315532800L))}
   $entry.LastWriteTime=$stamp
   $stream=$entry.Open()
   try{
    $source=[IO.File]::OpenRead($payloads[$key])
    try{$source.CopyTo($stream)}finally{$source.Dispose()}
   }finally{$stream.Dispose()}
  }
 }finally{$archive.Dispose()}
 Assert-CbNoticeArchive $zip
 $archive=[IO.Compression.ZipFile]::OpenRead($zip)
 try{
  $payload=@($archive.Entries|Where-Object { !$_.FullName.StartsWith('CharacterBridge-Licenses/',[StringComparison]::Ordinal) })
  if($payload.Count -ne 1 -or $payload[0].FullName -cne ($prefix+$name)){throw "动作包路径不符 $name"}
  $stream=$payload[0].Open()
  try{if((Get-FileHash -InputStream $stream).Hash -cne $digest){throw "动作包校验失败 $name"}}finally{$stream.Dispose()}
 }finally{$archive.Dispose()}
 "$digest  Modules/$name"
 "$((Get-FileHash -LiteralPath $zip).Hash)  $([IO.Path]::GetFileName($zip))"
}
$hashes | Set-Content -LiteralPath "$output/SHA256SUMS.txt" -Encoding utf8NoBOM
Write-Host "ACTION PACKAGE PASS files=$($names.Count) legacy=$([bool]$UseBuiltBundle)"
Write-Output $output

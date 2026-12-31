#requires -Version 7.0
<#
.SYNOPSIS
核对安装包、本机插件和本次 BepInEx 启动标记。不会启动或修改游戏。
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Archive,
    [string]$GameDir = $env:CB_GAME,
    [Parameter(Mandatory)][datetime]$StartedAfter,
    [switch]$RequireSample
)
$ErrorActionPreference = 'Stop'
if (!$GameDir) { throw 'Specify -GameDir or set CB_GAME.' }
$version = (Get-Content "$PSScriptRoot/../VERSION" -Raw).Trim()
. "$PSScriptRoot/SptCompatibility.ps1"
$spt = Get-CbSptInstallation -GameDir $GameDir -Client
$stage = if ((Split-Path -Leaf $Archive) -match '-IL2CPP-(P[12])-') { $Matches[1] } else { 'P5' }
$zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Archive).Path)
try {
    foreach ($name in 'CharacterBridge.dll','CharacterBridge.API.dll') {
        $relative = "BepInEx/plugins/CharacterBridge/$name"
        $entry = @($zip.Entries | Where-Object FullName -CEQ $relative)
        if ($entry.Count -ne 1) { throw "Expected one $relative" }
        $stream = $entry[0].Open()
        try { $hash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
        finally { $stream.Dispose() }
        if ($hash -ne (Get-FileHash -LiteralPath (Join-Path $GameDir $relative)).Hash) {
            throw "Installed DLL differs from the archive: $name"
        }
    }
} finally { $zip.Dispose() }

$log = Get-Item -LiteralPath "$GameDir/BepInEx/LogOutput.log"
if ($log.LastWriteTimeUtc -le $StartedAfter.ToUniversalTime()) { throw 'No new BepInEx log' }
# Restrict matches to the last preloader run, even when append logging is enabled.
$lines = Get-Content -LiteralPath $log.FullName -Encoding utf8
$start = -1
for ($i = $lines.Count - 1; $i -ge 0; $i--) {
    if ($lines[$i] -match '^\[Message\s*:\s*Preloader\] .* - EscapeFromTarkov ') { $start = $i; break }
}
if ($start -lt 0) { throw 'No EFT preloader session found' }
$current = $lines[$start..($lines.Count - 1)]
if ($current -match '^\[(Error|Fatal)\b.*CharacterBridge') { throw 'CharacterBridge error in current log' }
$loaded = if ($stage -eq 'P5') { "CharacterBridge $version IL2CPP loaded. P5 workshop preview." }
          else { "CharacterBridge $version IL2CPP $stage loaded." }
$markers = @('Running under Unity 6000.5.7f1', "Loading [SPTushonka Custom $spt]",
             "Loading [Volcano-CharacterBridge $version]", $loaded,
             'CharacterBridge LateUpdate active')
# The idle sampler retains its original P2 label in the workshop.
$sample = if ($stage -eq 'P1') { 'P1 LateUpdate n=600 ' } else { 'P2 LateUpdate n=600 ' }
if ($RequireSample) { $markers += $sample }
$position = -1
foreach ($marker in $markers) {
    $hits = @($current | Select-String -SimpleMatch -CaseSensitive $marker)
    if (!$hits.Count -or $hits[0].LineNumber -le $position) { throw "Missing or out-of-order marker: $marker" }
    if ($marker -ne $sample -and $hits.Count -ne 1) { throw "Duplicate startup marker: $marker" }
    $position = $hits[0].LineNumber
}
Write-Host "$stage runtime PASS $version | SPT $spt, DLL hashes, loader order, LateUpdate"
if ($RequireSample) { Write-Host ($hits[-1].Line.Substring($hits[-1].Line.IndexOf($sample))) }

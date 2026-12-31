#requires -Version 7.0
<#
.SYNOPSIS
Verify a previously built -Unified ZIP against another SPT 5.0.x installation.
Compile the harness in an isolated output tree. The ZIP is inspected, never installed or executed.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Archive,
    [string]$GameDir = $env:CB_GAME,
    [switch]$WithRoles,
    [switch]$WithDance,
    [switch]$CoreOnly
)
$ErrorActionPreference = 'Stop'
$sdk = Split-Path -Parent $PSScriptRoot
. "$sdk/Tools/SptCompatibility.ps1"
. "$sdk/Tools/CBLicenses.ps1"
. "$sdk/Tools/WorkspaceCleanup.ps1"
$GameDir = (Resolve-Path -LiteralPath $GameDir).Path
$Archive = (Resolve-Path -LiteralPath $Archive).Path
$version = (Get-Content -LiteralPath "$sdk/VERSION" -Raw).Trim()
$spt = Get-CbSptInstallation -GameDir $GameDir -Client -Server:(!$CoreOnly)
Assert-CbSptPlayer -GameDir $GameDir
$stamp = (Get-FileHash -LiteralPath $Archive).Hash
Assert-CbNoticeArchive $Archive

foreach ($patch in '0','1','17','127') {
    foreach ($suffix in '', '+abc.0123') {
        $v = "5.0.$patch"
        if ((Get-CbSptRelease "$v$suffix") -cne $v -or (Get-CbSptRelease "$v-RELEASE$suffix" -Server) -cne $v) {
            throw "Missing patch $v"
        }
    }
}
foreach ($bad in '4.1.7','5.0','5.0.01','5.0.1.0','5x0x1','5.0.1+','5.0.1-pre.1','5.0.1+bad/1','5.0.1-beta','5.1.0','6.0.0') {
    foreach ($server in $false,$true) {
        $inputVersion = if ($server) { "$bad-RELEASE" } else { $bad }
        # A +suffix can itself contain "-RELEASE". It must still follow a valid patch.
        $rejected = $false
        try { [void](Get-CbSptRelease $inputVersion -Server:$server) } catch { $rejected = $true }
        if (!$rejected) { throw "Invalid version accepted $inputVersion" }
    }
}
Assert-CbPlainPath $sdk -IgnorePins
if (Test-Path -LiteralPath "$sdk/Build") { Assert-CbPlainPath "$sdk/Build" -IgnorePins }
$work = Join-Path $sdk ("Build/StartupTest-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
New-Item -ItemType File -Path "$work/.cb-fixture" | Out-Null
$client = "$PSScriptRoot/IL2CPP"
& dotnet build "$client/ClientLifecycleTests.csproj" -c Release --nologo -v:q -warnaserror "-p:GameDir=$GameDir" --artifacts-path "$work/harness"
if ($LASTEXITCODE) { throw 'Cannot compile target discovery harness' }
$roles = if ($WithRoles) { @(Get-Content -LiteralPath "$sdk/Tools/RoleExtensions.txt").Count } else { 0 }
& dotnet "$work/harness/bin/ClientLifecycleTests/release/ClientLifecycleTests.dll" $GameDir --install-manifest $Archive $roles $WithDance.IsPresent
if ($LASTEXITCODE) { throw "Unified package doesn't match SPT $spt" }

# Verify the startup log parser on synthetic sessions. This is not a game launch.
$folder = 'BepInEx/plugins/CharacterBridge'
$modules = 'BepInEx/plugins/sptushonka'
[void][IO.Directory]::CreateDirectory("$work/$folder")
[void][IO.Directory]::CreateDirectory("$work/$modules")
foreach ($part in 'Custom','Common','Reflection') {
    [IO.File]::Copy("$GameDir/$modules/SPTushonka.$part.dll","$work/$modules/SPTushonka.$part.dll")
}
$zip = [IO.Compression.ZipFile]::OpenRead($Archive)
try {
    $serverPath = 'SPT_Runtime/user/mods/CharacterBridge.Server/CharacterBridge.Server.dll'
    if (($serverPath -cin $zip.Entries.FullName) -eq [bool]$CoreOnly) { throw 'Unexpected server selection' }
    foreach ($name in 'CharacterBridge.dll','CharacterBridge.API.dll') {
        [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry("$folder/$name"),"$work/$folder/$name",$false)
    }
} finally { $zip.Dispose() }
$argsForStartup = @{
    GameDir = $work
    Archive = $Archive
    StartedAfter = [datetime]::UtcNow.AddMinutes(-1)
    RequireSample = $true
}
$session = @(
    '[Message: Preloader] BepInXDX - EscapeFromTarkov (test)'
    '[Info   :  BepInXDX] Running under Unity 6000.5.7f1'
    "[Info   :  BepInXDX] Loading [SPTushonka Custom $spt]"
    "[Info   :  BepInXDX] Loading [Volcano-CharacterBridge $version]"
    "[Info   :Volcano-CharacterBridge] CharacterBridge $version IL2CPP loaded. P5 workshop preview."
    '[Info   :Volcano-CharacterBridge] CharacterBridge LateUpdate active'
    '[Info   :Volcano-CharacterBridge] P2 LateUpdate n=600 mean=10'
)
$log = "$work/BepInEx/LogOutput.log"
$session + $session | Set-Content -LiteralPath $log -Encoding utf8
& "$sdk/Tools/TestClientStartup.ps1" @argsForStartup 6>$null
if ($LASTEXITCODE) { throw 'Synthetic startup failed' }
foreach ($failure in 'version','duplicate','dependency','order','stale') {
    $lines = $session.Clone()
    switch ($failure) {
        version    { $lines[2] = $lines[2].Replace($spt,'5.1.0') }
        duplicate  { $lines += $lines[4] }
        dependency { $lines += '[Error : BepInXDX] Could not load CharacterBridge' }
        order      { $lines[3],$lines[2] = $lines[2],$lines[3] }
        stale      { $lines = $lines[0..3] }
    }
    $session + $lines | Set-Content -LiteralPath $log -Encoding utf8
    $rejected = $false
    try { & "$sdk/Tools/TestClientStartup.ps1" @argsForStartup 6>$null } catch { $rejected = $true }
    if (!$rejected) { throw "Synthetic startup accepted $failure" }
}
if ((Get-FileHash -LiteralPath $Archive).Hash -cne $stamp) { throw 'Archive changed during verification' }
Write-Host "SPT PATCH PASS $spt | release rules, plugin scan, synthetic startup logs | SHA256 $stamp"

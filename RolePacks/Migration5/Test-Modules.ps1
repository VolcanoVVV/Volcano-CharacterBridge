#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Workspace,
    [Parameter(Mandatory)][string]$SharedActions,
    [string]$Editor = $env:CB_UNITY
)
$ErrorActionPreference = 'Stop'
$sdk = (Resolve-Path -LiteralPath "$PSScriptRoot/../../SDK").Path
. "$sdk/Tools/WorkspaceCleanup.ps1"
. "$sdk/Tools/Unity6Checks.ps1"
$w = (Resolve-Path -LiteralPath $Workspace).Path
Assert-CbPlainPath $w -IgnorePins
if ((Split-Path $w -Parent) -ne "$sdk\Build" -or (Split-Path $w -Leaf) -cnotmatch '^Unity6-[0-9a-f]{12}$') {
    throw 'Supply the isolated role workspace'
}
$trial = & "$sdk/Tools/TestUnity6.ps1" -Editor $Editor -VerifyInputs -PassThru -BuildBundles -WithDance
$receipt = Get-Content "$sdk/SHA256SUMS.txt"
function Copy-TestInput([string]$Source, [string]$Destination) {
    Assert-CbPlainPath $Source -IgnorePins
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Destination))
    [IO.File]::Copy($Source,$Destination,$false)
}
function Copy-VerifiedInput([string]$Relative, [string]$Target) {
    if ($Relative -notmatch '^(Author|Client|Tests|Dance)/[\w./-]+$' -or $Relative.Contains('..') -or
        $Target -notmatch '^(Unity/Assets/[\w-]+\.(cs|shader)|(upper|hand)\.paths)$') { throw "Unexpected input $Relative" }
    $dest = "$trial/$Target"
    Copy-TestInput "$sdk/$Relative" $dest
    if ($receipt -notcontains "$((Get-FileHash -LiteralPath $dest).Hash)  $Relative") { throw "Input changed $Relative" }
}
# Reuse the current SDK's interaction fixture source list without copying
# any generated shaders or editor output from a previous test run.
$spec = 'Tools/TestUnity6Interactions.ps1'
Assert-CbPlainPath "$sdk/$spec" -IgnorePins
$pin = @($receipt | Where-Object { $_.EndsWith("  $spec") })
if ($pin.Count -ne 1) { throw 'Missing fixture source list' }
Assert-CbCoreInput "$sdk/$spec" $pin[0].Substring(0,64)
foreach ($line in [IO.File]::ReadLines("$sdk/$spec")) {
    if ($line -cmatch "^\s+'([^']+)'\s*=\s*'([^']+)'\s*$") { Copy-VerifiedInput $Matches[1] $Matches[2] }
}
foreach ($script in 'Tests/Dance27/OrbitWitness.cs','Tests/Dance27/OrbitTests.cs','Dance/ActionPreview.cs','Tests/PlaybackTests.cs') {
    Copy-VerifiedInput $script ('Unity/Assets/' + [IO.Path]::GetFileName($script))
}
$assets = "$trial/Unity/Assets"
if (Test-Path "$assets/csc.rsp") { throw 'Unexpected compiler options' }
Set-Content "$assets/csc.rsp" '-define:CB_MANAGED_CLOTH;CB_DANCE_TEST' -Encoding utf8
$extensions = Get-Content "$sdk/Tools/RoleExtensions.txt"
foreach ($id in $extensions) {
    if ($id -cnotmatch '^[A-Za-z][A-Za-z0-9]{1,29}$') { throw "Invalid role ID $id" }
    $dir = "$sdk/../RolePacks/$id"
    Assert-CbPlainPath $dir -IgnorePins
    # Lumine's native SlotView hooks are exercised in the IL2CPP checks.
    # The editor verifies the real mount names on the final prefab.
    foreach ($script in Get-ChildItem -LiteralPath $dir -File -Filter '*.cs') {
        if ($id -eq 'Lumine' -and $script.Name -ne 'LumineMounts.cs') { continue }
        Copy-TestInput $script.FullName "$assets/LocalRoles/$id/$($script.Name)"
    }
}
Copy-TestInput "$PSScriptRoot/Tests/ModuleCheck.cs" "$assets/ModuleCheck.cs"
$stage = "$trial/ServerStage"
$roles = Get-Content "$PSScriptRoot/roles.json" -Raw | ConvertFrom-Json
foreach ($role in $roles) {
    $id = $role.id
    if ($id -cnotmatch '^[A-Za-z][A-Za-z0-9]{1,29}$') { throw "Invalid role $id" }
    $stem = $id.ToLowerInvariant()
    $proof = Get-Content "$w/Proof/$id/parity.json" -Raw | ConvertFrom-Json
    foreach ($part in $proof.files.psobject.Properties) {
        $key = switch ($part.Name) {
            avatar { "characterbridge/$stem.bundle" }
            actions { "characterbridge/actions/$stem.bundle" }
            { $_ -in 'head','top','bottom','hands' } { "volcano_$stem/$($_).bundle" }
            default { throw "Unexpected part $_" }
        }
        $path = "SPT_Runtime/user/mods/Volcano-$id/bundles/$key"
        Copy-TestInput "$w/ServerStage/$path" "$stage/$path"
        if ((Get-FileHash -LiteralPath "$stage/$path").Hash -ne $part.Value.sha256) { throw "Changed input $path" }
    }
}
Assert-CbUnity6Bundle $SharedActions
Copy-TestInput $SharedActions "$stage/shared-actions.bundle"
$game = $env:CB_GAME
$trace = $env:CB_WRIST_TRACE
$capture = $env:CB_TEST32
try {
    $env:CB_GAME = $stage
    $env:CB_WRIST_TRACE = $null
    $env:CB_TEST32 = $null
    foreach ($mode in 'Run','Rifles','Props','Wrists') {
        $expected = @()
        foreach ($id in $extensions) {
            if ($id -eq 'Lumine') { continue }
            $expected += "MODULE ACTIVE $id "
            if ($mode -eq 'Run') { $expected += "WORKSHOP EXTENSION PASS $id" }
        }
        if ($mode -eq 'Run') { $expected += 'MODULE MOUNTS PASS Lumine','MODULE CONFIG PASS Yvonne' }
        foreach ($id in $roles.id) {
            $expected += switch ($mode) {
                Run { "BODY PROBE PASS $id frames=31"; "HAND VOLUME $id "; "HAND SAMPLE PASS $id"; "PLAYBACK PASS $id " }
                Rifles { foreach ($hz in 30,60,120) { "RIFLE $id hz=$hz "; "PREVIEW INSPECT PASS $id hz=$hz " } }
                Props { foreach ($hz in 30,60,120) { "PROPS $id hz=$hz " } }
                Wrists { "WRIST $id seam=" }
            }
        }
        Invoke-CbUnity6 -Editor $Editor -Workspace $trial -Step $mode -Method "ModuleCheck.$mode" -Expected 'INTERACTION complete' -TimeoutSeconds 3600
        $lines = [IO.File]::ReadAllLines("$trial/$mode.log")
        foreach ($marker in $expected) {
            # A trailing space separates the role/Hz from run-specific metrics.
            $pattern = '^' + [regex]::Escape($marker) + $(if ($marker -cmatch '[ =]$') { '.+' } else { '' }) + '$'
            if (!($lines -cmatch $pattern)) { throw "Missing '$marker' in $trial/$mode.log" }
        }
    }
} finally {
    $env:CB_GAME = $game
    $env:CB_WRIST_TRACE = $trace
    $env:CB_TEST32 = $capture
}
Write-Output $trial

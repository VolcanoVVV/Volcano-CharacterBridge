#requires -Version 7.0
# The test script exports its verified paths, inventory and file helpers into
# this scope. No arbitrary prior plan file is accepted as installation input.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Release,
    [Parameter(Mandatory)][ValidatePattern('^[a-fA-F0-9]{64}$')][string]$ManifestSHA,
    [Parameter(Mandatory)][string]$GameDir,
    [switch]$Apply
)
$ErrorActionPreference = 'Stop'
function Assert-GameClosed {
    $busy = @(Get-Process -Name EscapeFromTarkov,SPT.Server,SPTarkov.Server -ErrorAction SilentlyContinue)
    if ($busy.Count) { throw "Close the game and server before installing. Active processes $($busy.Id)" }
}
if ($Apply) { Assert-GameClosed }
. "$PSScriptRoot/Test-LocalPackage.ps1" -Release $Release -ManifestSHA $ManifestSHA -GameDir $GameDir
if (!$Apply -or !$pending.Count) { return }
Assert-GameClosed
if ([IO.Path]::GetPathRoot($game) -ne [IO.Path]::GetPathRoot($sdk)) {
    throw 'Atomic local deployment requires a single volume'
}
$backup = Join-Path "$sdk/Build" "RoleBackup-$runId"
if (Test-Path -LiteralPath $backup) { throw "Backup path occupied $backup" }
[void][IO.Directory]::CreateDirectory($backup)
[IO.File]::WriteAllText("$backup/.cb-keep",'')
Copy-CheckedFile "$work/Plan.json" "$backup/Plan.json" (Get-LocalDigest "$work/Plan.json")
foreach ($key in $prior.Keys) {
    Copy-CheckedFile (Get-CheckedChild $game $key) (Get-CheckedChild $backup "Original/$key") $prior[$key]
}
Write-Host "Backup $backup"
# Staging and atomic replace/create stay on one volume. Keep a second copy
# of the originals in case installation is interrupted during recovery.
foreach ($key in $pending) {
    Copy-CheckedFile (Get-CheckedChild $work $key) (Get-CheckedChild $backup "Pending/$key") $payload[$key]
}
foreach ($key in $core) {
    if ((Get-LocalDigest (Get-CheckedChild $game $key)) -ne $coreHash[$key]) { throw "Framework changed $key" }
}
$done = [Collections.Generic.List[string]]::new()
try {
    foreach ($key in $pending) {
        Assert-GameClosed
        $target = Get-CheckedChild $game $key
        $temp = Get-CheckedChild $backup "Pending/$key"
        if ($prior.ContainsKey($key)) {
            if ((Get-LocalDigest $target) -ne $prior[$key]) { throw "Destination changed $key" }
            $undo = Get-CheckedChild $backup "Replaced/$key"
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($undo))
            [IO.File]::Replace($temp,$target,$undo)
        } else {
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
            [IO.File]::Move($temp,$target,$false)
        }
        $done.Add($key)
        [IO.File]::AppendAllText("$backup/Applied.txt",$key + [Environment]::NewLine)
    }
    foreach ($key in $payload.Keys) {
        if ((Get-LocalDigest (Get-CheckedChild $game $key)) -ne $payload[$key]) { throw "Readback failed $key" }
    }
    [IO.File]::WriteAllText("$backup/Verified.txt",$hashes[$archive])
} catch {
    $failure = $_
    for ($i = $done.Count-1; $i -ge 0; $i--) {
        $key = $done[$i]
        try {
            $target = Get-CheckedChild $game $key
            if ((Get-LocalDigest $target) -ne $payload[$key]) { throw "Concurrent modification $target" }
            $back = Get-CheckedChild $backup "Pending/$key"
            if ($prior.ContainsKey($key)) {
                $undo = Get-CheckedChild $backup "Replaced/$key"
                if ((Get-LocalDigest $undo) -ne $prior[$key]) { throw "Unverified backup $undo" }
                [IO.File]::Replace($undo,$target,$back)
            } else { [IO.File]::Move($target,$back,$false) }
        } catch { Write-Warning "Check backup $backup for $key. $_" }
    }
    throw $failure
}
Write-Host "INSTALLED PASS $($payload.Count) files in $game"
Write-Output $backup

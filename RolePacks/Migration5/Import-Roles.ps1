#requires -Version 7.0
# Convert only local, approved source data. Do not import legacy editor code.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Audit,
    [Parameter(Mandatory)][string]$Characters,
    [Parameter(Mandatory)][string]$PilotProjects,
    [Parameter(Mandatory)][string]$LegacyRoles,
    [Parameter(Mandatory)][string]$PilotRoles,
    [string]$Editor = $env:CB_UNITY,
    [string]$Python = 'python'
)
$ErrorActionPreference = 'Stop'
$sdk = (Get-Item -LiteralPath "$PSScriptRoot/../../SDK").FullName
. "$sdk/Tools/WorkspaceCleanup.ps1"
. "$sdk/Tools/Unity6Checks.ps1"
foreach ($inputDir in $Audit,$Characters,$PilotProjects,$LegacyRoles,$PilotRoles) {
    Assert-CbPlainPath $inputDir -IgnorePins
}
& $Python -X utf8 -B -c 'import UnityPy; print("UnityPy", UnityPy.__version__)' | Out-Host
if ($LASTEXITCODE) { throw 'Python with UnityPy is required' }
$work = & "$sdk/Tools/TestUnity6.ps1" -Editor $Editor -VerifyInputs -PassThru -BuildBundles -WithDance -TimeoutSeconds 3600
Assert-CbPlainPath $work -IgnorePins
$renderer = "$work/Build/ClientResources/characterbridge-render.bundle"
Assert-CbUnity6Bundle $renderer
$prepare = @('--workspace',$work,'--sdk',$sdk,'--audit',$Audit,'--characters',$Characters,'--pilots',$PilotProjects,
             '--legacy',$LegacyRoles,'--current',$PilotRoles,'--renderer',$renderer)
& $Python -B -X utf8 -u "$PSScriptRoot/Prepare.py" @prepare *> "$work/Prepare.log"
if ($LASTEXITCODE) { throw "Role preparation failed. See $work/Prepare.log" }
$ids = (Get-Content -LiteralPath "$work/roster.json" -Raw | ConvertFrom-Json).items.id
if ($ids.Count -ne 20 -or 'Urara' -in $ids) { throw 'Role set changed' }
foreach ($file in 'RolePort.cs','RolePortBuild.cs','RolePortVerify.cs','RoleHostCatalog.cs') {
    $path = "$PSScriptRoot/Editor/$file"
    Assert-CbPlainPath $path -IgnorePins
    [IO.File]::Copy($path,"$work/Unity/Assets/Editor/$file",$false)
}
$filter = $env:CB_PORT_IDS
$previous = $env:CB_GAME
try {
    $env:CB_PORT_IDS = $null
    $env:CB_GAME = "$work/ServerStage"
    Invoke-CbUnity6 -Editor $Editor -Workspace $work -Step Import -Method RolePort.Build -Expected 'PORT BUILD OK' -TimeoutSeconds 3600
    & $Python -B -X utf8 "$PSScriptRoot/Verify.py" $work --select-pilots *> "$work/Pilots.log"
    if ($LASTEXITCODE) { throw "Pilot shader comparison failed. See $work/Pilots.log" }
    $expected = @('PORT VERIFY OK','PORT CONCURRENT HOSTS PASS 80') + @($ids | ForEach-Object { "PORT VERIFIED $_" })
    Invoke-CbUnity6 -Editor $Editor -Workspace $work -Step Verify -Method RolePort.Verify -Expected $expected -TimeoutSeconds 3600
    & $Python -B -X utf8 -u "$PSScriptRoot/Verify.py" $work *> "$work/Parity.log"
    if ($LASTEXITCODE) { throw "Serialized data comparison failed. See $work/Parity.log" }
    $grip = 'Tests/Equipment28/GripCheck.cs'
    $pin = @(Get-Content -LiteralPath "$sdk/SHA256SUMS.txt" | Where-Object { $_.EndsWith("  $grip") })
    if ($pin.Count -ne 1) { throw 'Missing SDK grip test checksum' }
    $dest = "$work/Unity/Assets/GripCheck.cs"
    [IO.File]::Copy("$sdk/$grip",$dest,$false)
    Assert-CbCoreInput $dest $pin[0].Substring(0,64) -IsolatedCopy
    Invoke-CbUnity6 -Editor $Editor -Workspace $work -Step Grip -Method CharacterBridge.GripCheck.Run -Expected 'GRIP PASS 20' -TimeoutSeconds 3600
} finally {
    $env:CB_PORT_IDS = $filter
    $env:CB_GAME = $previous
}
Write-Output $work

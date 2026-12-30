#requires -Version 7.0
<#
.SYNOPSIS
Build a synthetic PMX in a new SDK directory. No game install or profile edits.
.PARAMETER Destination
A short, unused absolute project directory outside SDK. Logs and output stay there.
.PARAMETER Registration
Also run the isolated registration and client discovery checks against local SPT 5.0 dependencies.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [string]$Editor=$env:CB_UNITY,
    [string]$Blender=$env:CB_BLENDER,
    [string]$GameDir=$env:CB_GAME,
    [switch]$Registration
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (![IO.Path]::IsPathFullyQualified($Destination) -or (Test-Path -LiteralPath $Destination)) {
    throw 'Destination must be a new absolute project directory.'
}
foreach ($exe in @($Editor, $Blender)) {
    if (!$exe -or !(Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Set CB_UNITY and CB_BLENDER.' }
}
$editorFile = Get-Item -LiteralPath $Editor
if ($editorFile.VersionInfo.ProductVersion -notmatch '^6000\.5\.7f1([ _]|$)') { throw 'Requires Unity 6000.5.7f1.' }
if ($Registration -and (!$GameDir -or !(Test-Path -LiteralPath "$GameDir/SPT_Runtime/SPTarkov.Server.Core.dll"))) {
    throw 'Set CB_GAME to a prepared SPT 5.0 installation for the optional offline test.'
}
$project = [IO.Path]::GetFullPath($Destination)
$sdk = Join-Path $project 'SDK'
$pmx = Join-Path $project 'Probe.pmx'
$id = 'Probe01'
& python -B -X utf8 "$PSScriptRoot/../tools/new_author_copy.py" $project
if ($LASTEXITCODE) { throw 'SDK copy failed.' }
& python -B -X utf8 "$PSScriptRoot/make_probe.py" $sdk $pmx
if ($LASTEXITCODE) { throw 'PMX fixture creation failed.' }
& "$sdk/Kit.ps1" -Step Scan -Role $id -Pmx $pmx -Blender $Blender
$scan = Get-Content -Raw -LiteralPath "$sdk/Inspection.json" | ConvertFrom-Json
$mapping = Get-Content -Raw -LiteralPath "$sdk/Mapping.json" | ConvertFrom-Json
if ($scan.semantics.errors.Count -or $mapping.id -cne $id -or
    @($mapping.bones.PSObject.Properties | Where-Object { $null -ne $_.Value }).Count -ne 52) {
    throw 'The 52 test joints must be mapped without error.'
}
$arguments = '-b --factory-startup --disable-autoexec --python-exit-code 2 --python "{0}/Author/prepare.py" -- "{1}" {2} --build' -f $sdk,$pmx,$id
$export = Start-Process -FilePath $Blender -WindowStyle Hidden -Wait -PassThru -ArgumentList $arguments -RedirectStandardOutput "$project/export.log" -RedirectStandardError "$project/export.err"
if ($export.ExitCode -or !(Select-String -LiteralPath "$project/export.log" -Pattern "^KIT PREP PASS $id " -Quiet)) {
    throw "Conversion failed. Inspect $project/export.log and export.err."
}
& python -B -X utf8 "$PSScriptRoot/check_private.py" $sdk $id --apply-fresh
if ($LASTEXITCODE) { throw 'Check generated includes.' }
& python -B -X utf8 "$PSScriptRoot/check_private.py" $sdk $id
if ($LASTEXITCODE) { throw 'Includes failed a second check.' }
. "$sdk/Tools/Unity6Checks.ps1"
$run = @{Editor=$editorFile.FullName; Workspace=$sdk}
Invoke-CbUnity6 @run -Step 'probe-build' -Method Starter.Build -Expected @('PF BUNDLES PASS',"KIT VALIDATION PASS $id")
$archive = "$sdk/Build/$id-Server.zip"
& "$sdk/Tools/TestRoleZip.ps1" -Archive $archive -Id $id
Invoke-CbUnity6 @run -Step 'probe-read' -Method Starter.Validate -Expected @("KIT VALIDATION PASS $id","KIT HOST PASS $id hands=$($id)_hands rest=True")
$archives = Join-Path $project 'Archives'
[void](New-Item -ItemType Directory -Path $archives)
Copy-Item -LiteralPath $archive -Destination "$archives/$id.zip"
$hash = (Get-FileHash -LiteralPath "$archives/$id.zip").Hash
"$hash  $id.zip" | Set-Content -LiteralPath "$archives/SHA256SUMS.txt" -Encoding utf8NoBOM
if ($Registration) {
    # The SDK checks have their own error handling and strictness.
    & {
        Set-StrictMode -Off
        & "$sdk/Tools/TestRegistration5.ps1" -GameDir $GameDir -Archives $archives -Roles @($id)
    }
}
Write-Output "PROBE PASS $id registration=$Registration output=$archives sha256=$hash"

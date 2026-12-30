#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Workspace,
    [Parameter(Mandatory)][string]$ClientResources,
    [string]$GameDir = $env:CB_GAME,
    [string]$Editor = $env:CB_UNITY,
    [string]$Python = 'python'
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
$exe = Get-Item -LiteralPath $Editor
if ($exe.Name -ne 'Unity.exe' -or $exe.VersionInfo.ProductVersion -notmatch '^6000\.5\.7f1([ _]|$)') {
    throw 'Use Unity 6000.5.7f1'
}
$ids = @(Get-Content "$PSScriptRoot/roles.json" -Raw | ConvertFrom-Json | ForEach-Object { $_.id })
if ($ids.Count -ne 20 -or ($ids | Sort-Object -Unique).Count -ne 20 -or
    ($ids -notmatch '^[A-Za-z][A-Za-z0-9]{1,29}$') -or 'Urara' -in $ids) { throw 'Invalid roster' }
if (Test-Path "$w/Unity/Temp/UnityLockfile") { throw 'Authoring workspace in use' }
$pack = Join-Path "$sdk/Build" ('RoleExport-' + [guid]::NewGuid().ToString('N').Substring(0,12))
$out = "$pack/Archives"
New-Item -ItemType Directory -Path $out | Out-Null
Write-Host "Export fixture $pack"

# Replicate the current exporter in an empty project. Ignore Library, author
# scripts and any unlisted assets in a populated source checkout.
function Copy-ExportFile([string]$Source, [string]$Target) {
    Assert-CbPlainPath $Source -IgnorePins
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Target))
    [IO.File]::Copy($Source,$Target,$false)
}
Assert-CbPlainPath "$sdk/SHA256SUMS.txt" -IgnorePins
foreach ($line in [IO.File]::ReadLines("$sdk/SHA256SUMS.txt")) {
    if ($line -cnotmatch '^[a-fA-F0-9]{64}  (.+)$') { throw 'Malformed SDK checksum entry' }
    $path = $Matches[1]
    if ($path -cnotmatch '^(Unity/(Assets|Packages|ProjectSettings|ShaderSources)/|Tools/RoleExtensions\.txt$|CharacterBridge-Licenses/)') { continue }
    if ($path -match '(^|/)\.\.?(/|$)|//|[ .](/|$)|[\\:]') { throw "Invalid SDK input $path" }
    $target = Join-Path "$pack/SDK" $path
    Copy-ExportFile "$sdk/$path" $target
    if ($path.StartsWith('Unity/')) {
        Assert-CbCoreInput $target $line.Substring(0,64) -IsolatedCopy
    } elseif ((Get-FileHash -LiteralPath $target).Hash -ne $line.Substring(0,64)) {
        throw "Input mismatch $path"
    }
}
& $Python -B -X utf8 "$PSScriptRoot/Verify.py" $w 2>&1 | Tee-Object "$pack/Parity.log" | Out-Host
if ($LASTEXITCODE) { throw 'Role validation failed' }

$extensions = Get-Content "$pack/SDK/Tools/RoleExtensions.txt"
$clientDir = (Resolve-Path -LiteralPath $ClientResources).Path
Assert-CbUnity6Bundle "$clientDir/characterbridge-render.bundle"
& "$sdk/Tools/BuildRoleExtensions.ps1" -GameDir $GameDir -ClientResources $clientDir -Id $ids | Out-Host
Copy-ExportFile "$sdk/../RolePacks/LICENSE.md" "$pack/RolePacks/LICENSE.md"
foreach ($id in $ids) {
    if ($id -cin $extensions) {
        $dll = "RolePacks/$id/bin/Release/net10.0/LocalRole.$id.dll"
        Copy-ExportFile "$sdk/../$dll" "$pack/$dll"
    }
    $stage = "$w/ServerStage/SPT_Runtime/user/mods/Volcano-$id"
    $proof = Get-Content -LiteralPath "$w/Proof/$id/parity.json" -Raw | ConvertFrom-Json
    $original = Get-Content -LiteralPath "$w/Raw/$id/sources.json" -Raw | ConvertFrom-Json
    $quality = Get-Content -LiteralPath "$w/Build/Validation/$id.json" -Raw | ConvertFrom-Json
    if ($proof.id -cne $id -or $quality.role -cne $id -or !$quality.passed -or $quality.error -or $original.id -cne $id) {
        throw "Missing proof $id"
    }
    foreach ($entry in $original.files.psobject.Properties) {
        $rel = $entry.Name
        if ($rel -match '(^[\\/])|(^|/)\.\.?(/|$)|//|[ .](/|$)|[\\:]|[\x00-\x1f]' -or
            $rel -cnotmatch '\.(json|bundle|txt|md)$') { throw "Invalid role path $id $rel" }
        $dst = "$pack/Roles/$id/$rel"
        Copy-ExportFile "$stage/$rel" $dst
        $sha = $entry.Value
        if ($rel.EndsWith('.bundle')) {
            Assert-CbUnity6Bundle $dst
            $key = if ($rel.StartsWith('bundles/characterbridge/actions/')) { 'actions' }
                   elseif ($rel.StartsWith('bundles/characterbridge/')) { 'avatar' }
                   else { [IO.Path]::GetFileNameWithoutExtension($rel) }
            $sha = $proof.files.$key.sha256
        }
        if ((Get-FileHash -LiteralPath $dst).Hash -ne $sha) { throw "Changed role data $id $rel" }
    }
}
$log = "$pack/Export.log"
Copy-ExportFile "$PSScriptRoot/Studio/RoleCardBaker.cs" "$pack/SDK/Unity/Assets/Editor/RoleCardBaker.cs"
Copy-ExportFile "$PSScriptRoot/Tests/CardCheck.cs" "$pack/SDK/Unity/Assets/Editor/CardCheck.cs"
$loader = 'Client/IL2CPP/PreviewCardTexture.cs'
$pin = @(Get-Content -LiteralPath "$sdk/SHA256SUMS.txt" | Where-Object { $_.EndsWith("  $loader") })
if ($pin.Count -ne 1) { throw 'Missing SDK sprite loader checksum' }
$mounted = "$pack/SDK/Unity/Assets/Editor/PreviewCardTexture.cs"
Copy-ExportFile "$sdk/$loader" $mounted
Assert-CbCoreInput $mounted $pin[0].Substring(0,64) -IsolatedCopy
$priorInput, $priorOutput, $priorIds = $env:CB_CARD_INPUT, $env:CB_CARD_OUTPUT, $env:CB_CARD_IDS
try {
    $env:CB_CARD_INPUT = "$w/ServerStage/SPT_Runtime/user/mods"
    $env:CB_CARD_OUTPUT = "$pack/Portraits"
    $env:CB_CARD_IDS = $ids -join ','
    $passes = @('CARD BATCH PASS 20') + @($ids | ForEach-Object { "CARD DECODE PASS $_" })
    Invoke-CbUnity6 -Workspace "$pack/SDK" -Editor $Editor -Step Cards -Method CardCheck.Bake -Expected $passes -TimeoutSeconds 1800
} finally {
    $env:CB_CARD_INPUT, $env:CB_CARD_OUTPUT, $env:CB_CARD_IDS = $priorInput, $priorOutput, $priorIds
}
$arguments = '-batchmode -quit -force-d3d11 -projectPath "{0}/SDK/Unity" -executeMethod PackExporter.PackageRoles -cbRoles "{0}/Roles" -cbIds {1} -cbOutput "{2}" -logFile "{3}"' -f $pack,($ids -join ','),$out,$log
$process = Start-Process -FilePath $Editor -ArgumentList $arguments -WindowStyle Hidden -PassThru
if (!$process.WaitForExit(3600000) -or $process.ExitCode) { throw "Unity export failed. See $log" }
& $Python -B -X utf8 -u "$PSScriptRoot/Cards.py" $pack
if ($LASTEXITCODE) { throw 'Cannot add verified role previews' }
& "$PSScriptRoot/Test-Catalog.ps1" -Export $pack -Editor $Editor
$hashes = foreach ($id in $ids) {
    if (!(Select-String -LiteralPath $log -Pattern "^ROLE PACKAGE PASS $id$" -CaseSensitive -Quiet)) {
        throw "Missing package result $id"
    }
    $zip = "$out/$id.zip"
    & "$sdk/Tools/TestRoleZip.ps1" -Archive $zip -Id $id | Out-Host
    (Get-FileHash -LiteralPath $zip).Hash + "  $id.zip"
}
$hashes | Set-Content -LiteralPath "$out/SHA256SUMS.txt" -Encoding utf8NoBOM
$fixture = $null
$previous = $env:ClientResources
try {
    $env:ClientResources = $clientDir
    & "$sdk/Tools/TestRegistration5.ps1" -GameDir $GameDir -Archives $out -Roles $ids -Result ([ref]$fixture) | Out-Host
} finally {
    $env:ClientResources = $previous
}
if (!$fixture) { throw 'Missing registration fixture' }
Set-Content "$pack/Registration.txt" $fixture -Encoding utf8NoBOM
Write-Output $pack

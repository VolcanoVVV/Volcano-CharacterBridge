#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$GameDir = $env:CB_GAME,
    [string]$ReferenceGameDir,
    [Parameter(Mandatory)][string]$Archives,
    [ref]$Result,
    [ValidatePattern('^[A-Za-z][A-Za-z0-9]{1,29}$')][string[]]$Roles = @('Perlica','Daniya')
)
$ErrorActionPreference = 'Stop'
$sdk = Split-Path -Parent $PSScriptRoot
$GameDir = (Resolve-Path -LiteralPath $GameDir).Path
$runtime = Join-Path $GameDir 'SPT_Runtime'
. "$PSScriptRoot/SptCompatibility.ps1"
if (!$ReferenceGameDir) { $ReferenceGameDir = $GameDir }
$ReferenceGameDir = (Resolve-Path -LiteralPath $ReferenceGameDir).Path
Assert-CbSptTestPair -GameDir $GameDir -ReferenceGameDir $ReferenceGameDir
. "$PSScriptRoot/WorkspaceCleanup.ps1"
Assert-CbPlainPath $sdk -IgnorePins
if (Test-Path -LiteralPath "$sdk/Build") { Assert-CbPlainPath "$sdk/Build" -IgnorePins }
$fixture = "$sdk/Build/Registration5-$([guid]::NewGuid().ToString('N'))"
$mod = "$fixture/SPT_Runtime/user/mods/CharacterBridge.Server"
New-Item -ItemType Directory -Path $fixture | Out-Null
New-Item -ItemType File -Path "$fixture/.cb-fixture" | Out-Null
New-Item -ItemType Directory -Path $mod | Out-Null
Write-Host "Isolated fixture $fixture"
# Registration can run without ClientResources or against a different SPT
# patch. Its ProjectReferences must never replace a built release candidate.
$harness = "$fixture/harness"
& dotnet build "$sdk/Tests/Registration/RegistrationTests.csproj" -c Release --nologo -v:q -warnaserror "-p:GameDir=$ReferenceGameDir" --artifacts-path $harness
if ($LASTEXITCODE) { throw 'Server or registration test build failed' }
Copy-Item -LiteralPath "$harness/bin/CharacterBridge.Server/release/CharacterBridge.Server.dll" -Destination $mod
. "$PSScriptRoot/RoleArchiveChecks.ps1"
$checks = @(Get-Content -LiteralPath "$Archives/SHA256SUMS.txt")
foreach ($id in $Roles) {
    $archive = (Resolve-Path -LiteralPath "$Archives/$id.zip").Path
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash
    Assert-CbRoleDigest -Lines $checks -Id $id -Digest $hash
    & "$PSScriptRoot/TestRoleZip.ps1" -Archive $archive -Id $id -DataOnly
    # Never import old BepInEx plugins or an executable from a data package.
    $prefix = "SPT_Runtime/user/mods/CharacterBridge.Server/Roles/$id/"
    $portrait = "BepInEx/plugins/CharacterBridge/Portraits/volcano_$($id.ToLowerInvariant())/"
    $zip = [IO.Compression.ZipFile]::OpenRead($archive)
    try {
        foreach ($entry in $zip.Entries) {
            if ($entry.FullName.StartsWith($prefix, [StringComparison]::Ordinal) -and $entry.Name -cmatch '\.(json|bundle)$') {
                $base = $prefix
            } elseif ($entry.FullName.StartsWith($portrait, [StringComparison]::Ordinal) -and
                      $entry.Name -cin 'cards.txt','head.png','top.png','bottom.png') {
                $base = $portrait
            } else { continue }
            $path = [IO.Path]::GetFullPath((Join-Path $fixture $entry.FullName))
            $limit = [IO.Path]::GetFullPath((Join-Path $fixture $base))
            if (!$path.StartsWith($limit, [StringComparison]::Ordinal)) { throw 'Invalid role path' }
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$path,$false)
        }
    } finally { $zip.Dispose() }
}
& dotnet "$harness/bin/RegistrationTests/release/RegistrationTests.dll" $runtime $fixture @Roles 2>&1 |
    Tee-Object -FilePath "$fixture/registration.log"
if ($LASTEXITCODE) { throw "Registration failed: $fixture" }
$client = "$sdk/Tests/IL2CPP"
& dotnet build "$client/ClientLifecycleTests.csproj" -c Release --nologo -v:q -warnaserror "-p:GameDir=$ReferenceGameDir" --artifacts-path $harness
if ($LASTEXITCODE) { throw 'Client discovery test build failed' }
& dotnet "$harness/bin/ClientLifecycleTests/release/ClientLifecycleTests.dll" $GameDir $fixture 2>&1 |
    Tee-Object -FilePath "$fixture/discovery.log"
if ($LASTEXITCODE) { throw "Client discovery failed: $fixture" }
if ($null -ne $Result) { $Result.Value = $fixture }

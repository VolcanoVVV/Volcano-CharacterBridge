#requires -Version 7.0
# Exercise the verified client update with the installed API and server.
# Everything the tests write belongs to an isolated fixture.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Release,
    [Parameter(Mandatory)][ValidatePattern('^[a-fA-F0-9]{64}$')][string]$ManifestSHA,
    [Parameter(Mandatory)][string]$GameDir
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$sdk = (Get-Item -LiteralPath "$PSScriptRoot/../../SDK").FullName
. "$sdk/Tools/WorkspaceCleanup.ps1"
. "$sdk/Tools/CBLicenses.ps1"
$game = (Get-Item -LiteralPath $GameDir).FullName
$source = (Get-Item -LiteralPath $Release).FullName
foreach ($dir in $game,$source,"$sdk/Build") { Assert-CbPlainPath $dir -IgnorePins }
if ((Get-Item -LiteralPath "$game/SPT_Runtime/SPTarkov.Server.Core.dll").VersionInfo.ProductVersion -notmatch '^5\.0\.0-RELEASE(\+|$)' -or
    !(Test-Path -LiteralPath "$game/EscapeFromTarkov.exe" -PathType Leaf)) { throw 'Expected SPT 5.0 game directory' }

function Get-LocalDigest([string]$Path) {
    Assert-CbPlainPath $Path -IgnorePins
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
}
function Get-CheckedChild([string]$Root,[string]$Key) {
    if ($Key -cmatch '(^|/)\.\.?(/|$)|//|[ .](/|$)|[\\:\x00-\x1f]' -or [IO.Path]::IsPathRooted($Key)) {
        throw "Invalid path $Key"
    }
    $p = [IO.Path]::GetFullPath([IO.Path]::Combine($Root,$Key))
    if (!$p.StartsWith($Root + '\',[StringComparison]::OrdinalIgnoreCase)) { throw "Escaping path $Key" }
    $ancestor = $p
    while (!(Test-Path -LiteralPath $ancestor)) { $ancestor = [IO.Path]::GetDirectoryName($ancestor) }
    Assert-CbPlainPath $ancestor -IgnorePins
    return $p
}
function Copy-CheckedFile([string]$From,[string]$To,[string]$Digest) {
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($To))
    [IO.File]::Copy($From,$To,$false)
    if ((Get-LocalDigest $To) -ne $Digest) { throw "Copy mismatch $To" }
}
function Read-LocalSums([string]$Name,[string]$SHA) {
    $path = Get-CheckedChild $source $Name
    if ((Get-LocalDigest $path) -ne $SHA) { throw "Manifest mismatch $Name" }
    $values = @{}
    foreach ($line in [IO.File]::ReadAllLines($path)) {
        if ($line -cnotmatch '^([a-fA-F0-9]{64})  (.+)$' -or $values.ContainsKey($Matches[2])) { throw "Bad manifest $Name" }
        $values.Add($Matches[2],$Matches[1])
    }
    return $values
}
function Invoke-OfflineCase([string]$Assembly,[string[]]$Arguments,[string]$Log) {
    & dotnet $Assembly @Arguments *> $Log
    if ($LASTEXITCODE) { throw "Check failed. See $Log" }
    Write-Host "PASS $([IO.Path]::GetFileName($Log))"
}

$hashes = Read-LocalSums 'SHA256SUMS.txt' $ManifestSHA
$payload = Read-LocalSums 'Installed.sha256' $hashes['Installed.sha256']
$archive = 'CB-Roles-5.0-20.zip'
$zipPath = Get-CheckedChild $source $archive
if ((Get-LocalDigest $zipPath) -ne $hashes[$archive]) { throw 'Wrong package' }
Assert-CbNoticeArchive $zipPath
$ids = @((Get-Content -LiteralPath "$PSScriptRoot/roles.json" -Raw | ConvertFrom-Json).id)
$extensions = @(Get-Content -LiteralPath "$sdk/Tools/RoleExtensions.txt")
if ($ids.Count -ne 20 -or ($ids -notmatch '^[a-zA-Z][a-zA-Z0-9]+$') -or ($ids | Sort-Object -Unique).Count -ne 20 -or
    $ids -contains 'Urara' -or $extensions.Count -ne 8 -or ($extensions | Where-Object { $_ -cnotin $ids })) {
    throw 'Invalid roster'
}
$server = 'SPT_Runtime/user/mods/CharacterBridge.Server'
$plugins = 'BepInEx/plugins/CharacterBridge/Roles'
$core = @("$server/CharacterBridge.Server.dll",'BepInEx/plugins/CharacterBridge/CharacterBridge.dll',
          'BepInEx/plugins/CharacterBridge/CharacterBridge.API.dll')
$coreHash = @{}
foreach ($key in $core) { $coreHash[$key] = Get-LocalDigest (Get-CheckedChild $game $key) }
$runId = [guid]::NewGuid().ToString('N').Substring(0,12)
$work = Join-Path "$sdk/Build" "RoleCheck-$runId"
if (Test-Path -LiteralPath $work) { throw "Existing check $work" }
[void][IO.Directory]::CreateDirectory($work)
[IO.File]::WriteAllText("$work/.cb-fixture",'')
Write-Host "Fixture $work"
$notices = Get-CbNoticeFiles
$allowed = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($id in $ids) {
    $stem = $id.ToLowerInvariant()
    $prefix = "$server/Roles/$id"
    foreach ($relative in 'CharacterBridge.Server.json','bundles.json',"db/CustomClothing/$stem.json",
        "db/CustomHeads/$stem.json","bundles/characterbridge/$stem.bundle") {
        [void]$allowed.Add("$prefix/$relative")
    }
    foreach ($part in 'head','top','bottom','hands') { [void]$allowed.Add("$prefix/bundles/volcano_$stem/$part.bundle") }
    foreach ($name in 'head.png','top.png','bottom.png','cards.txt') {
        [void]$allowed.Add("BepInEx/plugins/CharacterBridge/Portraits/volcano_$stem/$name")
    }
    if ($id -ceq 'Perlica') { [void]$allowed.Add("$prefix/bundles/characterbridge/actions/perlica.bundle") }
    foreach ($note in 'ReadMe.txt','Model-ReadMe.txt') {
        if ($payload.ContainsKey("$prefix/$note")) { [void]$allowed.Add("$prefix/$note") }
    }
    if ($id -cin $extensions) {
        [void]$allowed.Add("$plugins/$id/LICENSE.md")
        [void]$allowed.Add("$plugins/$id/LocalRole.$id.dll")
    }
}
foreach ($name in $notices.Keys) { [void]$allowed.Add("CharacterBridge-Licenses/$name") }
if (!$allowed.SetEquals([string[]]$payload.Keys)) { throw 'Archive has unexpected or missing paths' }
$zip = [IO.Compression.ZipFile]::OpenRead($zipPath)
try {
    foreach ($entry in $zip.Entries) {
        $key = $entry.FullName
        if (!$allowed.Remove($key)) { throw "Unexpected entry $key" }
        $dest = Get-CheckedChild $work $key
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$dest,$false)
        if ((Get-LocalDigest $dest) -ne $payload[$key]) { throw "Unverified entry $key" }
    }
    if ($allowed.Count) { throw 'Incomplete archive' }
} finally { $zip.Dispose() }

# Only the updated client is needed here. Preserve the installed API and
# server and use those exact binaries to validate the combination.
$update = 'CB-Client-5.0-Preview.zip'
$clientZip = Get-CheckedChild $source $update
if ((Get-LocalDigest $clientZip) -ne $hashes[$update]) { throw 'Wrong client update' }
Assert-CbNoticeArchive $clientZip
$zip = [IO.Compression.ZipFile]::OpenRead($clientZip)
try {
    $wanted = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($name in $notices.Keys) { [void]$wanted.Add("CharacterBridge-Licenses/$name") }
    foreach ($key in $core[1],$core[2]) { [void]$wanted.Add($key) }
    foreach ($entry in $zip.Entries) {
        if (!$wanted.Remove($entry.FullName)) { throw "Unrecognized client payload $($entry.FullName)" }
        if ($entry.FullName -cne $core[1] -and $entry.FullName -cne $core[2]) { continue }
        $trusted = Get-LocalDigest "$sdk/Tests/IL2CPP/bin/Release/net10.0/$($entry.Name)"
        $stream = $entry.Open()
        try { $actual = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash } finally { $stream.Dispose() }
        if ($actual -ne $trusted) { throw "Unexpected client build $($entry.Name)" }
        if ($entry.FullName -ceq $core[1]) {
            $target = Get-CheckedChild $work $core[1]
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$target,$false)
            $payload.Add($core[1],$trusted)
        }
    }
    if ($wanted.Count) { throw 'Incomplete client update' }
} finally { $zip.Dispose() }

# Only run role DLLs produced by this repository's trusted current build.
$testDir = "$work/SDK/Tests/IL2CPP/bin/Release/net10.0"
foreach ($key in $core) {
    $dest = if ($key.StartsWith('SPT_Runtime/')) { "$work/$key" } else { "$testDir/$([IO.Path]::GetFileName($key))" }
    if ($key -ceq $core[1]) { Copy-CheckedFile "$work/$key" $dest $payload[$key] }
    else { Copy-CheckedFile "$game/$key" $dest $coreHash[$key] }
}
foreach ($suffix in '.dll','.runtimeconfig.json','.deps.json') {
    $name = 'ClientLifecycleTests' + $suffix
    $from = "$sdk/Tests/IL2CPP/bin/Release/net10.0/$name"
    Copy-CheckedFile $from "$testDir/$name" (Get-LocalDigest $from)
}
$extensionFile = "$sdk/Tools/RoleExtensions.txt"
Copy-CheckedFile $extensionFile "$work/SDK/Tools/RoleExtensions.txt" (Get-LocalDigest $extensionFile)
foreach ($id in $extensions) {
    $dll = "LocalRole.$id.dll"
    $rel = "RolePacks/$id/bin/Release/net10.0/$dll"
    Copy-CheckedFile "$work/$plugins/$id/$dll" "$work/$rel" (Get-LocalDigest "$sdk/../$rel")
}
$argsServer = @("$game/SPT_Runtime",$work) + $ids
Invoke-OfflineCase "$sdk/Tests/Registration/bin/Release/net10.0/RegistrationTests.dll" $argsServer "$work/registration.log"
Invoke-OfflineCase "$testDir/ClientLifecycleTests.dll" @($game,$work) "$work/discovery.log"
if (!(Select-String -LiteralPath "$work/discovery.log" -Pattern '^PASS preview cards 20 roles 60 sprites$' -Quiet)) {
    throw 'Unverified outfit thumbnails'
}
Invoke-OfflineCase "$testDir/ClientLifecycleTests.dll" @($game,'--local-roles') "$work/extensions.log"

$pending = [Collections.Generic.List[string]]::new()
$prior = @{}
foreach ($key in ($payload.Keys | Sort-Object)) {
    $target = Get-CheckedChild $game $key
    if ((Get-LocalDigest "$work/$key") -ne $payload[$key]) { throw "Modified test input $key" }
    if (Test-Path -LiteralPath $target) {
        $prior[$key] = Get-LocalDigest $target
        if ($prior[$key] -eq $payload[$key]) { continue }
        if ($key.StartsWith('CharacterBridge-Licenses/')) { throw "Conflicting notice $key" }
    }
    $pending.Add($key)
}
$plan = [ordered]@{ target=$game; archive=$hashes[$archive]; update=$hashes[$update]; core=$coreHash; prior=$prior; changed=$pending.ToArray(); files=$payload }
$plan | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$work/Plan.json"
Write-Host "Verified $($payload.Count) files. Unchanged $($payload.Count-$pending.Count), new $($payload.Count-$prior.Count), replaced $($prior.Count+$pending.Count-$payload.Count)."
Write-Output $work

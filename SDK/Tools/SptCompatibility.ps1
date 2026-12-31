#requires -Version 7.0
# Client file metadata uses SemVer. The official server additionally labels stable
# products "-RELEASE". Never pass that product label to SemVer as a prerelease.
function Get-CbSptRelease {
    param(
        [Parameter(Mandatory)][string]$ProductVersion,
        [switch]$Server
    )
    $label = if ($Server) { '-RELEASE' } else { '' }
    $pattern = '\A(5\.0\.(?:0|[1-9][0-9]*))' + $label + '(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?\z'
    if ($ProductVersion -cnotmatch $pattern) {
        throw "Expected a stable SPT 5.0.x$label product, found '$ProductVersion'"
    }
    return $Matches[1]
}

function Get-CbSptInstallation {
    param(
        [Parameter(Mandatory)][string]$GameDir,
        [switch]$Client,
        [switch]$Server
    )
    if (!$Client -and !$Server) { throw 'Select the client, server or both.' }
    $files = @()
    if ($Client) {
        foreach ($module in 'Custom','Common','Reflection') {
            $files += "BepInEx/plugins/sptushonka/SPTushonka.$module.dll"
        }
    }
    if ($Server) {
        foreach ($module in 'Server.Core','Common','DI') {
            $files += "SPT_Runtime/SPTarkov.$module.dll"
        }
    }
    $release = $null
    foreach ($relative in $files) {
        $file = Get-Item -LiteralPath (Join-Path $GameDir $relative) -ErrorAction Stop
        $version = Get-CbSptRelease -ProductVersion $file.VersionInfo.ProductVersion -Server:($relative.StartsWith('SPT_Runtime/'))
        $identity = [Reflection.AssemblyName]::GetAssemblyName($file.FullName)
        if ($identity.Name -cne $file.BaseName -or $identity.Version.ToString(3) -cne $version) {
            throw "SPT metadata mismatch at $relative ($identity vs $version)"
        }
        if ($release -and $version -cne $release) {
            throw "Mixed SPT releases ($release vs $version at $relative). Use matching components in one root."
        }
        $release = $version
    }
    return $release
}

# Compile against the oldest supported patch, but run against the selected installation.
# A later assembly reference cannot safely bind to an earlier version on .NET.
function Assert-CbSptTestPair {
    param([string]$GameDir, [string]$ReferenceGameDir)
    $target = Get-CbSptInstallation -GameDir $GameDir -Client -Server
    $source = Get-CbSptInstallation -GameDir $ReferenceGameDir -Client -Server
    if ([version]$source -gt [version]$target) {
        throw "Cannot test newer references ($source) on an older SPT runtime ($target)"
    }
    Write-Host "SPT reference release $source | test runtime $target"
}

function Assert-CbSptPlayer {
    param([Parameter(Mandatory)][string]$GameDir)
    $required = [ordered]@{
        'EscapeFromTarkov.exe' = '^1\.3\.5\.48982$'
        'UnityPlayer.dll' = '^6000\.5\.7f1(?: |$)'
        'BepInEx/core/BepInEx.Core.dll' = '^6\.'
        'BepInEx/core/BepInEx.Unity.IL2CPP.dll' = '^6\.'
    }
    foreach ($name in $required.Keys) {
        $item = Get-Item -LiteralPath (Join-Path $GameDir $name) -ErrorAction Stop
        $actual = if ($name -eq 'EscapeFromTarkov.exe') { $item.VersionInfo.FileVersion } else { $item.VersionInfo.ProductVersion }
        if ($actual -notmatch $required[$name]) { throw "Unsupported SPT 5.0.x player input: $name ($actual)" }
    }
    if (!(Test-Path -LiteralPath "$GameDir/BepInEx/interop/Assembly-CSharp.dll" -PathType Leaf)) {
        throw 'Missing IL2CPP interop. Launch this SPT build once to generate its references.'
    }
}

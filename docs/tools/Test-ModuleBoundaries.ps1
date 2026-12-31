#requires -Version 7.2
# Run AFTER Build.ps1 -WithDance -WithRoles in the same clean checkout.
# No Assembly.Load, game launch, restore or rebuild. Paths in JSON are repository-relative.
[CmdletBinding()]
param([string]$GameDir = $env:CB_GAME, [switch]$Json)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath "$PSScriptRoot/../..").Path
if (!$GameDir) { throw 'Set CB_GAME or pass -GameDir for the same SPT root used to build.' }
$game = (Resolve-Path -LiteralPath $GameDir).Path

function Get-RelativeFile([string]$Path) {
    $relative = [IO.Path]::GetRelativePath($root, (Resolve-Path -LiteralPath $Path).Path).Replace('\','/')
    if ($relative.StartsWith('../') -or [IO.Path]::IsPathRooted($relative)) {
        throw "Source or output outside checkout: $Path"
    }
    return $relative
}

function Test-SymbolPaths([string]$File, [string]$Name) {
    $pdb = [IO.Path]::ChangeExtension($File, '.pdb')
    $stream = [IO.File]::OpenRead($pdb)
    try {
        $provider = [System.Reflection.Metadata.MetadataReaderProvider]::FromPortablePdbStream($stream)
        try {
            $metadata = $provider.GetMetadataReader()
            foreach ($handle in $metadata.Documents) {
                $doc = $metadata.GetString($metadata.GetDocument($handle).Name).Replace('\','/')
                if (!$doc.StartsWith('/_/Bridge/',[StringComparison]::Ordinal) -and
                    !($Name.StartsWith('LocalRole.') -and $doc.StartsWith("/_/Roles/$Name/",[StringComparison]::Ordinal))) {
                    throw "$Name has an unmapped source path in its PDB: $([IO.Path]::GetFileName($doc))"
                }
            }
            return $metadata.Documents.Count
        } finally { $provider.Dispose() }
    } finally { $stream.Dispose() }
}

function Read-AssemblyInfo([string]$File) {
    $fileStream = [IO.File]::OpenRead($File)
    try {
        $pe = [System.Reflection.PortableExecutable.PEReader]::new($fileStream)
        try {
            $md = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
            $def = $md.GetAssemblyDefinition()
            [pscustomobject]@{
                Name = $md.GetString($def.Name)
                Version = $def.Version.ToString()
                References = @($md.AssemblyReferences | ForEach-Object {
                    $md.GetString($md.GetAssemblyReference($_).Name)
                } | Sort-Object)
                Resources = @($md.ManifestResources | ForEach-Object {
                    $md.GetString($md.GetManifestResource($_).Name)
                } | Sort-Object)
            }
        } finally { $pe.Dispose() }
    } finally { $fileStream.Dispose() }
}

$projects = [ordered]@{
    'CharacterBridge.API' = 'SDK/API/CharacterBridge.API.csproj'
    'CharacterBridge' = 'SDK/Client/CharacterBridge.csproj'
    'CharacterBridge.Server' = 'SDK/SharedServer/CharacterBridge.Server.csproj'
    'CharacterBridge.Dance' = 'SDK/Dance/CharacterBridge.Dance.csproj'
}
$runtime = 'SDK/Unity/Assets/Runtime/'
$shared = $runtime + 'MotionMath.cs'
$owners = @{}
$dance = @()
$roles = @(Get-Content -LiteralPath "$root/SDK/Tools/RoleExtensions.txt" | Where-Object { $_.Trim() })
if (!$roles.Count) { throw 'No role extensions registered' }
foreach ($id in $roles) {
    if ($id -cnotmatch '^[A-Za-z][A-Za-z0-9]{1,29}$' -or $projects.Contains("LocalRole.$id")) {
        throw "Invalid or duplicate role: $id"
    }
    $projects.Add("LocalRole.$id", "RolePacks/$id/Role.csproj")
}
$discovered = @(Get-ChildItem -Path "$root/RolePacks/*/Role.csproj" -File | ForEach-Object { $_.Directory.Name })
if (Compare-Object $roles $discovered -CaseSensitive) { throw 'Role.csproj and RoleExtensions.txt disagree' }

function Assert-SameSet([string]$Label, [string[]]$Expected, [string[]]$Actual) {
    $delta = @(Compare-Object -ReferenceObject $Expected -DifferenceObject $Actual -CaseSensitive)
    if ($delta.Count) { throw "$Label expected [$($Expected -join ', ')] got [$($Actual -join ', ')]" }
}

# The IDE view is not a second project registry. A role must be present in
# the extension list, on disk and in the correct side of the solution.
[xml]$solution = Get-Content -LiteralPath "$root/CharacterBridge.slnx" -Raw
$view = @($solution.SelectNodes('//Project') | ForEach-Object {
    "$($_.ParentNode.GetAttribute('Name'))|$($_.GetAttribute('Path'))"
})
$expectedView = foreach ($name in $projects.Keys) {
    $folder = if ($name -ceq 'CharacterBridge.Server') { '/Server/' }
              elseif ($name.StartsWith('LocalRole.')) { "/Client/Roles/$($name.Substring(10))/" }
              else { '/Client/' }
    "$folder|$($projects[$name])"
}
Assert-SameSet 'IDE project folders' $expectedView $view

function Test-AssemblyEdge([string]$Name, [string]$Dependency, [bool]$ApiOnly) {
    if ($Dependency -match '^(?:netstandard|mscorlib|System(?:\..+)?|Microsoft\.CSharp)$') { return }
    if ($Name -eq 'CharacterBridge.API') { throw "$Name cannot reference $Dependency" }
    if ($ApiOnly -and $Dependency -cnotin @('CharacterBridge.API','BepInEx.Core','BepInEx.Unity.IL2CPP')) {
        throw "$Name is API-only and cannot reference $Dependency"
    }
    if ($Name -eq 'CharacterBridge.Server') {
        if ($Dependency -notmatch '^(?:SPTarkov\.(?:Common|DI|Server\.Core)|SemanticVersioning)$') {
            throw "$Name cannot reference $Dependency"
        }
        return
    }
    if ($Dependency -match '^(?:SPTarkov\.|Fika|Freecam|WTT[.-]|(?:SPT[.-])?(?:LiveGearPreview|MenuOverhaul))') {
        throw "$Name must not depend on $Dependency"
    }
}

$result = foreach ($name in $projects.Keys) {
    $path = $projects[$name]
    $directory = $path.Substring(0, $path.LastIndexOf('/') + 1)
    $ms = & dotnet msbuild "$root/$path" -nologo -p:Configuration=Release "-p:GameDir=$game" `
        '-getProperty:TargetPath,AssemblyName,DanceRuntime,DebugType,ApiOnly' '-getItem:Compile,ProjectReference,Reference' | Out-String
    if ($LASTEXITCODE) { throw "msbuild evaluation failed for $path $ms" }
    $p = $ms | ConvertFrom-Json
    $projectRefs = @($p.Items.ProjectReference | ForEach-Object { Get-RelativeFile $_.FullPath })
    $expected = @(switch ($name) {
        'CharacterBridge.API' { break }
        'CharacterBridge.Server' { break }
        'CharacterBridge' { 'CharacterBridge.API' }
        default {
            if ($name -like 'LocalRole.*' -and $p.Properties.ApiOnly -eq 'true') { 'CharacterBridge.API' }
            else { 'CharacterBridge' }
        }
    })
    $expectedProjects = @($expected | ForEach-Object { $projects[$_] })
    Assert-SameSet "$name ProjectReference" $expectedProjects $projectRefs
    foreach ($reference in $p.Items.Reference) {
        $refName = ($reference.Identity -split ',')[0] -replace '^.*[\\/]','' -replace '\.dll$',''
        if ($refName -match '^(?:CharacterBridge|LocalRole)(?:\.|$)') { throw "$name should use ProjectReference for $refName" }
        Test-AssemblyEdge $name $refName ($p.Properties.ApiOnly -eq 'true')
    }
    if ($name -eq 'CharacterBridge' -or $name -eq 'CharacterBridge.Dance') {
        $files = @($p.Properties.DanceRuntime.Split(';',[StringSplitOptions]::RemoveEmptyEntries) | ForEach-Object {
            Get-RelativeFile "$root/$directory$_"
        })
        if (!$files.Count) { throw 'Empty DanceRuntime list' }
        if ($name -eq 'CharacterBridge') { $dance = $files }
        else { Assert-SameSet 'DanceRuntime imports' $dance $files }
    }
    $sources = @($p.Items.Compile | ForEach-Object { Get-RelativeFile $_.FullPath } | Sort-Object)
    if (!$sources.Count) { throw "No sources in $path" }
    foreach ($file in $sources) {
        $local = $file.StartsWith($directory,[StringComparison]::Ordinal)
        $runtimeFile = $file.StartsWith($runtime,[StringComparison]::Ordinal)
        $allowed = $local -and $file -notmatch '/(?:obj|bin|Tests)/'
        if ($name -eq 'CharacterBridge' -and $runtimeFile) { $allowed = $file -notin $dance }
        if ($name -eq 'CharacterBridge.Dance' -and $runtimeFile) { $allowed = $file -cin $dance }
        if ($name -eq 'LocalRole.Daniya' -and $file -ceq $shared) { $allowed = $true }
        if (!$allowed) { throw "Unexpected source in $name : $file" }
        if ($owners.ContainsKey($file)) {
            if ($file -cne $shared -or $name -ne 'LocalRole.Daniya' -or $owners[$file] -ne 'CharacterBridge') {
                throw "Shared compilation by $($owners[$file]) and $name : $file"
            }
            $owners[$file] += " + $name"
        } else { $owners[$file] = $name }
    }
    if ($name -eq 'CharacterBridge.Dance') {
        Assert-SameSet 'Dance runtime ownership' $dance @($sources | Where-Object { $_.StartsWith($runtime) })
    }
    $binary = Get-RelativeFile $p.Properties.TargetPath
    if (!$binary.StartsWith($directory + 'bin/Release/')) { throw "Unexpected output: $binary" }
    $info = Read-AssemblyInfo $p.Properties.TargetPath
    $symbols = if ($p.Properties.DebugType -eq 'portable') { Test-SymbolPaths $p.Properties.TargetPath $name }
               elseif ($p.Properties.DebugType -eq 'none') { 0 }
               else { throw "Review symbol path checks for $name ($($p.Properties.DebugType))" }
    if ($p.Properties.AssemblyName -cne $name -or $info.Name -cne $name) { throw "Assembly name mismatch in $path" }
    foreach ($ref in $info.References) { Test-AssemblyEdge $name $ref ($p.Properties.ApiOnly -eq 'true') }
    $internal = @($info.References | Where-Object { $_ -match '^(?:CharacterBridge|LocalRole)(?:\.|$)' })
    Assert-SameSet "$name AssemblyRef" $expected $internal
    [pscustomobject]@{
        Assembly = $name
        Version = $info.Version
        Project = $path
        ProjectReferences = $projectRefs
        Compiled = $sources.Count
        Sources = $sources
        Binary = $binary
        SymbolDocuments = $symbols
        AssemblyReferences = $info.References
        InternalReferences = $internal
        Embedded = $info.Resources
    }
}
$excluded = @(Get-ChildItem -Path "$root/SDK/Client/*.cs" -File | ForEach-Object {
    $file = Get-RelativeFile $_.FullName
    if (!$owners.ContainsKey($file)) { $file }
} | Sort-Object)
$duplicates = @($owners.Keys | Where-Object { $owners[$_].Contains(' + ') })
if ($Json) {
    [pscustomobject]@{ Modules = $result; SharedSources = $duplicates; DanceRuntime = $dance; ExcludedClientRoot = $excluded } | ConvertTo-Json -Depth 5
} else {
    $result | Format-Table Assembly, Version, Compiled, @{n='Internal';e={$_.InternalReferences -join ', '}}
    "PASS assemblies=$($result.Count) uniqueSources=$($owners.Count) dance=$($dance.Count) excludedClientRoot=$($excluded.Count)"
    foreach ($file in $duplicates) { "$file -> $($owners[$file])" }
}

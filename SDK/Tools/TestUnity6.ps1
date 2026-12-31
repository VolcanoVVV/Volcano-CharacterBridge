#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$Editor = $env:CB_UNITY,
    [switch]$VerifyInputs,
    [string]$RecipeEditor,
    [ValidatePattern('^[A-Za-z][A-Za-z0-9]{1,29}$')][string]$RecipeModule,
    [switch]$PassThru,
    [switch]$BuildBundles,
    [switch]$WithDance,
    [ValidateRange(60,3600)][int]$TimeoutSeconds = 900
)
$ErrorActionPreference = 'Stop'
if ($WithDance -and !$BuildBundles) { throw '-WithDance requires -BuildBundles.' }
if ($RecipeModule -and $RecipeEditor) { throw 'Select a recipe folder or one module only.' }
if (($RecipeEditor -or $RecipeModule) -and $BuildBundles) { throw 'Recipe script checks are compile-only.' }
if (!$Editor) { throw 'Set CB_UNITY or pass -Editor.' }
$exe = Get-Item -LiteralPath $Editor
if ($exe.Name -ne 'Unity.exe' -or $exe.VersionInfo.ProductVersion -notmatch '^6000\.5\.7f1([ _]|$)') {
    throw "Requires Unity 6000.5.7f1, got $($exe.VersionInfo.ProductVersion)"
}
$sdk = Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot/WorkspaceCleanup.ps1"
. "$PSScriptRoot/Unity6Checks.ps1"
Assert-CbPlainPath $sdk -IgnorePins
if (Test-Path -LiteralPath "$sdk/Build") { Assert-CbPlainPath "$sdk/Build" -IgnorePins }
# Keep space for Unity's package cache paths, including inside a clean checkout.
$work = Join-Path $sdk "Build/Unity6-$([guid]::NewGuid().ToString('N').Substring(0,12))"
New-Item -ItemType Directory -Path $work | Out-Null
Write-Host "Unity check directory $work"

Initialize-CbUnity6Project -Sdk $sdk -Work $work -VerifyInputs:$VerifyInputs -BuildBundles:$BuildBundles
$project = Join-Path $work 'Unity'
if ($RecipeEditor) {
    # Compile one local recipe at a time. Never import project settings, DLLs,
    # build targets, models or old runtime modules from the source project.
    Assert-CbPlainPath $RecipeEditor -IgnorePins
    $folder = Get-Item -LiteralPath $RecipeEditor
    if (!$folder.PSIsContainer -or $folder.Name -cne 'Editor' -or $folder.Parent.Parent.Name -cne 'Recipes' -or
        $folder.Parent.Name -cnotmatch '^[A-Za-z][A-Za-z0-9]{1,29}$') {
        throw 'Expected a local Recipes/<role>/Editor directory.'
    }
    $role = $folder.Parent.Name
} elseif ($RecipeModule) {
    $role = $RecipeModule
}
if ($RecipeEditor -or $RecipeModule) {
    $module = Join-Path (Split-Path $sdk -Parent) "RolePacks/$role"
    Assert-CbPlainPath $module -IgnorePins
    $dest = Join-Path $project "Assets/Recipes/$role/Editor"
    [void][IO.Directory]::CreateDirectory($dest)
    $roots = @($module)
    if ($RecipeEditor) { $roots += $folder.FullName }
    $receipt = foreach ($sourceRoot in $roots) {
        $isModule = $sourceRoot -eq $module
        if (!$isModule -and (Get-ChildItem -LiteralPath $sourceRoot -Directory -Force)) {
            throw 'Nested recipe scripts require a separate review.'
        }
        $scripts = @(Get-ChildItem -LiteralPath $sourceRoot -File -Filter '*.cs')
        if (!$scripts.Count) { throw "No C# sources in $sourceRoot" }
        foreach ($script in $scripts) {
            Assert-CbPlainPath $script.FullName -IgnorePins
            $target = Join-Path $dest $script.Name
            if (!$isModule -and (Test-Path -LiteralPath $target)) {
                Write-Host "Using RolePacks/$role/$($script.Name) instead of the recipe copy"
                continue
            }
            [IO.File]::Copy($script.FullName, $target, $false)
            "$((Get-FileHash -LiteralPath $target).Hash)  $($script.Name)"
        }
    }
    $receipt | Sort-Object | Set-Content -LiteralPath "$work/role-sources.sha256" -Encoding utf8
    Write-Host "Checking $role with $($receipt.Count) additional scripts"
}
# Compile the same isolated inputs as the subsequent Unity batch run.
& dotnet build "$sdk/Tests/UnityApi/Editor.csproj" --nologo -c Release -v:q "-p:UnityEditorPath=$($exe.FullName)" "-p:ProjectRoot=$project" "-p:ApiOutputRoot=$work/" > "$work/managed.log"
if ($LASTEXITCODE) { throw "Unity 6 managed API check failed. See $work/managed.log" }
Write-Host "Unity 6 managed API check passed. See $work/managed.log"
if (!$BuildBundles) {
    if ($PassThru) { $work }
    return
}

$method = if ($WithDance) { 'Build' } else { 'BuildCore' }
$expected = if ($WithDance) { 'eight' } else { 'six' }
Invoke-CbUnity6 -Editor $exe.FullName -Workspace $work -Step editor -Method "CharacterBridge.EditorTools.ClientResources.$method" -Expected "Verified $expected CharacterBridge client bundles." -TimeoutSeconds $TimeoutSeconds
$names = @('gear','edge','eyes','lens','scene','render')
if ($WithDance) { $names += 'library','preview' }
$hashes = foreach ($name in $names) {
    $file = Get-Item -LiteralPath "$work/Build/ClientResources/characterbridge-$name.bundle"
    Assert-CbUnity6Bundle $file.FullName
    "$((Get-FileHash -LiteralPath $file.FullName).Hash)  $($file.Name)"
}
$hashes | Set-Content -LiteralPath "$work/Build/ClientResources/SHA256SUMS.txt" -Encoding utf8
if ($VerifyInputs) {
    Get-Content -LiteralPath "$sdk/SHA256SUMS.txt" | Where-Object { $_ -cmatch '  Unity/(Assets|Packages|ProjectSettings|ShaderSources)/' } |
        Set-Content -LiteralPath "$work/Build/ClientResources/UnityInputs.sha256" -Encoding utf8
}
Write-Host "Unity 6 PASS $expected bundles. The isolated output is not deployed."
if ($PassThru) { $work }

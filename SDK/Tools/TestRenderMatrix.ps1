#requires -Version 7.0
# Pinned Unity editor runtime sources, not an invocation of a game or a historical plugin.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][Alias('旧版套件')][string]$Baseline,
    [Alias('编辑器')][string]$Editor=$env:CB_UNITY,
    [ValidateRange(60,3600)][int]$TimeoutSeconds=900
)
$ErrorActionPreference='Stop'
$sdk=Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot/WorkspaceCleanup.ps1"
. "$PSScriptRoot/Unity6Checks.ps1"
Assert-CbPlainPath $sdk -IgnorePins
Assert-CbPlainPath $Baseline -IgnorePins
$Baseline=(Resolve-Path -LiteralPath $Baseline).Path
$exe=Get-Item -LiteralPath $Editor
if ($exe.Name -ne 'Unity.exe' -or $exe.VersionInfo.ProductVersion -notmatch '^6000\.5\.7f1([ _]|$)') { throw 'Expected Unity 6000.5.7f1' }
$pin='0BDC7FBD71A1172F85C69FEA3759F2A0740A7FAB92BD70F962DDC8C5DBAC3BB4'
Assert-CbPlainPath "$Baseline/SHA256SUMS.txt" -IgnorePins
if ((Get-FileHash -LiteralPath "$Baseline/SHA256SUMS.txt").Hash -ne $pin) { throw 'Expected the frozen 3.2 manifest' }
function Get-InputTable([string]$From) {
    Assert-CbPlainPath "$From/SHA256SUMS.txt" -IgnorePins
    $map=[Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach($line in [IO.File]::ReadLines("$From/SHA256SUMS.txt")){
        if ($line -cnotmatch '^([a-fA-F0-9]{64})  (.+)$') { throw 'Invalid input digest' }
        $key=$Matches[2]
        if ($key -match '(^|/)\.\.?(/|$)|//|[ .](/|$)|[\\:]|^/') { throw "Invalid input path $key" }
        $map.Add($key,$Matches[1])
    }
    return $map
}
function Copy-Verified([string]$From,$Table,[string]$Item,[string]$Target){
    if (!$Table.ContainsKey($Item)) { throw "Unregistered input $Item" }
    $path="$From/$Item"
    Assert-CbPlainPath $path -IgnorePins
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Target))
    [IO.File]::Copy($path,$Target,$false)
    Assert-CbCoreInput $Target $Table[$Item] -IsolatedCopy
}
function Assert-Same([string]$Left,[string]$Right) {
    if ((Get-FileHash -LiteralPath $Left).Hash -ne (Get-FileHash -LiteralPath $Right).Hash) {
        throw "Image mismatch $Left $Right"
    }
}
if (Test-Path -LiteralPath "$sdk/Build") { Assert-CbPlainPath "$sdk/Build" -IgnorePins }
$work=Join-Path $sdk ('Build/Matrix-'+[guid]::NewGuid().ToString('N').Substring(0,12))
[void](New-Item -Path $work -ItemType Directory)
Write-Host "Render matrix $work"
$now=Get-InputTable $sdk
$then=Get-InputTable $Baseline
$names='CB_SWATCHES','CB_OLD_SAMPLES','CB_NEW_SAMPLES','CB_TEST32','CB_GAME'
$before=@{}
foreach($name in $names){$before[$name]=[Environment]::GetEnvironmentVariable($name)}
try {
    $env:CB_SWATCHES='1'
    $env:CB_GAME=$null
    $env:CB_TEST32='Views'
    $env:CB_OLD_SAMPLES="$work/Previous/Build/Swatches"
    $env:CB_NEW_SAMPLES="$work/Current/Build/Swatches"
    foreach($side in 'Previous','Current'){
        $trial="$work/$side"
        $inputs=$now;$source=$sdk
        if ($side -eq 'Previous') { $inputs=$then;$source=$Baseline }
        foreach($path in $inputs.Keys){
            if ($path -cmatch '^Unity/(Assets|Packages|ProjectSettings|ShaderSources)/'){
                Copy-Verified $source $inputs $path "$trial/$path"
            }
        }
        $assets="$trial/Unity/Assets"
        if ($side -eq 'Previous'){
            if (Test-Path -LiteralPath "$assets/csc.rsp"){throw 'Unexpected compiler flags'}
            [IO.File]::WriteAllText("$assets/csc.rsp",'-define:CB_RENDER32_READER')
        }
        $run=@{Editor=$exe.FullName;Workspace=$trial;TimeoutSeconds=$TimeoutSeconds}
        Invoke-CbUnity6 @run -Step Core -Method 'CharacterBridge.EditorTools.ClientResources.BuildCore' -Expected 'Verified six CharacterBridge client bundles.'
        foreach($part in 'edge','scene','gear','lens','render','eyes'){
            Assert-CbUnity6Bundle "$trial/Build/ClientResources/characterbridge-$part.bundle"
        }
        Copy-Verified $sdk $now 'Tests/Render33/RoleSwatches.cs' "$assets/Editor/RoleSwatches.cs"
        Invoke-CbUnity6 @run -Step Export -Method 'RoleSwatches.Build' -Expected 'SWATCH EXPORT PASS'
        # Reader-only helpers cannot leak into a role or shared archive.
        foreach($path in 'Client/GearPass.cs','Client/IL2CPP/PortraitStyle.cs','Client/IL2CPP/PortraitResources.cs'){
            Copy-Verified $source $inputs $path "$assets/$([IO.Path]::GetFileName($path))"
        }
        foreach($file in 'ReadSwatches','RenderProof'){
            Copy-Verified $sdk $now "Tests/Render33/$file.cs" "$assets/$file.cs"
        }
    }
    Copy-Verified $sdk $now 'Tests/Render34/ShadowStudy.cs' "$work/Current/Unity/Assets/ShadowStudy.cs"
    $totals=foreach($side in 'Previous','Current'){
        $trial="$work/$side"
        Invoke-CbUnity6 -Editor $exe.FullName -Workspace $trial -TimeoutSeconds $TimeoutSeconds -Step Read -Method 'RenderBudgetTests.ReadSwatches' -Expected 'SWATCH READ PASS'
        $dir="$trial/Build/Views"
        $rows=Import-Csv -LiteralPath "$dir/packages.csv"
        $errors=@($rows|Where-Object format -eq 'rejected')
        $expected=@('BadCB103/CB103','BadCB104/CB104','BadCB105/CB105','BadCB107/CB107','BadCB108/CB108')
        if ($side -eq 'Previous') { $expected+='NeedGear/CB107' }
        $actual=@($errors | ForEach-Object { "$($_.role)/$($_.reported)" })
        if ($rows.Count -ne 14 -or $errors.Count -ne $expected.Count -or
            (Compare-Object $expected $actual)) { throw "Missing contract result $side" }
        $accepted=$rows.Count-$errors.Count
        if (@(Get-ChildItem -LiteralPath $dir -File -Filter '*.png').Count -ne 2*$accepted) { throw "Missing view $side" }
        foreach($view in 'world','studio'){
            Assert-Same "$dir/OldStyle-$view.png" "$dir/SameStyle-$view.png"
            if ($side -eq 'Current') { Assert-Same "$dir/NewInk-$view.png" "$dir/NeedGear-$view.png" }
            foreach($id in 'NewShared','NoManifest','OptMissing'){
                Assert-Same "$dir/OldShared-$view.png" "$dir/$id-$view.png"
            }
        }
        [pscustomobject]@{Reader=$side;Accepted=$accepted;Rejected=$errors.Count;Views=2*$accepted}
    }
    foreach($f in Get-ChildItem -LiteralPath "$work/Previous/Build/Views" -File -Filter '*.png'){
        Assert-Same $f.FullName "$work/Current/Build/Views/$($f.Name)"
    }
    # The legacy parity assertions above must first pass on their own.
    $env:CB_TEST32='ShadowStudy'
    Invoke-CbUnity6 -Editor $exe.FullName -Workspace "$work/Current" -TimeoutSeconds $TimeoutSeconds -Step ShadowStudy -Method 'RenderBudgetTests.ShadowStudy' -Expected 'SHADOW STUDY PASS'
    foreach($role in 'NewShared','NewInk'){
        Assert-Same "$work/Current/Build/Views/$role-world.png" "$work/Current/Build/ShadowStudy/$role-base.png"
    }
    $totals|Export-Csv -LiteralPath "$work/matrix.csv"
    Write-Host "RENDER MATRIX PASS $work"
} finally {
    foreach($name in $names){[Environment]::SetEnvironmentVariable($name,$before[$name])}
}

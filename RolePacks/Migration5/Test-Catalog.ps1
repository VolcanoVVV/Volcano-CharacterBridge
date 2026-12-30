#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Export,
    [string]$Editor = $env:CB_UNITY
)
$ErrorActionPreference = 'Stop'
$sdk = (Resolve-Path -LiteralPath "$PSScriptRoot/../../SDK").Path
. "$sdk/Tools/WorkspaceCleanup.ps1"
. "$sdk/Tools/Unity6Checks.ps1"

$pack = (Resolve-Path -LiteralPath $Export).Path
Assert-CbPlainPath $pack -IgnorePins
if ((Split-Path $pack -Parent) -ne "$sdk\Build" -or (Split-Path $pack -Leaf) -cnotmatch '^RoleExport-[0-9a-f]{12}$') {
    throw 'Use a fresh isolated export'
}
$exe = Get-Item -LiteralPath $Editor
if ($exe.Name -ne 'Unity.exe' -or $exe.VersionInfo.ProductVersion -notmatch '^6000\.5\.7f1([ _]|$)') {
    throw 'Use Unity 6000.5.7f1'
}
if ((Test-Path "$pack/SDK/Unity/Temp/UnityLockfile") -or (Test-Path "$pack/SDK/Catalog.log")) {
    throw 'Export in use or already tested'
}
$ids = @(Get-Content "$PSScriptRoot/roles.json" -Raw | ConvertFrom-Json | ForEach-Object { $_.id })
if ($ids.Count -ne 20 -or ($ids | Sort-Object -Unique).Count -ne 20 -or
    ($ids -cnotmatch '^[A-Za-z][A-Za-z0-9]{1,29}$') -or 'Daniya' -cnotin $ids -or 'Urara' -in $ids) {
    throw 'Invalid roster'
}
foreach ($file in 'Editor/RoleHostCatalog.cs','Tests/CatalogCheck.cs') {
    $target = Join-Path "$pack/SDK/Unity/Assets/Editor" (Split-Path $file -Leaf)
    Assert-CbPlainPath "$PSScriptRoot/$file" -IgnorePins
    Assert-CbPlainPath (Split-Path $target -Parent) -IgnorePins
    [IO.File]::Copy("$PSScriptRoot/$file",$target,$false)
}
$beforeRoot, $beforeIds = $env:CB_CATALOG_EXPORT, $env:CB_CARD_IDS
try {
    $env:CB_CATALOG_EXPORT = $pack
    $env:CB_CARD_IDS = (@('Daniya') + @($ids | Where-Object { $_ -cne 'Daniya' })) -join ','
    $passes = @('CATALOG PASS 20 roles 101 bundles 60 sprites','PORT CONCURRENT HOSTS PASS 80') +
              @($ids | ForEach-Object { "CATALOG DISPLAY PASS $_" })
    Invoke-CbUnity6 -Workspace "$pack/SDK" -Editor $Editor -Step Catalog -Method CatalogCheck.Run -Expected $passes -TimeoutSeconds 1800
} finally {
    $env:CB_CATALOG_EXPORT, $env:CB_CARD_IDS = $beforeRoot, $beforeIds
}

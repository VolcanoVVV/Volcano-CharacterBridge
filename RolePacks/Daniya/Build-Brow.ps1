#requires -Version 7.0
# Rebuild Render10 with Daniya's eye shading correction in an isolated input copy.
[CmdletBinding()]
param([string]$Editor=$env:CB_UNITY,[string]$RoleRoot="$PSScriptRoot/../../../Characters/Daniya")
$ErrorActionPreference='Stop'
$sdk=(Resolve-Path "$PSScriptRoot/../../SDK").Path
. "$sdk/Tools/WorkspaceCleanup.ps1"
$source=(Get-Item -LiteralPath $RoleRoot).FullName
Assert-CbPlainPath $source -IgnorePins
Assert-CbPlainPath "$sdk/Build" -IgnorePins
$stage=(New-Item -ItemType Directory -Path "$sdk/Build/BrowInputs-$([guid]::NewGuid().ToString('N').Substring(0,10))").FullName
function Copy-BrowInput([string]$Relative) {
    $from="$source/$Relative"
    Assert-CbPlainPath $from -IgnorePins
    $to="$stage/$Relative"
    if ([IO.Directory]::Exists($from)) {
        foreach ($item in Get-ChildItem -LiteralPath $from -Force) {
            Copy-BrowInput "$Relative/$($item.Name)"
        }
    } else {
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
        [IO.File]::Copy($from,$to,$false)
    }
}
$recipe='Unity/Assets/Recipes/Daniya'
$template='ServerTemplates/Daniya/Volcano-Daniya'
foreach ($file in $recipe,'Unity/Assets/Sources/Daniya','Input/Daniya','Profiles/Daniya.json',
    "$template/bundles.json","$template/db/CustomHeads/daniya.json","$template/db/CustomClothing/daniya.json",
    'head.meshdata','top.meshdata','bottom.meshdata','hands.meshdata') {
    Copy-BrowInput $file
}
if ((Get-FileHash "$stage/Input/Daniya/source.bin").Hash -ne '496714FE61E7BA3CC373D81967E1D119A5C342436A7F071D29C48523CB30D32B') {
    throw 'Review the eye islands before building a different mesh.'
}
function Add-BrowCode([string]$File,[string]$Hash,[string]$Marker,[string]$Snippet) {
    $path="$stage/$recipe/$File"
    $code=[IO.File]::ReadAllText($path)
    if ((Get-FileHash $path).Hash -ne $Hash -or $code.IndexOf($Marker) -lt 0 -or $code.IndexOf($Marker) -ne $code.LastIndexOf($Marker)) {
        throw "Review updated Daniya recipe before applying $Snippet"
    }
    $insert=[IO.File]::ReadAllText("$PSScriptRoot/Brow/$Snippet").TrimEnd()+[Environment]::NewLine
    [IO.File]::WriteAllText($path,$code.Replace($Marker,$insert+$Marker))
}
Add-BrowCode 'Editor/DaniyaAuthoring.cs' 'D610A924843AC6F1D6ADAA1BE5911E122ADE9D5FF58997B4F76FE34C48628664' '  bakedInk=DaniyaInk.Bake(mesh,slots);' 'RetireCards.cs.inc'
Add-BrowCode 'Private/WaveFace.cginc' 'C74C93F9E7CD202193E8AF1DCCEBF3087F1FEEC3E86A7F34B0146193FA8F1705' ' float3 target=_CBWaveShape.x>1.5?white:face;' 'Socket.cginc'
Write-Host "Daniya brow inputs at $stage"
& "$sdk/Tools/New-Unity6RoleCheck.ps1" -Id Daniya -Editor $Editor -RoleRoot $stage -LegacyRest -HandRoute rest -VerifyInputs -BuildBundles -CompactIndices -OrbitVisible -PairedDepth

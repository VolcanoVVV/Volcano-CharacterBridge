# Compile only in an inactive SDK/Build copy. This helper has no install step.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Editor,[Parameter(Mandatory)][string]$Workspace)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/Fixture.ps1"
$root=[IO.Path]::GetFullPath($Workspace)
Assert-StudyRoot $root
$locator="${env:ProgramFiles(x86)}/Microsoft Visual Studio/Installer/vswhere.exe"
$compiler=(& $locator -latest -products '*' -find 'VC\Tools\MSVC\**\bin\Hostx64\x64\cl.exe' |Where-Object {Test-Path "$(Split-Path $_)/../../../include/excpt.h"}|Sort-Object |Select-Object -Last 1)
if(!$compiler){throw "No x64 MSVC"}
$vc=[IO.Path]::GetFullPath((Join-Path (Split-Path $compiler) '../../..'))
$winsdk=(Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots').KitsRoot10
$v=(Get-ChildItem "$winsdk/Include" -Directory|Where-Object {Test-Path "$($_.FullName)/um/d3d11.h"}|Sort-Object {[Version]$_.Name}|Select-Object -Last 1).Name
if(!$v){throw "Missing Windows SDK"}
$inc="$winsdk/Include/$v";$lib="$winsdk/Lib/$v"
$api="$(Split-Path $Editor)/Data/PluginAPI"
$dest="$root/Unity/Assets/Plugins/x86_64"
$obj="$root/Build/Timestamps"
if((Test-Path -LiteralPath $obj) -or (Test-Path -LiteralPath "$dest/CBRenderClock.dll")){throw 'Clock already compiled. Use a fresh fixture.'}
Assert-CbPlainPath "$PSScriptRoot/Clock.cpp" -IgnorePins
foreach($p in $dest,$obj){[void][IO.Directory]::CreateDirectory($p);Assert-CbPlainPath $p}
& $compiler /nologo /utf-8 /O2 /EHsc /std:c++17 /MT /W4 /LD "/I$api" "/I$vc/include" "/I$inc/um" "/I$inc/shared" "/I$inc/ucrt" `
   "/Fo$obj/Clock.obj" "$PSScriptRoot/Clock.cpp" /link "/LIBPATH:$vc/lib/x64" "/LIBPATH:$lib/um/x64" "/LIBPATH:$lib/ucrt/x64" `
   "/OUT:$dest/CBRenderClock.dll" "/IMPLIB:$obj/CBRenderClock.lib"
if($LASTEXITCODE){throw "Compiler failed"}
Get-FileHash -LiteralPath "$dest/CBRenderClock.dll" | Select-Object -ExpandProperty Hash

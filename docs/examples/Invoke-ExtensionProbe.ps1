#requires -Version 7.0
<#
.SYNOPSIS
Build a synthetic extension in a new SDK copy and check it with the local role test harness.
No game process, installation, model, or user profile is involved.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [string]$GameDir = $env:CB_GAME
)
$ErrorActionPreference = 'Stop'
if (![IO.Path]::IsPathFullyQualified($Destination) -or (Test-Path -LiteralPath $Destination)) {
    throw 'Use a new absolute project path.'
}
if (!$GameDir -or !(Test-Path -LiteralPath "$GameDir/BepInEx/interop/Assembly-CSharp.dll" -PathType Leaf)) {
    throw 'Set CB_GAME to the SPT 5.0 test directory with IL2CPP interop assemblies.'
}
$game = (Resolve-Path -LiteralPath $GameDir).Path
$project = [IO.Path]::GetFullPath($Destination)
$repo = (Resolve-Path -LiteralPath "$PSScriptRoot/../..").Path
& python -B -X utf8 "$repo/docs/tools/new_author_copy.py" $project
if ($LASTEXITCODE) { throw 'SDK copy failed' }
$sdk = Join-Path $project 'SDK'
$role = Join-Path $project 'RolePacks/Probe01'
$verify = Join-Path $project 'Check'
[void](New-Item -ItemType Directory -Path $role, $verify)
foreach ($name in 'Role.props','LICENSE.md') {
    [IO.File]::Copy("$repo/RolePacks/$name", "$project/RolePacks/$name", $false)
}
[IO.File]::Copy("$PSScriptRoot/Probe01/Role.csproj.in", "$role/Role.csproj", $false)
[IO.File]::Copy("$PSScriptRoot/Probe01/Entry.cs", "$role/Entry.cs", $false)
[IO.File]::Copy("$PSScriptRoot/Probe01/Verify.csproj.in", "$verify/Verify.csproj", $false)
[IO.File]::Copy("$PSScriptRoot/Probe01/Verify.cs", "$verify/Verify.cs", $false)

# Keep the original receipt for reference. Select ONLY this example in the disposable test copy.
$list = Join-Path $sdk 'Tools/RoleExtensions.txt'
[IO.File]::Copy($list, "$project/RoleExtensions.original.txt", $false)
[IO.File]::WriteAllText($list, "Probe01`n", [Text.UTF8Encoding]::new($false))
& "$sdk/Tools/BuildRoleExtensions.ps1" -Id Probe01 -GameDir $game
$dll = "$role/bin/Release/net10.0/LocalRole.Probe01.dll"
if (!(Test-Path -LiteralPath $dll -PathType Leaf)) { throw 'Missing example extension' }

$test = "$sdk/Tests/IL2CPP"
& dotnet build "$test/ClientLifecycleTests.csproj" -c Release --nologo -v:q -warnaserror "-p:GameDir=$game"
if ($LASTEXITCODE) { throw 'Client test build failed' }
& dotnet "$test/bin/Release/net10.0/ClientLifecycleTests.dll" $game --local-roles |
    Tee-Object -FilePath "$project/registration.log"
if ($LASTEXITCODE -or !(Select-String -LiteralPath "$project/registration.log" -SimpleMatch 'PASS local role Probe01 registration and release' -Quiet)) {
    throw 'Local module lifecycle failed'
}
& dotnet build "$verify/Verify.csproj" -c Release --nologo -v:q -warnaserror "-p:GameDir=$game"
if ($LASTEXITCODE) { throw 'Extension check build failed' }
& dotnet "$verify/bin/Release/net10.0/Verify.dll" $game | Tee-Object -FilePath "$project/contract.log"
if ($LASTEXITCODE -or !(Select-String -LiteralPath "$project/contract.log" -SimpleMatch 'EXTENSION CONTRACT PASS' -Quiet)) {
    throw 'Extension contract failed'
}
"EXTENSION LAB PASS Probe01 $((Get-FileHash -LiteralPath $dll).Hash)"

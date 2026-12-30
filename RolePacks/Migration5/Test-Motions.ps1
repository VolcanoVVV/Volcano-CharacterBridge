#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Workspace,
    [Parameter(Mandatory)][string]$Editor,
    [Parameter(Mandatory)][string]$SharedActions,
    [ValidateSet('Models','Pilots')][string]$Group = 'Models'
)
$ErrorActionPreference = 'Stop'
$sdk = (Resolve-Path -LiteralPath "$PSScriptRoot/../../SDK").Path
. "$sdk/Tools/WorkspaceCleanup.ps1"
. "$sdk/Tools/Unity6Checks.ps1"
$w = (Resolve-Path -LiteralPath $Workspace).Path
Assert-CbPlainPath $w -IgnorePins
if ((Split-Path $w -Parent) -ne "$sdk\Build" -or (Split-Path $w -Leaf) -cnotmatch '^Unity6-[0-9a-f]{12}$') {
    throw 'Supply the isolated role workspace'
}
$roles = @(Get-Content "$PSScriptRoot/roles.json" -Raw | ConvertFrom-Json | Where-Object { ($_.route -eq 'Pilot') -eq ($Group -eq 'Pilots') })
$set = Join-Path $w ('Checks-' + [guid]::NewGuid().ToString('N').Substring(0,12))
$workspaces = foreach ($role in $roles) {
    $id = $role.id
    $report = Get-Content "$w/Proof/$id/parity.json" -Raw | ConvertFrom-Json
    if ($report.id -cne $id) { throw "Missing parity proof for $id" }
    $stem = $id.ToLowerInvariant()
    $dir = Join-Path $set $id
    [void][IO.Directory]::CreateDirectory("$dir/Profiles")
    $relative = "ServerStage/SPT_Runtime/user/mods/Volcano-$id/bundles"
    $lines = foreach ($part in $report.files.psobject.Properties) {
        $name = $part.Name
        $key = switch ($name) {
            'avatar' { "characterbridge/$stem.bundle" }
            'actions' { "characterbridge/actions/$stem.bundle" }
            { $_ -in 'top','head','bottom','hands' } { "volcano_$stem/$name.bundle" }
            default { throw "Unknown part $name" }
        }
        $source = "$w/$relative/$key"
        Assert-CbUnity6Bundle $source
        $dest = "$dir/$relative/$key"
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))
        [IO.File]::Copy($source,$dest,$false)
        $hash = (Get-FileHash -LiteralPath $dest).Hash
        if ($hash -ne $part.Value.sha256) { throw "Changed input $id $key" }
        "$hash  $key"
    }
    $lines | Sort-Object | Set-Content -LiteralPath "$dir/role-bundles.sha256" -Encoding utf8
    # TestUnity6Interactions obtains the case-sensitive ID from this one-file profile directory.
    Copy-Item -LiteralPath "$w/Proof/$id/profile.json" -Destination "$dir/Profiles/$id.json"
    $dir
}
$shared = (Resolve-Path -LiteralPath $SharedActions).Path
Assert-CbUnity6Bundle $shared
# The supplied SDK's -WithRoles option only accepts the two pilot projects.
# Non-pilot plug-ins are independently exercised in the IL2CPP extension tests.
& "$sdk/Tools/TestUnity6Interactions.ps1" -Workspaces $workspaces -Editor $Editor -ManagedCloth -WithDance -VerifyInputs `
    -WithRoles:($Group -eq 'Pilots') -SharedActions $shared -SharedDigest (Get-FileHash $shared).Hash -TimeoutSeconds 3600

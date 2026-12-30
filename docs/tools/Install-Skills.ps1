#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$Destination = $(if ($env:CODEX_HOME) { Join-Path $env:CODEX_HOME 'skills' } else { Join-Path $HOME '.codex/skills' }),
    [switch]$Install
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$names = @('characterbridge-maintainer', 'characterbridge-role-author', 'characterbridge-shader-author', 'characterbridge-release-audit')
$files = @('SKILL.md', 'agents/openai.yaml')
$source = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../skills'))
$target = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)

function Assert-PlainSkillPath([string]$Path) {
    for ($node = $Path; $node; $node = [IO.Path]::GetDirectoryName($node)) {
        if (Test-Path -LiteralPath $node) {
            $item = Get-Item -LiteralPath $node -Force
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked skill path $node" }
        }
    }
}

# Check all four before writing anything. Existing and incomplete installations are never overwritten.
$plan = foreach ($name in $names) {
    $from = Join-Path $source $name
    $to = Join-Path $target $name
    $exists = Test-Path -LiteralPath $to
    foreach ($relative in $files) {
        $src = Join-Path $from $relative
        $dst = Join-Path $to $relative
        Assert-PlainSkillPath $src
        Assert-PlainSkillPath $dst
        if (!(Test-Path -LiteralPath $src -PathType Leaf)) { throw "Missing source $src" }
        if ($exists -and (!(Test-Path -LiteralPath $dst -PathType Leaf) -or
            (Get-FileHash -LiteralPath $dst).Hash -ne (Get-FileHash -LiteralPath $src).Hash)) {
            throw "Different or incomplete skill at $to. Keep a separate backup and review the differences first."
        }
    }
    [pscustomobject]@{ Name=$name; Source=$from; Target=$to; State=$(if ($exists) { 'Match' } else { 'Missing' }) }
}
foreach ($entry in $plan) {
    if ($Install -and $entry.State -eq 'Missing') {
        [void][IO.Directory]::CreateDirectory((Join-Path $entry.Target 'agents'))
        foreach ($relative in $files) {
            $src = Join-Path $entry.Source $relative
            $dst = Join-Path $entry.Target $relative
            Assert-PlainSkillPath $dst
            [IO.File]::Copy($src, $dst, $false)
            if ((Get-FileHash -LiteralPath $src).Hash -ne (Get-FileHash -LiteralPath $dst).Hash) { throw "Mismatch $dst" }
        }
        $entry.State = 'Installed'
    }
    $entry | Select-Object Name, State, Target
}

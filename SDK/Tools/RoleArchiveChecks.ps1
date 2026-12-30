#requires -Version 7.0
# The .NET exporter and Python publisher differ in hex casing. Role IDs are case-sensitive.
function Assert-CbRoleDigest {
    param(
        [Parameter(Mandatory)][AllowEmptyCollection()][string[]]$Lines,
        [Parameter(Mandatory)][ValidatePattern('^[A-Za-z][A-Za-z0-9]{1,29}$')][string]$Id,
        [Parameter(Mandatory)][string]$Digest
    )
    $name = "$Id.zip"
    $found = $false
    foreach ($line in $Lines) {
        # Recognize malformed separators too, so an extra ambiguous row cannot hide beside a valid one.
        $trimmed = $line.TrimEnd()
        if (!$trimmed.EndsWith($name, [StringComparison]::OrdinalIgnoreCase)) { continue }
        $separator = $trimmed.Length - $name.Length - 1
        if ($separator -ge 0 -and ![char]::IsWhiteSpace($trimmed[$separator]) -and $trimmed[$separator] -ne '*') { continue }
        if ($found) { throw "Duplicate role archive receipt: $Id" }
        if ($line.Length -ne (66 + $name.Length) -or
            !$line.EndsWith("  $name", [StringComparison]::Ordinal) -or
            $line.Substring(0,64) -cnotmatch '\A[0-9A-Fa-f]{64}\z' -or
            !$line.Substring(0,64).Equals($Digest, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Role archive hash or name mismatch: $Id"
        }
        $found = $true
    }
    if (!$found) { throw "Missing role archive receipt: $Id" }
}

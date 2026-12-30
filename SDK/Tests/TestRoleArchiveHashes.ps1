#requires -Version 7.0
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../Tools/RoleArchiveChecks.ps1"
$hash = 'A3F0' * 16
$entry = "$hash  Nova01.zip"
$lower = "$($hash.ToLowerInvariant())  Nova01.zip"
foreach ($line in $entry,$lower,"$('a3F0' * 16)  Nova01.zip") {
    Assert-CbRoleDigest -Lines @("$hash  Other.zip",$line) -Id Nova01 -Digest $hash
}
function Test-CbRejectedReceipt([string[]]$Lines) {
    try { Assert-CbRoleDigest -Lines $Lines -Id Nova01 -Digest $hash }
    catch {
        if ($_.Exception.Message -notmatch '^(Duplicate role archive receipt|Role archive hash or name mismatch|Missing role archive receipt): Nova01$') { throw }
        return
    }
    throw 'Accepted an invalid or ambiguous receipt'
}
Test-CbRejectedReceipt @()
Test-CbRejectedReceipt "$hash  nova01.zip"
Test-CbRejectedReceipt "$hash  Nova01.ZIP"
Test-CbRejectedReceipt "$hash  Other.zip"
Test-CbRejectedReceipt "$hash  ../Nova01.zip"
Test-CbRejectedReceipt "$hash Nova01.zip"
Test-CbRejectedReceipt "$($hash.Substring(1))  Nova01.zip"
Test-CbRejectedReceipt "$('B' * 64)  Nova01.zip"
Test-CbRejectedReceipt @($entry,$lower)
Test-CbRejectedReceipt @($entry,"$hash  nova01.zip")
Test-CbRejectedReceipt @($entry,"$('B' * 64)  Nova01.zip")
Test-CbRejectedReceipt @($entry,"$hash`tNova01.zip")
Test-CbRejectedReceipt @($entry,"$hash *Nova01.zip")
Test-CbRejectedReceipt @($entry,"$hash  Nova01.zip  ")
Assert-CbRoleDigest -Lines @("$hash  OtherNova01.zip",$entry) -Id Nova01 -Digest $hash
Write-Output 'ROLE RECEIPTS PASS 4 accepted, 14 rejected'

#requires -Version 7.0
# Dot-source from the SDK checks. Run each step in a fresh editor process.
function Assert-CbCoreInput([string]$Path, [string]$Digest, [switch]$IsolatedCopy) {
    if ((Get-FileHash -LiteralPath $Path).Hash -eq $Digest) { return }
    # Some Windows checkouts predate the SDK's LF attributes. Accept only
    # exact recorded bytes after CRLF conversion, never edit a source.
    $utf = [Text.UTF8Encoding]::new($false,$true)
    $source = $utf.GetString([IO.File]::ReadAllBytes($Path))
    $canonical = $utf.GetBytes($source.Replace("`r`n","`n"))
    if ($source.Contains([char]0) -or [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($canonical)) -ne $Digest) {
        throw "Changed Unity input $Path"
    }
    if ($IsolatedCopy) { [IO.File]::WriteAllBytes($Path,$canonical) }
}

# Only explicitly named sources go into a fresh test or conversion project.
function Copy-CbVerifiedSdkSource([string]$Sdk,[string]$Relative,[string]$Destination) {
    if ($Relative -cnotmatch '\A(?:Tests|Tools)/(?:[A-Za-z0-9_-]+/)*[A-Za-z0-9_-]+\.cs(?:proj)?\z') {
        throw "Unexpected tool input $Relative"
    }
    Assert-CbPlainPath "$Sdk/$Relative" -IgnorePins
    Assert-CbPlainPath "$Sdk/SHA256SUMS.txt" -IgnorePins
    Assert-CbPlainPath (Split-Path -Parent $Destination) -IgnorePins
    $row = @([IO.File]::ReadLines("$Sdk/SHA256SUMS.txt") | Where-Object { $_.EndsWith("  $Relative",[StringComparison]::Ordinal) })
    if ($row.Count -ne 1 -or $row[0] -cnotmatch '^[0-9a-fA-F]{64}  '){ throw "Missing SDK input $Relative" }
    [IO.File]::Copy("$Sdk/$Relative",$Destination,$false)
    Assert-CbCoreInput $Destination $row[0].Substring(0,64) -IsolatedCopy
}

function Initialize-CbUnity6Project {
    param([string]$Sdk,[string]$Work,[switch]$VerifyInputs,[switch]$BuildBundles)
    Assert-CbPlainPath $Work -IgnorePins
    if (Test-Path -LiteralPath (Join-Path $Work 'Unity')) { throw "Expected a fresh staging directory $Work" }
    # Only tracked SDK input paths. Never open the source project, pull Library into
    # the copy or import other characters from a populated author workstation.
    $files = 0
    Assert-CbPlainPath "$sdk/SHA256SUMS.txt" -IgnorePins
    foreach ($line in [IO.File]::ReadLines("$sdk/SHA256SUMS.txt")) {
        if ($line -cnotmatch '^[a-fA-F0-9]{64}  (.+)$') { throw 'Malformed SDK checksum entry' }
        $path = $Matches[1]
        if ($path -cnotmatch '^Unity/(Assets|Packages|ProjectSettings|ShaderSources)/') { continue }
        if ($path -match '(^|/)\.\.?(/|$)|//|[ .](/|$)|[\\:]') { throw "Invalid SDK input $path" }
        $source = Join-Path $sdk $path
        Assert-CbPlainPath $source -IgnorePins
        $target = Join-Path $work $path
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
        [IO.File]::Copy($source, $target, $false)
        if ($VerifyInputs -and $BuildBundles) {
            Assert-CbCoreInput $target $line.Substring(0,64) -IsolatedCopy
        } elseif ($VerifyInputs -and (Get-FileHash -LiteralPath $target).Hash -ne $line.Substring(0,64)) {
            throw "SDK input checksum mismatch: $path"
        }
        $files++
    }
    $project = Join-Path $work 'Unity'
    foreach ($rel in 'ProjectSettings/ProjectVersion.txt','Packages/manifest.json','Assets/Editor/ClientResources.cs') {
        if (!(Test-Path -LiteralPath "$project/$rel" -PathType Leaf)) { throw "Missing project input $rel" }
    }
    Write-Host "Copied $files SDK inputs"
    if (!(Select-String -LiteralPath "$project/ProjectSettings/ProjectVersion.txt" -Pattern '^m_EditorVersion: 6000\.5\.7f1$' -Quiet)) {
        throw 'The copied project must target Unity 6000.5.7f1 before import.'
    }
}

function Invoke-CbUnity6 {
    param(
        [string]$Editor, [string]$Workspace, [string]$Step, [string]$Method,
        [string[]]$Expected, [ValidateRange(60,3600)][int]$TimeoutSeconds = 900,
        [hashtable]$Parameters = @{}
    )
    $project = Join-Path $Workspace 'Unity'
    $log = Join-Path $Workspace "$Step.log"
    if ((Test-Path -LiteralPath $log) -or (Test-Path -LiteralPath "$project/Temp/UnityLockfile")) {
        throw "Existing log or active editor. Keep this workspace for diagnosis: $Workspace"
    }
    $arguments = '-batchmode -quit -accept-apiupdate -force-d3d11 -projectPath "' + $project +
                 '" -executeMethod ' + $Method + ' -logFile "' + $log + '"'
    foreach($pair in $Parameters.GetEnumerator()){
        if($pair.Key -cnotmatch '\A-cb[A-Za-z]+\z' -or $pair.Value -match '["\x00-\x1f]|\\$'){
            throw "Invalid Unity parameter $($pair.Key)"
        }
        $arguments += ' ' + $pair.Key + ' "' + $pair.Value + '"'
    }
    $process = Start-Process -FilePath $Editor -ArgumentList $arguments -WindowStyle Hidden -PassThru
    Write-Host "Unity $Method PID $($process.Id) log $log"
    if (!$process.WaitForExit($TimeoutSeconds * 1000)) {
        throw "Unity timed out. PID $($process.Id) retained. Inspect $log before starting another editor."
    }
    if (!(Test-Path -LiteralPath $log -PathType Leaf)) { throw "No Unity log: $log" }
    if (Select-String -LiteralPath $log -SimpleMatch 'not registered because your license' -Quiet) {
        throw "Unity rejected package registration due to licensing. Check Unity Hub and $log"
    }
    $errors = 'Shader error|error CS[0-9]+|^\S*Exception\s*:|^Rethrow as |Registered 0 packages:|^Assertion failed|referenced script .* is missing'
    $failure = Select-String -LiteralPath $log -Pattern $errors | Select-Object -First 1
    if ($process.ExitCode -ne 0 -or $failure) {
        throw "Unity $Method failed (exit $($process.ExitCode), line $($failure.LineNumber)). Inspect $log"
    }
    foreach ($marker in $Expected) {
        if (!(Select-String -LiteralPath $log -Pattern ('^' + [regex]::Escape($marker) + '$') -CaseSensitive -Quiet)) {
            throw "Missing '$marker' in $log"
        }
    }
}

function Assert-CbUnity6Bundle([string]$Path, [switch]$LegacyAction) {
    Assert-CbPlainPath $Path -IgnorePins
    $stream = [IO.File]::OpenRead($Path)
    try {
        $header = [byte[]]::new(64)
        $revision='6000\.5\.7f1'
        if ($LegacyAction -and [IO.Path]::GetFileName($Path) -cmatch '\Acb-actions-[a-z0-9][a-z0-9_-]{0,47}\.bundle\z') {
            $revision='(?:6000\.5\.7f1|2022\.3\.43f1)'
        }
        if ($stream.Read($header,0,64) -ne 64 -or
            [Text.Encoding]::ASCII.GetString($header) -cnotmatch ('(?s)^UnityFS\x00.{4}[^\x00]+\x00'+$revision+'\x00')) {
            throw "Unexpected UnityFS version in $Path"
        }
        # UnityFS stores the total byte count as a big-endian Int64 after the revision.
        $bytes = [byte[]]::new(8)
        [Array]::Copy($header,$Matches[0].Length,$bytes,0,8)
        if ([BitConverter]::IsLittleEndian) { [Array]::Reverse($bytes) }
        if ([BitConverter]::ToInt64($bytes,0) -ne $stream.Length) { throw "UnityFS length mismatch in $Path" }
    } finally { $stream.Dispose() }
}

#requires -Version 7.0
# Only called after TestClientPackages has approved the exact contents of
# the archives from this build. Never import executables from a role ZIP.
function New-CbInstallArchive {
    param([string]$Run, [string]$Version, [string[]]$Packages, [string[]]$Extensions)
    $client='BepInEx/plugins/CharacterBridge'
    $server='SPT_Runtime/user/mods/CharacterBridge.Server'
    $folder=Join-Path $Run 'Install'
    [void][IO.Directory]::CreateDirectory($folder)
    $path=Join-Path $folder "Volcano-CharacterBridge-Install-$Version.zip"
    $expected=[Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
    $out=[IO.Compression.ZipFile]::Open($path,[IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach($package in $Packages){
            $inputZip=[IO.Compression.ZipFile]::OpenRead($package)
            try {
                foreach($item in $inputZip.Entries){
                    $key=$item.FullName
                    if($key.StartsWith('CharacterBridge-Licenses/',[StringComparison]::Ordinal)){continue}
                    if(!$key.StartsWith("$client/",[StringComparison]::Ordinal) -and $key -cne "$server/CharacterBridge.Server.dll"){
                        throw "Unexpected install location $key"
                    }
                    if($key -match '\\|:|(^|/)\.\.?(/|$)|//|[ .](/|$)|[\x00-\x1f]'){throw "Invalid path $key"}
                    $source=$item.Open()
                    try{$expected.Add($key,(Get-FileHash -InputStream $source).Hash)}finally{$source.Dispose()}
                    $source=$item.Open()
                    try{
                        $target=$out.CreateEntry($key).Open()
                        try{$source.CopyTo($target)}finally{$target.Dispose()}
                    }finally{$source.Dispose()}
                }
            }finally{$inputZip.Dispose()}
        }
        $roles=Join-Path $PSScriptRoot '../../RolePacks'
        foreach($extension in $Extensions){
            $file=Get-Item -LiteralPath $extension
            if($file.Name -cnotmatch '\ALocalRole\.([A-Za-z][A-Za-z0-9]{1,29})\.dll\z'){throw "Unexpected extension $file"}
            $id=$Matches[1]
            $dll=Get-Item -LiteralPath "$roles/$id/bin/Release/net10.0/$($file.Name)"
            if($dll.FullName -cne $file.FullName){throw "Unexpected extension source $file"}
            foreach($entry in $dll,(Get-Item -LiteralPath "$roles/LICENSE.md")){
                $key="$client/Roles/$id/$($entry.Name)"
                $expected.Add($key,(Get-FileHash -LiteralPath $entry.FullName).Hash)
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($out,$entry.FullName,$key)
            }
        }
    }finally{$out.Dispose()}
    Add-CbNoticesToZip $path
    $combined=[IO.Compression.ZipFile]::OpenRead($path)
    try{
        foreach($entry in $combined.Entries){
            if($entry.FullName.StartsWith('CharacterBridge-Licenses/',[StringComparison]::Ordinal)){continue}
            $stream=$entry.Open()
            try{$actual=(Get-FileHash -InputStream $stream).Hash}finally{$stream.Dispose()}
            if($entry.FullName -cnotin $expected.Keys -or $actual -cne $expected[$entry.FullName]){
                throw "Unverified combined package entry $entry"
            }
            [void]$expected.Remove($entry.FullName)
        }
        if($expected.Count){throw "Missing unified install entries $($expected.Keys -join ', ')"}
    }finally{$combined.Dispose()}
    Write-Host "PACKAGE PASS unified install, extensions=$(@($Extensions).Count)"
    return $path
}

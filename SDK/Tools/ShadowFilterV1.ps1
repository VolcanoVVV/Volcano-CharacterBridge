#requires -Version 7.0
# Apply only to the reviewed private receiver in a disposable build. Do not
# replace the role's projection, depth layout, tag checks or authored biases.
function ConvertTo-CbSmoothReceiver {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Source,
        [Parameter(Mandatory)][string]$Filter,
        [Parameter(Mandatory)][string]$Review
    )
    function Get-CbReceiverDigest([string]$Text) {
        $bytes = [Text.Encoding]::UTF8.GetBytes($Text.ReplaceLineEndings("`n"))
        [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
    }
    $expected = $Review | ConvertFrom-Json -AsHashtable
    $sourceHash = Get-CbReceiverDigest $Source
    if ($expected.version -ne 1 -or $expected.source -isnot [string] -or $expected.source -cne $sourceHash -or
        (Get-CbReceiverDigest $Filter) -cne '0C4EBDD66500855E3614DD1378089B6D597A52997310C64278E81F3AC0A18A4F') {
        throw "Unreviewed self-shadow receiver $sourceHash"
    }
    $code = $Source.ReplaceLineEndings("`n")
    $edits = [ordered]@{
        'half CBFilterShadow(' = '#include "Assets/CBStyles/TerminatorV1.cginc"
half CBFilterShadow('
        ' slope=clamp(slope,-2,2);' = ' float limit=_CBSmoothCaster>.5?lerp(4.,2.,saturate(2*face)):2.;
 slope=clamp(slope,-limit,limit);'
        ' float darkness=0,weights=0;' = ' float darkness=0,weights=0;
 float nlSmooth=dot(normal,_CBSelfLight);
 float gap=(.053+.57*saturate(-nlSmooth))*_CBSelfOrigin.w;
 float ramp=rcp(max(1e-6,.056*_CBSelfOrigin.w));
 float distant=0;'
        '   float delta=p.z+dot(offset,slope)/size-depth;' = '   float delta=p.z+dot(offset,slope)/size-depth;
   if(a>0&&a<3&&b>0&&b<3)distant+=CBShadowDistant(offset,delta,gap,ramp);'
        ' coverage=lerp(coverage,smoothstep(.12,.88,coverage),focus*(1.-.38*soft));' = ' coverage=lerp(coverage,smoothstep(.12,.88,coverage),focus*(1.-.38*soft));
 coverage=CBResolveTerminator(coverage,distant,nlSmooth,face);'
    }
    foreach ($key in $edits.Keys) {
        if (!$code.Contains($key) -or $code.IndexOf($key,[StringComparison]::Ordinal) -ne $code.LastIndexOf($key,[StringComparison]::Ordinal)) {
            throw "Missing or duplicate self-shadow hook: $key"
        }
        $code = $code.Replace($key,$edits[$key].ReplaceLineEndings("`n"))
    }
    $code.TrimEnd() + "`n"
}

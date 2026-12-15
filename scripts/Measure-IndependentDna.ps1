param([Parameter(Mandatory)][string]$Output, [switch]$Enforce, [switch]$Audit)
$ErrorActionPreference='Stop'
if($env:SAVETRACE_INVESTIGATION -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','User') -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','Machine')){throw 'Investigation'}
$root=Split-Path -Parent $PSScriptRoot
$directory=[IO.Directory]::CreateDirectory($Output).FullName
$csv=Join-Path $directory 'pairs.csv'
$stamp=Join-Path $directory 'corpus.txt'
$split=if($Audit){'audit'}else{'independent'}
$count=if($Audit){1260}else{1200}
$fingerprint=if($Audit){'2086F9DC5358FED5288FDCAC1F2AD0B715645813124C60B385F311D68F2FFF87'}else{'6F3A5CB8FE3617CEC39AFCF2C7AED6C4B21689BC07F458EAD53457605917E4AE'}
dotnet run --project "$root/tests/RecoverDesk.Tests" -c Release --no-build -- --dna $split 2> $stamp |Set-Content $csv
if($LASTEXITCODE -or !(Select-String -LiteralPath $stamp -SimpleMatch $fingerprint -Quiet)){throw 'Invalid test corpus'}
$rows=Import-Csv -LiteralPath $csv
if($rows.Count -ne (2*$count) -or ($rows|Group-Object format,family,actual).Count -ne (2*$count)){throw 'Incomplete test'}
function Measure-Relationships($Name,$Pairs){
    $tp=$tn=$fp=$fn=0
    foreach($pair in $Pairs){
        switch ($pair.actual+$pair.predicted){
            '11' {$tp++}
            '00' {$tn++}
            '01' {$fp++}
            '10' {$fn++}
            default {throw 'Unexpected label'}
        }
    }
    [pscustomobject]@{format=$Name;TP=$tp;FP=$fp;TN=$tn;FN=$fn;
        precision=$tp/[Math]::Max(1,$tp+$fp);recall=$tp/[Math]::Max(1,$tp+$fn);
        F1=2*$tp/[Math]::Max(1,2*$tp+$fp+$fn)}
}
$result=@(foreach($family in ($rows|Group-Object format)){Measure-Relationships $family.Name $family.Group})
$total=Measure-Relationships 'GLOBAL' $rows
if($total.TP+$total.FN -ne $count -or $total.TN+$total.FP -ne $count){throw 'Unbalanced corpus'}
$result+=$total
$result |Export-Csv (Join-Path $directory 'independent.csv')
$result|Format-Table
$rows|Where-Object {$_.actual -ne $_.predicted}|Group-Object scenario|Select-Object Name,Count
if($total.precision -lt 0.99 -or $total.recall -lt 0.95){
    if($Enforce){throw 'Independent File DNA gate failed'}
    Write-Warning 'Independent File DNA gate failed'
}

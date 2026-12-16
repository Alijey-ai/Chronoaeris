# Locally benchmark isolated builds only. Deployment remains the responsibility of Deploy-Local.
param([ValidateSet('standard','compressed','r2r','folder')][string[]]$Variants=@('standard','compressed','r2r','folder'))
$ErrorActionPreference='Stop'
if($env:SAVETRACE_INVESTIGATION -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','User') -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','Machine')){throw 'Investigation'}
$root=Split-Path -Parent $PSScriptRoot
foreach($name in $Variants){
    $output=Join-Path $root "artifacts/Perf/$name"
    $single=$name -ne 'folder'
    $options=@("-p:PublishSingleFile=$single","-p:IncludeNativeLibrariesForSelfExtract=$single","-p:EnableCompressionInSingleFile=$($name -eq 'compressed')","-p:PublishReadyToRun=$($name -eq 'r2r')")
    dotnet publish "$root/src/RecoverDesk.App" -c Release -r win-x64 --self-contained true -p:SatelliteResourceLanguages=fr -p:DebugType=None -p:DebugSymbols=false @options -o $output
    if($LASTEXITCODE){ throw "Build failed for $name" }
    $size=(Get-ChildItem -LiteralPath $output -File -Recurse|Measure-Object Length -Sum).Sum
    "$name $size bytes"
    & "$PSScriptRoot/Measure-Interactive.ps1" -Executable "$output/Chronoaeris.exe" -Output "$output.json"
}

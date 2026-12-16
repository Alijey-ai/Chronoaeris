param([string]$Output = (Join-Path $PSScriptRoot '../release'), [switch]$PublicRelease)
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '../src/RecoverDesk.App/RecoverDesk.App.csproj'
$destination = [IO.Path]::GetFullPath($Output)
if ($env:SAVETRACE_INVESTIGATION -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','User') -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','Machine')) { throw 'Investigation active' }
$inventory=Join-Path ([IO.Path]::GetTempPath()) ("CHRONOAERIS-bundle-"+[guid]::NewGuid().ToString("N")+".txt")
try {
dotnet publish $project -c Release "-p:PublicRelease=$($PublicRelease.IsPresent)" -r win-x64 --self-contained true -p:PublishSingleFile=true -p:PublishReadyToRun=true -p:EnableCompressionInSingleFile=false -p:IncludeNativeLibrariesForSelfExtract=true -p:SatelliteResourceLanguages=fr -p:DebugType=None -p:DebugSymbols=false "-p:InventoryPath=$inventory" -o $destination
if ($LASTEXITCODE -ne 0) { throw "La publication a echoue (code $LASTEXITCODE)." }
$exe = Get-Item -LiteralPath (Join-Path $destination 'Chronoaeris.exe')
& (Join-Path $PSScriptRoot 'Test-Brand.ps1') -Executable $exe.FullName
$sha = (Get-FileHash -LiteralPath $exe.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText((Join-Path $destination 'SHA256.txt'), "$sha  Chronoaeris.exe" + [Environment]::NewLine)
& (Join-Path $PSScriptRoot 'Write-Sbom.ps1') -Inventory $inventory -Output $destination -Hash $sha
} finally { if([IO.File]::Exists($inventory)) { [IO.File]::Delete($inventory) } }
$exe | Select-Object FullName, Length, @{Name='SHA256';Expression={$sha}} | Format-List

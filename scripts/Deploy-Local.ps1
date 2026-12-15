# Build and validate the desktop application before handing any bytes to the installer.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
if ($env:SAVETRACE_INVESTIGATION -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','User') -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','Machine')) { throw 'Investigation active. Deploiement suspendu.' }
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).ProviderPath
$sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$buildMutex = [Threading.Mutex]::new($false, "Global\RecoverDesk.LocalBuild.$sid")
$scratch = [IO.Directory]::CreateTempSubdirectory('RecoverDesk-LocalBuild-').FullName
$locked = $false

function Invoke-Dotnet([string[]]$Arguments) {
    dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet a echoue (code $LASTEXITCODE) : $($Arguments -join ' ')" }
}

try {
    try { $locked = $buildMutex.WaitOne([TimeSpan]::FromMinutes(10)) }
    catch [Threading.AbandonedMutexException] { $locked = $true }
    if (!$locked) { throw 'Une autre compilation RecoverDesk est deja en cours.' }

    $solution = Join-Path $root 'RecoverDesk.slnx'
    $coreTests = Join-Path $root 'tests\RecoverDesk.Tests'
    $uiTests = Join-Path $root 'tests\RecoverDesk.UiChecks'
    $evidence = Join-Path $scratch 'interface'
    $output = Join-Path $scratch 'publish'
    Invoke-Dotnet @('build', $solution, '-c', 'Release')
    Invoke-Dotnet @('run', '--project', $coreTests, '-c', 'Release', '--no-build')
    Invoke-Dotnet @('run', '--project', $uiTests, '-c', 'Release', '--no-build', '--', $evidence)
    & (Join-Path $PSScriptRoot 'Apply-LocalUpdate.ps1') -SelfTest
    & (Join-Path $PSScriptRoot 'Publish.ps1') -Output $output

    $candidate = Join-Path $output 'SaveTrace.exe'
    $signature = (Get-Content -LiteralPath (Join-Path $output 'SHA256.txt') -TotalCount 1) -split '\s+'
    if ($signature.Count -ne 2 -or $signature[1] -ne 'SaveTrace.exe') { throw 'Empreinte de publication invalide.' }
    $result = & (Join-Path $PSScriptRoot 'Apply-LocalUpdate.ps1') -Candidate $candidate -Sha256 $signature[0]
    if ($result.State -eq 'Installed') {
        if ((Get-FileHash -LiteralPath $result.Executable -Algorithm SHA256).Hash -ne $result.Sha256) { throw 'Verification finale incorrecte.' }
        Write-Host "Version validee installee : $($result.Executable)"
    } else {
        Write-Host 'Mise a jour validee en attente. Elle sera installee automatiquement apres la fermeture de SaveTrace.'
    }
    $result
} finally {
    if ($locked) { $buildMutex.ReleaseMutex() }
    $buildMutex.Dispose()
    $absolute = [IO.Path]::GetFullPath($scratch)
    $temporary = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($absolute.StartsWith($temporary, [StringComparison]::OrdinalIgnoreCase) -and
        [IO.Path]::GetFileName($absolute).StartsWith('RecoverDesk-LocalBuild-', [StringComparison]::Ordinal)) {
        try { [IO.Directory]::Delete($absolute, $true) } catch { Write-Warning $_.Exception.Message }
    }
}

param(
    [Parameter(Mandatory)][string]$Executable,
    [Parameter(Mandatory)][string]$Output,
    [switch]$Isolated,
    [ValidateRange(5,60)][int]$IdleSeconds = 15
)
$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path -LiteralPath $Executable).Path
$isolatedCache = Join-Path ([IO.Path]::GetTempPath()) ('RecoverDesk-Benchmark-' + [guid]::NewGuid().ToString('N'))
$runLog = @()
if ($env:SAVETRACE_INVESTIGATION -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','User') -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','Machine')) { throw 'Investigation' }
if(!$Isolated -and (Get-Process Chronoaeris,SaveTrace -ErrorAction SilentlyContinue)){throw 'Session active. Utiliser -Isolated.'}
$title=if($Isolated){'CHRONOAERIS · Measure'}else{'CHRONOAERIS'}
try {
    for ($i = 0; $i -lt 4; $i++) {
        $info = [Diagnostics.ProcessStartInfo]::new($exe)
        if($Isolated){ $info.Arguments = '--measure-startup' }
        $info.UseShellExecute = $false
        $info.Environment['DOTNET_BUNDLE_EXTRACT_BASE_DIR'] = $isolatedCache
        $clock = [Diagnostics.Stopwatch]::StartNew()
        $process = [Diagnostics.Process]::Start($info)
        try {
            do {
                Start-Sleep -Milliseconds 15
                $process.Refresh()
                if ($process.HasExited -or $clock.Elapsed.TotalSeconds -gt 20) { throw "Fenetre introuvable, essai $i." }
            } until ($process.MainWindowHandle -ne [IntPtr]::Zero -and $process.MainWindowTitle -eq $title)
            $start = $clock.ElapsedMilliseconds
            $entry = [ordered]@{ sample = $i; extraction = $i -eq 0; startup_ms = $start }
            if ($i -eq 3) {
                Start-Sleep -Seconds 5
                $process.Refresh()
                $cpu = $process.TotalProcessorTime
                $idle = [Diagnostics.Stopwatch]::StartNew()
                Start-Sleep -Seconds $IdleSeconds
                $process.Refresh()
                $entry['idle_seconds'] = [Math]::Round($idle.Elapsed.TotalSeconds,2)
                $entry['cpu_ms'] = [Math]::Round(($process.TotalProcessorTime - $cpu).TotalMilliseconds,2)
                $entry['working_set_bytes'] = $process.WorkingSet64
                $entry['peak_bytes'] = $process.PeakWorkingSet64
                $entry['private_bytes'] = $process.PrivateMemorySize64
                $perf = Get-CimInstance -ClassName Win32_PerfRawData_PerfProc_Process -Filter "IDProcess = $($process.Id)" -ErrorAction SilentlyContinue
                if ($perf) { $entry['private_working_set_bytes'] = [long]$perf.WorkingSetPrivate }
            }
            $runLog += [pscustomobject]$entry
        } finally {
            if (!$process.HasExited) {
                [void]$process.CloseMainWindow()
                if (!$process.WaitForExit(3500)) { $process.Kill(); $process.WaitForExit() }
            }
            $process.Dispose()
        }
    }
    $runLog | ConvertTo-Json | Set-Content -LiteralPath $Output -Encoding utf8
    $runLog | Format-List
} finally {
    $temporary = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
    if (Test-Path -LiteralPath $isolatedCache) {
        $cacheTarget = (Get-Item -LiteralPath $isolatedCache).FullName
        if ($cacheTarget.StartsWith($temporary,[StringComparison]::OrdinalIgnoreCase) -and
            [IO.Path]::GetFileName($cacheTarget).StartsWith('RecoverDesk-Benchmark-')) {
            Remove-Item -LiteralPath $cacheTarget -Recurse -Force
        }
    }
}

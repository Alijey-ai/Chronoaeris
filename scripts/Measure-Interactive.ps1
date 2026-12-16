# Timings from process launch through first rendered search response in an isolated desktop profile.
[CmdletBinding(DefaultParameterSetName='Direct')]
param([Parameter(Mandatory,ParameterSetName='Direct')][string]$Executable,
      [Parameter(Mandatory,ParameterSetName='Shortcut')][switch]$DesktopShortcut,[Parameter(Mandatory)][string]$Output,
      [ValidateRange(1,10)][int]$Cycles=3,[ValidateRange(1,20)][int]$Warm=3,[ValidateRange(3,120)][int]$Idle=6)
$ErrorActionPreference='Stop'
if($env:SAVETRACE_INVESTIGATION -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','Machine') -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','User')){throw 'Investigation'}
if($DesktopShortcut){
    $link=Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'Chronoaeris.lnk'
    if(!(Test-Path -LiteralPath $link)){throw 'Missing shortcut'}
    $shortcut=(New-Object -ComObject WScript.Shell).CreateShortcut($link)
    $exe=Join-Path $env:LOCALAPPDATA 'Programs\Chronoaeris\Chronoaeris.exe'
    if($shortcut.TargetPath -ne $exe -or $shortcut.Arguments -or $shortcut.IconLocation -ne "$exe,0"){throw 'Unexpected shortcut'}
}else{
    $exe=(Resolve-Path -LiteralPath $Executable).Path
}
if([IO.Path]::GetFileName($exe) -ne 'Chronoaeris.exe'){throw 'CHRONOAERIS required'}
$rows=@()
foreach($cycle in 1..$Cycles){
    $cache=[IO.Directory]::CreateTempSubdirectory('CHRONOAERIS-Profile-').FullName
    $previousCache=$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR
    try{
        if($DesktopShortcut){$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR=$cache}
        foreach($trial in 0..($Warm+1)){
            $config=[Diagnostics.ProcessStartInfo]::new($exe,'--profile-startup')
            if($DesktopShortcut){
                $config.FileName=$link
                $config.UseShellExecute=$true
            }else{
                $config.UseShellExecute=$false
                $config.Environment['DOTNET_BUNDLE_EXTRACT_BASE_DIR']=$cache
            }
            $phase=if($trial -eq 0){'fresh'}elseif($trial -eq 1){'restart'}else{'warm'}
            if($trial -eq 1){Start-Sleep -Milliseconds 900}
            $start=[long]([Diagnostics.Stopwatch]::GetTimestamp() * (1000.0 / [Diagnostics.Stopwatch]::Frequency))
            $proc=[Diagnostics.Process]::Start($config)
            if(!$proc){throw 'Missing measurement process'}
            try{
                do{
                    Start-Sleep -Milliseconds 20
                    $proc.Refresh()
                    if($proc.HasExited -or [long]([Diagnostics.Stopwatch]::GetTimestamp() * (1000.0 / [Diagnostics.Stopwatch]::Frequency))-$start -gt 24000){throw "Probe failed $phase $($proc.MainWindowTitle)"}
                    $title=$proc.MainWindowTitle
                }until($title.StartsWith('Ready|'))
                if($proc.Path -ne $exe){throw 'Unexpected executable'}
                $n=[long[]](($title -split '\|')[1..10])
                $row=[ordered]@{cycle=$cycle;phase=$phase;entry=$n[0]-$start;settings=$n[1]-$n[0];construct=$n[2]-$n[1];render=$n[3]-$n[2];shown=$n[3]-$start;tti=$n[4]-$start;allocated=$n[5];assemblies=$n[6];gc0=$n[7];gc1=$n[8];gc2=$n[9]}
                if($trial -eq $Warm+1){
                    Start-Sleep -Seconds 3
                    $proc.Refresh()
                    $cpu=$proc.TotalProcessorTime
                    Start-Sleep -Seconds $Idle
                    $proc.Refresh()
                    $row.cpuMs=($proc.TotalProcessorTime-$cpu).TotalMilliseconds
                    $row.idleSeconds=$Idle
                    $row.ws=$proc.WorkingSet64
                    $row.peak=$proc.PeakWorkingSet64
                    $row.private=$proc.PrivateMemorySize64
                    $row.privateWs=(Get-CimInstance Win32_PerfRawData_PerfProc_Process -Filter "IDProcess = $($proc.Id)").WorkingSetPrivate
                    $row.children=@(Get-CimInstance Win32_Process -Filter "ParentProcessId = $($proc.Id)").Count
                    $row.extracted=(Get-ChildItem -LiteralPath $cache -File -Recurse|Measure-Object Length -Sum).Sum
                }
                $rows+=[pscustomobject]$row
                $rows|ConvertTo-Json -AsArray|Set-Content -LiteralPath $Output
                "$cycle $phase shown=$($row.shown) tti=$($row.tti) ws=$($row.ws)"
            }finally{
                if(!$proc.HasExited -and $proc.Path -eq $exe -and $proc.MainWindowTitle.StartsWith("Ready|")){[void]$proc.CloseMainWindow();if(!$proc.WaitForExit(8000)){throw "Shutdown failed $($proc.Id)"}}
                $proc.Dispose()
            }
        }
    }finally{
        if($DesktopShortcut){$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR=$previousCache}
        $resolved=(Resolve-Path -LiteralPath $cache).Path
        if([IO.Path]::GetDirectoryName($resolved) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and [IO.Path]::GetFileName($resolved).StartsWith('CHRONOAERIS-Profile-')){
            Remove-Item -LiteralPath $resolved -Recurse -Force
        }
    }
}

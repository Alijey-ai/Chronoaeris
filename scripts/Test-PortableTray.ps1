param([string]$Executable = (Join-Path $PSScriptRoot '../release/Chronoaeris.exe'))
$ErrorActionPreference = 'Stop'
if ($env:SAVETRACE_INVESTIGATION -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','User') -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','Machine')) { throw 'Investigation' }
$exe = (Resolve-Path -LiteralPath $Executable).Path

# The two probes share a dedicated mutex and never enter the live profile.
$one = Start-Process -FilePath $exe -WindowStyle Hidden -ArgumentList '--measure-tray','--tray' -PassThru
try {
    if (!$one.WaitForInputIdle(8000)) { throw "Instance masquee indisponible apres huit secondes." }
    Start-Sleep -Milliseconds 900
    $one.Refresh()
    if ($one.HasExited -or $one.MainWindowHandle -ne [IntPtr]::Zero) { throw "Le demarrage en zone de notification doit rester masque." }
    $two = Start-Process -FilePath $exe -WindowStyle Hidden -ArgumentList '--measure-tray' -PassThru
    if (!$two.WaitForExit(6000) -or $two.ExitCode -ne 0) { throw "La seconde instance doit transmettre la demande et se fermer." }
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while ($clock.ElapsedMilliseconds -lt 6000) {
        $one.Refresh()
        if ($one.MainWindowHandle -ne [IntPtr]::Zero -and $one.MainWindowTitle -eq 'CHRONOAERIS · Tray test') { break }
        Start-Sleep -Milliseconds 50
    }
    if ($one.MainWindowHandle -eq [IntPtr]::Zero -or $one.MainWindowTitle -ne 'CHRONOAERIS · Tray test') { throw "La premiere instance ne s'est pas affichee." }
    "OK exécutable portable. Démarrage masqué --tray, réactivation de l'instance existante et retour à la fenêtre."
} finally {
    $one.Refresh()
    if (!$one.HasExited) {
        [void]$one.CloseMainWindow()
        if (!$one.WaitForExit(8000) -or $one.ExitCode -ne 0) { throw "Echec de fermeture de la sonde." }
    }
}

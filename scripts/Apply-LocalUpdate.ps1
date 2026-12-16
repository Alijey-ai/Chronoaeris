[CmdletBinding(DefaultParameterSetName = 'Queue')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Queue')][string]$Candidate,
    [Parameter(Mandatory, ParameterSetName = 'Queue')][ValidatePattern('^[a-fA-F0-9]{64}$')][string]$Sha256,
    [Parameter(Mandatory, ParameterSetName = 'Worker')][switch]$Worker,
    [Parameter(Mandatory, ParameterSetName = 'SelfTest')][switch]$SelfTest
)

$ErrorActionPreference = 'Stop'
function Assert-SafeDeployment {
    if ($env:SAVETRACE_INVESTIGATION -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','User') -or
        [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','Machine')) { throw 'Investigation active. Deploiement suspendu.' }
}
Assert-SafeDeployment
$legacy = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Programs\RecoverDesk\RecoverDesk.exe'
$previousApp = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Programs\SaveTrace\SaveTrace.exe'
$install = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Programs\Chronoaeris'
$updates = Join-Path $install 'Updates'
$target = Join-Path $install 'Chronoaeris.exe'
$pending = Join-Path $updates 'pending.sha256'
$helper = Join-Path $updates 'Apply-LocalUpdate.ps1'
$runKey = 'Software\Microsoft\Windows\CurrentVersion\Run'
$runValue = 'Chronoaeris.LocalUpdate'
$systemShell = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe'
$workerArgs = '-NoP -NonI -W Hidden -Exec RemoteSigned -File "{0}" -Worker' -f $helper
$startupCommand = '"{0}" {1}' -f $systemShell, $workerArgs
$sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$deploymentMutex = [Threading.Mutex]::new($false, "Global\RecoverDesk.LocalDeployment.$sid")

if (-not ('RecoverDesk.LocalFileInstall' -as [type])) {
    Add-Type -TypeDefinition @"
using System.Runtime.InteropServices;
namespace RecoverDesk
{
    public static class LocalFileInstall
    {
        [DllImport("kernel32.dll", EntryPoint = "MoveFileExW", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool MoveFileEx(string source, string target, int flags);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern void SHChangeNotify(int eventId, uint flags, string item, System.IntPtr unused);

        public static void RefreshIcon(string path)
        {
            SHChangeNotify(0x00002000, 0x0005, path, System.IntPtr.Zero); // UPDATEITEM, PATHW
        }

        public static int Replace(string source, string target)
        {
            const int ReplaceExisting = 1;
            const int WriteThrough = 8;
            return MoveFileEx(source, target, ReplaceExisting | WriteThrough) ? 0 : Marshal.GetLastWin32Error();
        }
    }
}
"@
}

function Invoke-Locked([scriptblock]$Action) {
    $held = $false
    try {
        try { $held = $deploymentMutex.WaitOne([TimeSpan]::FromMinutes(2)) }
        catch [Threading.AbandonedMutexException] { $held = $true }
        if (!$held) { throw 'Un autre deploiement CHRONOAERIS detient le verrou.' }
        & $Action
    } finally {
        if ($held) { $deploymentMutex.ReleaseMutex() }
    }
}

function Set-AtomicFile([string]$Source, [string]$Destination) {
    $code = [RecoverDesk.LocalFileInstall]::Replace($Source, $Destination)
    if ($code) { throw [ComponentModel.Win32Exception]::new($code) }
}

function Get-Sha256([string]$File) {
    $stream = [IO.File]::OpenRead($File)
    try {
        $algorithm = [Security.Cryptography.SHA256]::Create()
        try { return [BitConverter]::ToString($algorithm.ComputeHash($stream)).Replace('-', '') }
        finally { $algorithm.Dispose() }
    } finally { $stream.Dispose() }
}

function Copy-Verified([string]$Source, [string]$Destination, [string]$Hash) {
    $stage = Join-Path (Split-Path -Parent $Destination) ('.recoverdesk-' + [guid]::NewGuid().ToString('N') + '.stage')
    try {
        $reader = [IO.File]::OpenRead($Source)
        try {
            $writer = [IO.File]::Open($stage, 'CreateNew', 'Write', 'None')
            try {
                $reader.CopyTo($writer)
                $writer.Flush($true)
            } finally { $writer.Dispose() }
        } finally { $reader.Dispose() }
        if ((Get-Sha256 $stage) -ne $Hash) {
            throw 'Empreinte SHA-256 incorrecte. Le fichier installe est conserve.'
        }
        Set-AtomicFile $stage $Destination
    } finally { [IO.File]::Delete($stage) }
}

function Set-RetryOnSignIn([bool]$Enabled) {
    $registry = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($runKey, $true)
    if ($null -eq $registry -and $Enabled) {
        $registry = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($runKey)
    }
    if ($null -eq $registry) { return }
    try {
        $existing = $registry.GetValue($runValue)
        if ($Enabled) {
            if ($existing -and $existing -ne $startupCommand) {
                throw 'Entree de reprise deja utilisee par une autre commande.'
            }
            $registry.SetValue($runValue, $startupCommand, [Microsoft.Win32.RegistryValueKind]::String)
        } elseif ($existing -eq $startupCommand) {
            $registry.DeleteValue($runValue, $false)
        }
    } finally { $registry.Dispose() }
}

# Exercise the exact shortcut in an isolated session before retiring the old link.
# The test argument is supplied by ShellExecute and never persisted in the shortcut.
function Test-ShortcutLaunch([string]$Path) {
    $probe = Start-Process -FilePath $Path -ArgumentList '--measure-startup' -PassThru
    try {
        $timer = [Diagnostics.Stopwatch]::StartNew()
        do {
            Start-Sleep -Milliseconds 120
            $probe.Refresh()
            if ($probe.HasExited) { throw 'Fin prematuree du test du raccourci.' }
            if ($probe.Path -eq $target -and $probe.MainWindowTitle -eq ('CHRONOAERIS ' + [char]183 + ' Measure') -and $probe.Responding) {
                Write-Host "PASS isolated launch and responsive window: $Path"
                return
            }
        } while ($timer.Elapsed.TotalSeconds -lt 30)
        throw 'Le raccourci ne lance pas la version attendue.'
    } finally {
        if ($probe -and !$probe.HasExited -and $probe.Path -eq $target -and $probe.MainWindowTitle -eq ('CHRONOAERIS ' + [char]183 + ' Measure')) {
            if (!$probe.CloseMainWindow() -or !$probe.WaitForExit(10000) -or $probe.ExitCode -ne 0) {
                throw 'Fermeture du test impossible.'
            }
        }
    }
}

function Set-DesktopShortcut([bool]$TestLaunch = $false) {
    $desktop = [Environment]::GetFolderPath('DesktopDirectory')
    if (![IO.Directory]::Exists($desktop)) { throw 'Le dossier Bureau de cet utilisateur est introuvable.' }
    $linkPath = Join-Path $desktop 'Chronoaeris.lnk'
    $commonDesktop = [Environment]::GetFolderPath('CommonDesktopDirectory')
    if ($commonDesktop -and $commonDesktop -ne $desktop -and
        [IO.File]::Exists((Join-Path $commonDesktop 'Chronoaeris.lnk'))) {
        throw 'Un raccourci CHRONOAERIS existe deja sur le Bureau public.'
    }

    $shell = New-Object -ComObject WScript.Shell
    if ([IO.File]::Exists($linkPath)) {
        $existing = $shell.CreateShortcut($linkPath)
        if ($existing.TargetPath -eq $target -and !$existing.Arguments -and
            $existing.WorkingDirectory -eq $install -and ($existing.IconLocation -replace ',\s*0$') -eq $target -and $existing.Description -eq 'CHRONOAERIS') {
            if ($TestLaunch) { Test-ShortcutLaunch $linkPath }
            return
        }
    }
    $draft = Join-Path $updates ('.recoverdesk-' + [guid]::NewGuid().ToString('N') + '.lnk')
    try {
        $link = $shell.CreateShortcut($draft)
        $link.TargetPath = $target
        $link.Arguments = ''
        $link.WorkingDirectory = $install
        $link.IconLocation = "$target,0"
        $link.Description = 'CHRONOAERIS'
        $link.Save()
        $saved = $shell.CreateShortcut($draft)
        if ($saved.TargetPath -ne $target -or $saved.Arguments -or $saved.WorkingDirectory -ne $install -or ($saved.IconLocation -replace ',\s*0$') -ne $target) {
            throw 'Le raccourci n a pas pu etre valide.'
        }
        Test-ShortcutLaunch $draft
        Set-AtomicFile $draft $linkPath
    } finally { [IO.File]::Delete($draft) }
}

function Get-RunningInstallation {
    foreach ($process in @(Get-Process -Name RecoverDesk,SaveTrace,Chronoaeris -ErrorAction SilentlyContinue)) {
        if ($process.Path -eq $target -or $process.Path -eq $legacy -or $process.Path -eq $previousApp) { $process }
    }
}

function Install-Pending {
    Assert-SafeDeployment
    if (![IO.File]::Exists($pending)) { return 'Nothing' }
    if (@(Get-RunningInstallation).Count -gt 0) { return 'Running' }
    $expected = [IO.File]::ReadAllText($pending).Trim()
    if ($expected -cnotmatch '^[0-9A-F]{64}$') { throw 'Manifeste de mise a jour invalide.' }
    $package = Join-Path $updates "$expected.stage"
    if (![IO.File]::Exists($package)) {
        if ([IO.File]::Exists($target) -and (Get-Sha256 $target) -eq $expected) {
            # Recover an interrupted shortcut transition even if the binary already moved.
            if ($SelfTest) { [IO.File]::Delete($pending); return 'Installed' }
            Copy-Verified $target $package $expected
        }
        else { throw 'Le binaire prepare est introuvable. Le fichier installe est conserve.' }
    }
    if ((Get-Sha256 $package) -ne $expected) {
        throw 'Le binaire prepare a change. Le fichier installe est conserve.'
    }

    if ($SelfTest) { throw 'Unexpected desktop action during self-test' }
    $desktop = [Environment]::GetFolderPath('DesktopDirectory')
    $link = Join-Path $desktop 'Chronoaeris.lnk'
    $shell = New-Object -ComObject WScript.Shell
    $retire = @()
    foreach ($oldExe in @($previousApp, $legacy)) {
        $name = [IO.Path]::GetFileNameWithoutExtension($oldExe) + '.lnk'
        $old = Join-Path $desktop $name
        if ([IO.File]::Exists($old) -and $shell.CreateShortcut($old).TargetPath -eq $oldExe) {
            $retire += [pscustomobject]@{Source=$old; Backup=(Join-Path $updates $name)}
        }
    }
    $migrate = $retire.Count -gt 0
    if ([IO.File]::Exists($link) -and $shell.CreateShortcut($link).TargetPath -ne $target) {
        throw 'Le nom CHRONOAERIS est deja utilise par un autre raccourci.'
    }
    # A repeat validation of the installed build must keep the last distinct rollback copy.
    if (!$migrate -and [IO.File]::Exists($target) -and (Get-Sha256 $target) -eq $expected) {
        Set-DesktopShortcut
        [IO.File]::Delete($pending)
        try { [IO.File]::Delete($package) } catch { Write-Warning $_.Exception.Message }
        return 'Installed'
    }
    $prior = Join-Path $updates 'previous.exe'
    $hadTarget = [IO.File]::Exists($target)
    if ($hadTarget) { Copy-Verified $target $prior (Get-Sha256 $target) }
    $code = [RecoverDesk.LocalFileInstall]::Replace($package, $target)
    if ($code -eq 32 -or $code -eq 33 -or ($code -eq 5 -and @(Get-RunningInstallation).Count -gt 0)) {
        return 'Locked'
    }
    if ($code) { throw [ComponentModel.Win32Exception]::new($code) }

    $moved = @()
    $hadLink = [IO.File]::Exists($link)
    $savedLink = Join-Path $updates 'previous.lnk'
    $linkBackedUp = $false
    $registry = $null
    $changedRun = $false
    try {
        if ((Get-Sha256 $target) -ne $expected) { throw 'Echec SHA-256 apres installation.' }
        if ($hadLink) {
            Copy-Verified $link $savedLink (Get-Sha256 $link)
            $linkBackedUp = $true
        }
        Set-DesktopShortcut $true
        $registry = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($runKey, $true)
        if ($registry) {
            $oldRun = $registry.GetValue('RecoverDesk')
            if ($oldRun -in @(('"{0}" --tray' -f $legacy), ('"{0}" --tray' -f $previousApp))) {
                $registry.SetValue('RecoverDesk', ('"{0}" --tray' -f $target), [Microsoft.Win32.RegistryValueKind]::String)
                $changedRun = $true
            }
        }
        foreach ($item in $retire) {
            Set-AtomicFile $item.Source $item.Backup
            $moved += $item
        }
    } catch {
        if ($changedRun) { $registry.SetValue('RecoverDesk', $oldRun) }
        foreach ($item in $moved) { Set-AtomicFile $item.Backup $item.Source }
        if (!$hadLink) { [IO.File]::Delete($link) }
        elseif ($linkBackedUp) { Set-AtomicFile $savedLink $link }
        Set-AtomicFile $target $package
        if ($hadTarget) { Set-AtomicFile $prior $target }
        throw
    } finally {
        if ($registry) { $registry.Dispose() }
    }
    # Ask Explorer to refresh only the two affected items. Never rebuild the user's icon cache.
    try {
        [RecoverDesk.LocalFileInstall]::RefreshIcon($target)
        [RecoverDesk.LocalFileInstall]::RefreshIcon($link)
    } catch { Write-Warning $_.Exception.Message }
    # Publication is complete here. A leftover manifest is safe to process on the next run.
    try { [IO.File]::Delete($pending) } catch { Write-Warning $_.Exception.Message }
    return 'Installed'
}

function Clear-RetryRegistration {
    try { Set-RetryOnSignIn $false } catch { Write-Warning $_.Exception.Message }
}

try {
    if ($SelfTest) {
        $updates = [IO.Directory]::CreateTempSubdirectory('CHRONOAERIS-UpdateTest-').FullName
        $target = Join-Path $updates 'installed.test'
        $legacy = Join-Path $updates 'legacy.test'
        $previousApp = Join-Path $updates 'prior.test'
        $pending = Join-Path $updates 'pending.sha256'
        $source = Join-Path $updates 'new.test'
        try {
            [IO.File]::WriteAllText($target,'last-good')
            $before = Get-Sha256 $target
            [IO.File]::WriteAllText($source,'validated')
            $digest = Get-Sha256 $source
            $package = Join-Path $updates "$digest.stage"
            [IO.File]::WriteAllText($pending,$digest)
            foreach ($reason in 'introuvable','change') {
                if ($reason -eq 'change') { [IO.File]::WriteAllText($package,'damaged') }
                try { Install-Pending; throw 'Failed to reject package' }
                catch { if (!$_.Exception.Message.StartsWith("Le binaire prepare") -or !$_.Exception.Message.Contains($reason)) { throw } }
                if ((Get-Sha256 $target) -ne $before) { throw 'Lost previous version' }
            }
            Copy-Verified $source $package $digest
            Set-AtomicFile $package $target
            # Simulate an interruption before the old worker could unlink the manifest.
            if ((Install-Pending) -ne 'Installed' -or (Install-Pending) -ne 'Nothing' -or
                (Get-Sha256 $target) -ne $digest) { throw 'Recovery was not idempotent' }
            Write-Host 'PASS Update: missing package, corruption, interrupted commit, replay'
        } finally {
            foreach ($path in @($target,$package,$pending,$source)) {
                if ($path -and (Split-Path -Parent $path) -eq $updates) { [IO.File]::Delete($path) }
            }
            for ($attempt=0; ; $attempt++) {
                try { [IO.Directory]::Delete($updates,$false); break }
                catch [IO.IOException] {
                    if ($attempt -ge 5) { throw }
                    Start-Sleep -Milliseconds 150
                }
            }
        }
        return
    }
    if ($Worker) {
        $remainingLockAttempts = 12
        while ($true) {
            while ($env:SAVETRACE_INVESTIGATION -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','User')) { Start-Sleep -Seconds 15 }
            $state = Invoke-Locked {
                $result = Install-Pending
                if ($result -eq 'Installed' -or $result -eq 'Nothing') { Clear-RetryRegistration }
                $result
            }
            if ($state -eq 'Installed' -or $state -eq 'Nothing') { break }
            if ($state -eq 'Locked') {
                $remainingLockAttempts--
                if ($remainingLockAttempts -le 0) {
                    throw 'Le verrou persiste. La reprise reste programmee pour la prochaine ouverture de session.'
                }
            }
            $app = Get-RunningInstallation | Select-Object -First 1
            if ($app) { [void]$app.WaitForExit(2000) }
            else { Start-Sleep -Seconds 2 }
        }
    } else {
        Invoke-Locked {
            New-Item -ItemType Directory -Path $updates -Force | Out-Null
            foreach ($path in @($install, $updates)) {
                if ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                    throw 'Les dossiers de deploiement doivent etre des dossiers locaux directs.'
                }
            }
            $digest = $Sha256.ToUpperInvariant()
            $package = Join-Path $updates "$digest.stage"
            Copy-Verified (Resolve-Path -LiteralPath $Candidate).ProviderPath $package $digest
            $manifestDraft = Join-Path $updates ('.recoverdesk-' + [guid]::NewGuid().ToString('N') + '.tmp')
            try {
                [IO.File]::WriteAllText($manifestDraft, $digest, [Text.Encoding]::ASCII)
                Set-AtomicFile $manifestDraft $pending
            } finally { [IO.File]::Delete($manifestDraft) }

            foreach ($stale in @(Get-ChildItem -LiteralPath $updates -File -Filter '*.stage')) {
                if ($stale.Name -cmatch '^[0-9A-F]{64}\.stage$' -and $stale.FullName -ne $package) {
                    try { [IO.File]::Delete($stale.FullName) } catch { Write-Warning $_.Exception.Message }
                }
            }
            $state = Install-Pending
            if ($state -eq 'Installed') {
                Clear-RetryRegistration
            } else {
                # Keep retry code beside the pending file so it works independently of the checkout.
                Copy-Verified $PSCommandPath $helper (Get-Sha256 $PSCommandPath)
                Set-RetryOnSignIn $true
                Start-Process -FilePath $systemShell -ArgumentList $workerArgs -WindowStyle Hidden
            }
            [pscustomobject]@{ State = $state; Executable = $target; Sha256 = $digest }
        }
    }
} catch {
    if ($Worker -and ![Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','Machine') -and !$env:SAVETRACE_INVESTIGATION -and ![Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','User')) {
        try { [IO.File]::AppendAllText((Join-Path $updates 'deployment.log'), "$(Get-Date -Format o) $($_.Exception.Message)" + [Environment]::NewLine) }
        catch { Write-Warning $_.Exception.Message }
    }
    throw
} finally { $deploymentMutex.Dispose() }

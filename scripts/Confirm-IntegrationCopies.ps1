param([Parameter(Mandatory)][string]$Directory)
$ErrorActionPreference = 'Stop'
if ($env:SAVETRACE_INVESTIGATION -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','User') -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','Machine')) { throw 'Investigation' }
$dir = (Resolve-Path -LiteralPath $Directory).Path
$errors = 0
if (Get-Process WINWORD,EXCEL -ErrorAction SilentlyContinue) { throw 'Fermez Word et Excel avant de verifier les copies de test.' }

$word = $null
try {
    $word = New-Object -ComObject Word.Application
    $word.DisplayAlerts = 0
    $word.AutomationSecurity = 3
    foreach ($name in @('Note.doc','Note.docx')) {
        $doc = $word.Documents.Open((Join-Path $dir $name), $false, $true)
        try {
            if ($doc.Content.Text -notmatch 'Document de test RecoverDesk') { throw "Contenu incorrect : $name" }
            "WORD OUVERTURE OK $name"
        } finally { $doc.Close([ref]0) }
    }
} catch { $errors++; "WORD ECHEC : $($_.Exception.Message)" }
finally { if ($word) { try { $word.Quit([ref]0) } catch { Write-Warning $_.Exception.Message } } }

$excel = $null
try {
    $excel = New-Object -ComObject Excel.Application
    $excel.DisplayAlerts = $false
    $excel.AutomationSecurity = 3
    foreach ($name in @('Calcul.xls','Calcul.xlsx','Calcul.xlsm')) {
        $book = $excel.Workbooks.Open((Join-Path $dir $name), 0, $true)
        try {
            if ($book.Worksheets.Item(1).Cells.Item(1,1).Text -ne 'RecoverDesk' -or
                $book.Worksheets.Item(1).Cells.Item(1,2).Text -ne '42') { throw "Contenu incorrect : $name" }
            "EXCEL OUVERTURE OK $name"
        } finally { $book.Close($false) }
    }
} catch { $errors++; "EXCEL ECHEC : $($_.Exception.Message)" }
finally { if ($excel) { try { $excel.Quit() } catch { Write-Warning $_.Exception.Message } } }

$cad = Get-ChildItem 'C:\Program Files\Autodesk' -Directory -Filter 'AutoCAD *' -ErrorAction SilentlyContinue |
    ForEach-Object { Join-Path $_.FullName 'accoreconsole.exe' } |
    Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if ($cad) {
    $session = Join-Path $dir 'cad-verification'
    New-Item -ItemType Directory -Path $session | Out-Null
    $scriptPath = Join-Path $session 'verification.scr'
    $commands = @('(progn (princ "RECOVERDESK-ENTITIES:") (princ (sslength (ssget "_X" ' + [char]39 + '((0 . "LINE"))))) (princ))','_.QUIT','','')
    [IO.File]::WriteAllLines($scriptPath, [string[]]$commands, [Text.Encoding]::ASCII)
    $profile = Join-Path $session 'profile'
    New-Item -ItemType Directory -Path $profile | Out-Null
    $isolation = 'RecoverDeskQA-' + [Guid]::NewGuid().ToString('N').Substring(0,8)
    foreach ($item in @(@('Plan.dwg',2),@('Plan (1).dwg',1))) {
        $name = $item[0]
        $drawing = Join-Path $dir $name
        $out = Join-Path $session ($name + '.log')
        $err = Join-Path $session ($name + '.err')
        $p = Start-Process $cad -ArgumentList ('/i "{0}" /s "{1}" /l en-US /isolate {2} "{3}"' -f $drawing,$scriptPath,$isolation,$profile) -WorkingDirectory $session -WindowStyle Hidden -PassThru -RedirectStandardOutput $out -RedirectStandardError $err
        if (-not $p.WaitForExit(45000)) { $p.Kill(); $errors++; "AUTOCAD DELAI : $name"; continue }
        if (Select-String -LiteralPath $out -Encoding Unicode -SimpleMatch ("RECOVERDESK-ENTITIES:" + $item[1]) -Quiet) {
            "AUTOCAD OUVERTURE OK $name ($($item[1]) entite(s))"
        } else { $errors++; "AUTOCAD ECHEC $name : consultez $out" }
    }
} else { $errors++; 'AUTOCAD console indisponible' }
if ($errors -gt 0) { throw "$errors verification(s) native(s) en echec." }

param([Parameter(Mandatory)][string]$Directory)
$ErrorActionPreference = 'Stop'
if ($env:SAVETRACE_INVESTIGATION -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','User') -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','Machine')) { throw 'Investigation' }
$dir = [IO.Path]::GetFullPath($Directory)
New-Item -ItemType Directory -Path $dir | Out-Null
$word = $excel = $document = $book = $acrobat = $sheet = $null
function Release($object) { if ($null -ne $object -and [Runtime.InteropServices.Marshal]::IsComObject($object)) { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($object) } }
if (-not (Get-Process WINWORD -ErrorAction SilentlyContinue)) {
    try {
        $word = New-Object -ComObject Word.Application
        $word.DisplayAlerts = 0
        $word.AutomationSecurity = 3
        $document = $word.Documents.Add()
        $document.Content.Text = 'Document de test RecoverDesk, cree automatiquement.'
        $document.SaveAs2((Join-Path $dir 'Note.docx'), 16)
        $document.SaveAs2((Join-Path $dir 'Note.doc'), 0)
        $document.ExportAsFixedFormat((Join-Path $dir 'ExportWord.pdf'), 17)
        "WORD version=$($word.Version) fichiers=DOC,DOCX,PDF"
    } catch { "WORD BLOQUE : $($_.Exception.Message)" }
    finally {
        if ($document) { try { $document.Close([ref]0) } catch { Write-Warning $_.Exception.Message } }
        if ($word) { try { $word.Quit([ref]0) } catch { Write-Warning $_.Exception.Message } }
        Release $document
        Release $word
    }
} else { 'WORD BLOQUE : une session utilisateur est deja ouverte.' }
if (-not (Get-Process EXCEL -ErrorAction SilentlyContinue)) {
    try {
        $excel = New-Object -ComObject Excel.Application
        $excel.DisplayAlerts = $false
        $excel.AutomationSecurity = 3
        $book = $excel.Workbooks.Add()
        $sheet = $book.Worksheets.Item(1)
        $sheet.Cells.Item(1,1) = 'RecoverDesk'
        $sheet.Cells.Item(1,2) = '42'
        $book.SaveAs((Join-Path $dir 'Calcul.xlsx'), 51)
        $book.SaveAs((Join-Path $dir 'Calcul.xlsm'), 52)
        $book.SaveAs((Join-Path $dir 'Calcul.xls'), 56)
        "EXCEL version=$($excel.Version) fichiers=XLS,XLSX,XLSM"
    } catch { "EXCEL BLOQUE : $($_.Exception.Message)" }
    finally {
        if ($book) { try { $book.Close($false) } catch { Write-Warning $_.Exception.Message } }
        Release $sheet
        Release $book
        if ($excel) { try { $excel.Quit() } catch { Write-Warning $_.Exception.Message } }
        Release $excel
    }
} else { 'EXCEL BLOQUE : une session utilisateur est deja ouverte.' }
if (Test-Path -LiteralPath (Join-Path $dir 'ExportWord.pdf')) {
    try {
        $acrobat = New-Object -ComObject AcroExch.PDDoc
        if (-not $acrobat.Open((Join-Path $dir 'ExportWord.pdf'))) { throw 'Ouverture PDF refusee' }
        $null = $acrobat.SetInfo('Title', 'RecoverDesk - test Acrobat')
        if (-not $acrobat.Save(1, (Join-Path $dir 'ExportAcrobat.pdf'))) { throw 'Enregistrement PDF refuse' }
        "ACROBAT pages=$($acrobat.GetNumPages()) fichier=ExportAcrobat.pdf"
    } catch { "ACROBAT BLOQUE : $($_.Exception.Message)" }
    finally { if ($acrobat) { $null = $acrobat.Close(); Release $acrobat } }
}
$cad = Get-ChildItem 'C:\Program Files\Autodesk' -Directory -Filter 'AutoCAD *' -ErrorAction SilentlyContinue |
    ForEach-Object { Join-Path $_.FullName 'accoreconsole.exe' } |
    Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if ($cad) {
    $session = Join-Path $dir 'cad-session'
    New-Item -ItemType Directory -Path $session | Out-Null
    $scriptPath = Join-Path $session 'fixture.scr'
    $drawing = Join-Path $dir 'Plan.dwg'
    $commands = @('FILEDIA','0','ISAVEPERCENT','0','ISAVEBAK','1','_.LINE','0,0','10,10','',
        '_.SAVEAS','2018',('"{0}"' -f $drawing),'_.QUIT','_Y','')
    [IO.File]::WriteAllLines($scriptPath, [string[]]$commands, [Text.Encoding]::ASCII)
    $profile = Join-Path $session 'profile'
    New-Item -ItemType Directory -Path $profile | Out-Null
    $out = Join-Path $session 'autocad.log'
    $err = Join-Path $session 'autocad.err'
    $isolation = 'RecoverDeskQA-' + [Guid]::NewGuid().ToString('N').Substring(0,8)
    $p = Start-Process $cad -ArgumentList ('/s "{0}" /l en-US /isolate {1} "{2}"' -f $scriptPath,$isolation,$profile) -WorkingDirectory $session -WindowStyle Hidden -PassThru -RedirectStandardOutput $out -RedirectStandardError $err
    if (-not $p.WaitForExit(45000)) { $p.Kill(); 'AUTOCAD BLOQUE : delai de la premiere sauvegarde depasse.' }
    elseif (Test-Path -LiteralPath $drawing) {
        $first = (Get-FileHash -LiteralPath $drawing).Hash
        $commands = @('FILEDIA','0','ISAVEPERCENT','0','ISAVEBAK','1','_.LINE','0,10','10,0','','_.QSAVE','_.QUIT','_Y','')
        [IO.File]::WriteAllLines($scriptPath, [string[]]$commands, [Text.Encoding]::ASCII)
        $secondOut = Join-Path $session 'autocad-deuxieme.log'
        $secondErr = Join-Path $session 'autocad-deuxieme.err'
        $p = Start-Process $cad -ArgumentList ('/i "{0}" /s "{1}" /l en-US /isolate {2} "{3}"' -f $drawing,$scriptPath,$isolation,$profile) -WorkingDirectory $session -WindowStyle Hidden -PassThru -RedirectStandardOutput $secondOut -RedirectStandardError $secondErr
        $old = Join-Path $dir 'Plan.bak'
        if (-not $p.WaitForExit(45000)) { $p.Kill(); 'AUTOCAD BLOQUE : delai de la seconde sauvegarde depasse.' }
        elseif ((Test-Path -LiteralPath $old) -and (Get-FileHash -LiteralPath $old).Hash -eq $first) {
            'AUTOCAD fichiers=DWG,BAK empreinte de la revision precedente confirmee'
        } else { "AUTOCAD sauvegarde generee mais empreinte a controler : $secondOut" }
    } else { "AUTOCAD BLOQUE : consultez $out" }
} else { 'AUTOCAD BLOQUE : console non installee.' }
Get-ChildItem -LiteralPath $dir -File | Select-Object Name,Length

# Folienheld-Tests: Verändert die App eine geöffnete Präsentation, ohne dass jemand etwas geändert hat? PowerPoint fragte sonst beim Schließen
# nach dem Speichern. Dazu, wie lange das Lesen bei 60 Folien dauert. Nutzt nur eine selbst erzeugte Testpräsentation.
$o = $PSScriptRoot
function Zeile($t) { Add-Content "$o\ergebnis.txt" $t -Encoding UTF8 }
$script:fehler = 0
function Schritt($was, $tun) {
    $t = [Diagnostics.Stopwatch]::StartNew()
    try { $r = & $tun; $ms = $t.Elapsed.TotalMilliseconds; Zeile ("OK {0}: {1} ({2:0} ms); Datei gilt danach als {3}" -f $was, ($r -join ' '), $ms, $(if ($d) { if ($d.Saved) { 'unverändert' } else { 'GEÄNDERT' } } else { '-' })) }
    catch { $script:fehler++; Zeile ("FEHLER {0}: {1}" -f $was, $_.Exception.GetBaseException().Message) }
}
$datei = "$o\Folienheld-Test Lesen.pptx"; $exe = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\powerpnt.exe').'(default)'; $d = $null
Schritt 'Testpräsentation' {
    Remove-Item $datei -ErrorAction SilentlyContinue
    $a = New-Object -ComObject PowerPoint.Application; $p = $a.Presentations.Add(0)
    foreach ($n in 1..60) { $f = $p.Slides.Add($n, 2); $f.Shapes.Item(1).TextFrame.TextRange.Text = "Testfolie $n"; if ($n -le 30) { $f.NotesPage.Shapes.Placeholders.Item(2).TextFrame.TextRange.Text = "Notiz $n" } }
    $p.Slides.Item(7).SlideShowTransition.Hidden = -1
    $p.SaveAs($datei); $p.Close(); if ($a.Presentations.Count -eq 0) { $a.Quit() }
    $a = $p = $f = $null; [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    for ($i = 0; $i -lt 100 -and (Get-Process POWERPNT -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 100 }
}
Start-Process $exe "`"$datei`""
$app = $null; for ($i = 0; $i -lt 200 -and -not $app; $i++) { try { $app = [Runtime.InteropServices.Marshal]::GetActiveObject('PowerPoint.Application') } catch { Start-Sleep -Milliseconds 100 } }
for ($i = 0; $i -lt 100 -and $app.Presentations.Count -eq 0; $i++) { Start-Sleep -Milliseconds 100 }
$d = $app.ActivePresentation
Schritt 'geöffnet' { "$($d.Name), $($d.Slides.Count) Folien, Referentenansicht eingestellt: $($d.SlideShowSettings.ShowPresenterView)" }
Schritt 'ausgeblendet lesen, 60 Folien' { $w = foreach ($n in 1..60) { if ($d.Slides.Item($n).SlideShowTransition.Hidden) { $n } }; "ausgeblendet: $w" }
Schritt 'HasNotesPage' { "Folie 1: $($d.Slides.Item(1).HasNotesPage), Folie 40: $($d.Slides.Item(40).HasNotesPage)" }
Schritt 'Notizen lesen, nur Folien mit Notizseite' {
    $z = foreach ($n in 1..60) { $f = $d.Slides.Item($n); if ($f.HasNotesPage) { foreach ($s in $f.NotesPage.Shapes) { if ($s.Type -eq 14 -and $s.PlaceholderFormat.Type -eq 2) { $s.TextFrame.TextRange.Text } } } }; "$($z.Count) Notizen, letzte '$($z[-1])'"
}
Schritt 'Bild von Folie 3' { $d.Slides.Item(3).Export("$o\lesen.jpg", 'JPG', 640, 360); $g = (Get-Item "$o\lesen.jpg").Length; Remove-Item "$o\lesen.jpg"; "$g Byte" }
Schritt 'zuletzt gespeichert' { $e = [__ComObject].InvokeMember('Item', 'GetProperty', $null, $d.BuiltInDocumentProperties, @('Last Save Time')); [void][__ComObject].InvokeMember('Value', 'GetProperty', $null, $e, $null) }
Schritt 'Show starten' { [void]$d.SlideShowSettings.Run(); Start-Sleep -Milliseconds 1200; $script:v = $app.SlideShowWindows.Item(1).View; "Folie $($v.Slide.SlideIndex)" }
Schritt 'springen, schwarz, wieder an' { $v.GotoSlide(5); Start-Sleep -Milliseconds 200; $v.State = 3; Start-Sleep -Milliseconds 300; $s = $v.State; $v.State = 1; "Zustand $s, dann $($v.State)" }
Schritt 'springen, während es schwarz ist' { $v.State = 3; Start-Sleep -Milliseconds 200; $v.GotoSlide(8); Start-Sleep -Milliseconds 300; "danach Zustand $($v.State), Folie $($v.Slide.SlideIndex)" }
Schritt 'weiter, während es schwarz ist' { $v.State = 3; Start-Sleep -Milliseconds 200; $v.Next(); Start-Sleep -Milliseconds 300; "danach Zustand $($v.State), Folie $($v.Slide.SlideIndex)" }
Schritt 'Show beenden' { $v.Exit(); Start-Sleep -Milliseconds 500; "Shows $($app.SlideShowWindows.Count)" }
Schritt 'Notizseite auch ohne Notizen lesen' { [void]$d.Slides.Item(40).NotesPage.Shapes.Count; "HasNotesPage Folie 40 danach: $($d.Slides.Item(40).HasNotesPage)" }
$d.Saved = -1; $d.Close(); $d = $null; if ($app.Presentations.Count -eq 0) { $app.Quit() }
$app = $v = $null; [GC]::Collect(); [GC]::WaitForPendingFinalizers()
Remove-Item $datei -ErrorAction SilentlyContinue
Zeile "Nebenwirkungen: $fehler Fehler"

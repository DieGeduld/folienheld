# Folienheld-Tests: Lässt sich PowerPoint auf Windows so steuern wie am Mac? Nutzt nur zwei selbst erzeugte Testpräsentationen.
$o = $PSScriptRoot
function Zeile($t) { Add-Content "$o\ergebnis.txt" $t -Encoding UTF8 }
$script:fehler = 0
function Schritt($was, $tun) {   # jeder Schritt für sich, damit ein Fehler die übrigen nicht verdeckt
    $t = [Diagnostics.Stopwatch]::StartNew()
    try { $r = & $tun; Zeile ("OK {0}: {1} ({2:0} ms)" -f $was, ($r -join ' '), $t.Elapsed.TotalMilliseconds) }
    catch { $script:fehler++; Zeile ("FEHLER {0}: {1}" -f $was, $_.Exception.GetBaseException().Message) }
}
function Soll($ist, $soll, $was) { if ("$ist" -ne "$soll") { throw "$was ist $ist, erwartet $soll" } }
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
$farben = @{ 1 = 'blau', 0, 0, 200; 2 = 'grün', 0, 150, 0; 3 = 'rot', 200, 0, 0; 4 = 'orange', 230, 140, 0; 5 = 'violett', 120, 0, 160; 6 = 'grau', 90, 90, 90; 0 = 'schwarz', 0, 0, 0 }
function Folienfarbe {   # welche Testfolie wirklich zu sehen ist: ein einzelner Bildpunkt unten links
    $b = New-Object Drawing.Bitmap 1, 1; $g = [Drawing.Graphics]::FromImage($b); $s = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    $g.CopyFromScreen([int]($s.Width * 0.1), [int]($s.Height * 0.9), 0, 0, $b.Size); $c = $b.GetPixel(0, 0); $g.Dispose(); $b.Dispose()
    foreach ($k in $farben.Keys) { $f = $farben[$k]; if ([math]::Abs($c.R - $f[1]) + [math]::Abs($c.G - $f[2]) + [math]::Abs($c.B - $f[3]) -lt 45) { return $k } }
    "fremd($($c.R),$($c.G),$($c.B))"
}
function Sichtbar($soll, $grenze = 2500) {   # wartet, bis die erwartete Folie auf dem Bildschirm steht
    $t = [Diagnostics.Stopwatch]::StartNew()
    do { $ist = Folienfarbe; if ("$ist" -eq "$soll") { return "sichtbar nach {0:0} ms" -f $t.Elapsed.TotalMilliseconds }; Start-Sleep -Milliseconds 5 } while ($t.ElapsedMilliseconds -lt $grenze)
    "NICHT SICHTBAR (Bildschirm zeigt $ist)"
}

$eins = "$o\Folienheld-Test Übung.pptx"; $zwei = "$o\Folienheld-Test 2.pptx"
Schritt 'Testpräsentationen erzeugen' {
    Remove-Item $eins, $zwei, "$o\bild*.jpg" -ErrorAction SilentlyContinue
    $a = New-Object -ComObject PowerPoint.Application
    foreach ($ziel in $eins, $zwei) {
        $d = $a.Presentations.Add(0)   # ohne Fenster
        foreach ($n in 1..6) {
            $f = $d.Slides.Add($n, 2); $f.FollowMasterBackground = 0; $f.Background.Fill.Solid()
            $f.Background.Fill.ForeColor.RGB = $farben[$n][1] + 256 * $farben[$n][2] + 65536 * $farben[$n][3]
            $f.Shapes.Item(1).TextFrame.TextRange.Text = "Testfolie $n"
            $f.Shapes.Item(2).TextFrame.TextRange.Text = 'Folienheld-Test ohne echte Daten'
            $f.Shapes.Item(2).Height = 120
            $f.NotesPage.Shapes.Placeholders.Item(2).TextFrame.TextRange.Text = "Notiz zu Folie $n`: Übung für Zoë, 3 × 4"
        }
        $f = $d.Slides.Item(2)   # zwei Klickschritte
        foreach ($i in 1, 2) { [void]$f.TimeLine.MainSequence.AddEffect($f.Shapes.Item($i), 10, 0, 1) }
        $d.Slides.Item(5).SlideShowTransition.Hidden = -1
        $d.SaveAs($ziel); $d.Close()
    }
    if ($a.Presentations.Count -eq 0) { $a.Quit() }
    $a = $d = $f = $null; [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    for ($i = 0; $i -lt 100 -and (Get-Process POWERPNT -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 100 }
    "PowerPoint danach wieder zu: $(-not (Get-Process POWERPNT -ErrorAction SilentlyContinue))"
}

# Ab hier wie im Unterricht: Die Präsentation wird normal geöffnet, die App hängt sich an das laufende PowerPoint.
$exe = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\powerpnt.exe').'(default)'
$script:app = $null
Schritt 'an laufendes PowerPoint anhängen' {
    Start-Process $exe "`"$eins`""
    for ($i = 0; $i -lt 300 -and -not $script:app; $i++) { try { $script:app = [Runtime.InteropServices.Marshal]::GetActiveObject('PowerPoint.Application') } catch { Start-Sleep -Milliseconds 100 } }
    if (-not $script:app) { throw 'PowerPoint hat sich in 30 s nicht angemeldet' }
    "Version $($app.Version)"
}
if (-not $app) { exit 1 }
Schritt 'geöffnete Präsentation lesen' {
    for ($i = 0; $i -lt 100 -and $app.Presentations.Count -eq 0; $i++) { Start-Sleep -Milliseconds 100 }
    $script:d = $app.ActivePresentation; Soll $d.Name 'Folienheld-Test Übung.pptx' 'Name'; Soll $d.Slides.Count 6 'Folienzahl'
    "$($d.Name), $($d.Slides.Count) Folien, Geschützte Ansicht: $($app.ProtectedViewWindows.Count)"
}
if (-not $d) { exit 1 }
Schritt 'Notizen, ausgeblendet, Klickschritte' {
    $r = foreach ($n in 1..6) { $f = $d.Slides.Item($n); [pscustomobject]@{ N = $n; Weg = [bool]$f.SlideShowTransition.Hidden; Klicks = $f.PrintSteps - 1
        Notiz = ($f.NotesPage.Shapes | Where-Object { $_.Type -eq 14 -and $_.PlaceholderFormat.Type -eq 2 } | ForEach-Object { $_.TextFrame.TextRange.Text }) -join '' } }
    Soll ($r[2].Notiz) 'Notiz zu Folie 3: Übung für Zoë, 3 × 4' 'Notiz'
    Soll (($r | Where-Object Weg).N) 5 'ausgeblendete Folie'; Soll $r[1].Klicks 2 'Klickschritte auf Folie 2'
    'Notizen mit Umlauten richtig, Folie 5 ausgeblendet, Folie 2 mit 2 Klicks'
}
Schritt 'Folienbilder 1280 x 720' {
    $ms = foreach ($n in 1..6) { $t = [Diagnostics.Stopwatch]::StartNew(); $d.Slides.Item($n).Export("$o\bild$n.jpg", 'JPG', 1280, 720); $t.Elapsed.TotalMilliseconds }
    $g = (Get-ChildItem "$o\bild*.jpg" | Measure-Object Length -Average); Soll $g.Count 6 'Zahl der Bilder'
    $b = [Drawing.Image]::FromFile("$o\bild2.jpg"); $m = "$($b.Width) x $($b.Height)"; $b.Dispose(); Soll $m '1280 x 720' 'Größe'
    '{0} Bilder, im Mittel {1:0} KB und {2:0} ms, längstes {3:0} ms' -f $g.Count, ($g.Average / 1KB), ($ms | Measure-Object -Average).Average, ($ms | Measure-Object -Maximum).Maximum
}
Schritt 'Show starten' {
    try { $d.SlideShowSettings.ShowPresenterView = -1 } catch { Zeile "   Referentenansicht abgelehnt: $($_.Exception.Message)" }
    [void]$d.SlideShowSettings.Run()
    $script:v = $app.SlideShowWindows.Item(1).View
    $s = Sichtbar 1 4000
    if ($s -like 'NICHT*') { $app.SlideShowWindows.Item(1).Activate(); $s = "erst nach Activate(): $(Sichtbar 1 4000) (vorher $s)" }
    Soll $v.CurrentShowPosition 1 'Folie'; $s
}
if (-not $v) { exit 1 }
Schritt 'Show-Fenster' { $w = $app.SlideShowWindows.Item(1); "links $($w.Left) oben $($w.Top) breit $($w.Width) hoch $($w.Height) Punkte, aktiv $([bool]$w.Active)" }
Schritt 'direkt springen auf 4' { $v.GotoSlide(4); $s = Sichtbar 4; Soll $v.CurrentShowPosition 4 'Folie'; $s }
Schritt 'springen auf 2, Klickschritte' {
    $v.GotoSlide(2); $s = Sichtbar 2; Soll $v.GetClickCount() 2 'Klickzahl'; Soll $v.GetClickIndex() 0 'Klickstand'
    $v.Next(); Start-Sleep -Milliseconds 600; Soll $v.GetClickIndex() 1 'Klickstand nach 1x weiter'
    $v.Next(); Start-Sleep -Milliseconds 600; Soll $v.GetClickIndex() 2 'Klickstand nach 2x weiter'; Soll $v.CurrentShowPosition 2 'Folie'
    $v.Next(); $z = Sichtbar 3; Soll $v.CurrentShowPosition 3 'Folie'; "Sprung $s, zwei Klicks gezählt, dann Folie 3 $z"
}
Schritt 'zurück' { $v.Previous(); Sichtbar 2; Soll $v.CurrentShowPosition 2 'Folie' }
Schritt 'ausgeblendete Folie überspringen' { $v.GotoSlide(4); [void](Sichtbar 4); $v.Next(); $s = Sichtbar 6; Soll $v.CurrentShowPosition 6 'Folie'; "von 4 auf 6 $s" }
Schritt 'ausgeblendete Folie gezielt zeigen' { $v.GotoSlide(5); $s = Sichtbar 5; Soll $v.CurrentShowPosition 5 'Folie'; $s }
Schritt 'schwarz' { $v.State = 3; $s = Sichtbar 0; Soll $v.State 3 'Zustand'; $s }
Schritt 'wieder an' { $v.State = 1; $s = Sichtbar 5; Soll $v.State 1 'Zustand'; $s }
Schritt 'Zustand 50-mal lesen' {
    $t = [Diagnostics.Stopwatch]::StartNew(); foreach ($i in 1..50) { $x = $app.SlideShowWindows.Count; $x = $v.CurrentShowPosition; $x = $v.GetClickIndex(); $x = $v.State }
    'je Abfrage {0:0.0} ms' -f ($t.Elapsed.TotalMilliseconds / 50)
}
Schritt 'Folienbild während der Show' { $d.Slides.Item(3).Export("$o\waehrend.jpg", 'JPG', 1280, 720); Remove-Item "$o\waehrend.jpg"; $s = Sichtbar 5; "Show unverändert: $s" }
Schritt 'Show beenden' { $v.Exit(); Start-Sleep -Milliseconds 500; Soll $app.SlideShowWindows.Count 0 'Zahl der Shows' ; 'zu' }
Schritt 'zweite Präsentation öffnen und die erste, nicht aktive starten' {
    $script:e = $app.Presentations.Open($zwei); Soll $app.ActivePresentation.Name 'Folienheld-Test 2.pptx' 'aktive Präsentation'
    [void]$app.Presentations.Item('Folienheld-Test Übung.pptx').SlideShowSettings.Run(); $s = Sichtbar 1 4000
    Soll $app.SlideShowWindows.Item(1).Presentation.Name 'Folienheld-Test Übung.pptx' 'laufende Show'; $app.SlideShowWindows.Item(1).View.Exit(); $s
}
Schritt 'PowerPoint schließen' {   # nur wenn ausschließlich die eigenen Testpräsentationen offen sind
    $fremd = @(foreach ($i in 1..$app.Presentations.Count) { $app.Presentations.Item($i).Name }) | Where-Object { $_ -notlike 'Folienheld-Test*' }
    if ($fremd) { throw 'Es ist noch etwas anderes offen, deshalb nichts geschlossen.' }
    foreach ($i in 1..$app.Presentations.Count) { $app.Presentations.Item($i).Saved = -1 }
    $app.Quit(); $script:v = $script:d = $script:e = $script:app = $null; [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    for ($i = 0; $i -lt 100 -and (Get-Process POWERPNT -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 100 }
    "zu: $(-not (Get-Process POWERPNT -ErrorAction SilentlyContinue))"
}
Zeile "PowerPoint-Prüfung: $fehler Fehler"

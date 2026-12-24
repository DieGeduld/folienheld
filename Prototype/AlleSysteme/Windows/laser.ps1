# Folienheld-Tests: Laserpunkt vom Handy über einer laufenden PowerPoint-Show, gezeichnet mit Bordmitteln von Windows statt mit der Probe.
# -Hand kommt von Laserpointer-Test.cmd: sucht das Handy im Netz und läuft, bis Esc die Show beendet, höchstens 30 Minuten. Ohne -Hand ist es die Prüfung über
# lauf.ps1: Der Mac spielt das Handy, und Bildpunkte zeigen, ob der Punkt an der richtigen Stelle über der Show liegt.
# -Bluetooth nimmt nur Bluetooth und nie das WLAN, damit klar ist, was gemessen wird. Das geht nur mit einem echten iPhone.
param([switch]$Hand, [switch]$Bluetooth)
$o = $PSScriptRoot
. "$o\gemeinsam.ps1"
trap { Zeile "FEHLER in Zeile $($_.InvocationInfo.ScriptLineNumber): $_"; exit 1 }
if ($Bluetooth) { . "$o\funk.ps1"; if (-not (FunkAn)) { Zeile 'Bitte Bluetooth an diesem PC einschalten, dann noch einmal starten.'; exit 1 } }
if (Get-Process POWERPNT -ErrorAction SilentlyContinue) { Zeile 'Bitte erst PowerPoint schließen, dann noch einmal starten.'; exit 1 }
Add-Type -AssemblyName PresentationFramework, System.Drawing, System.Windows.Forms
$win = Add-Type -Namespace Folienheld -Name Fenster -PassThru -MemberDefinition @'
[DllImport("dwmapi.dll")] public static extern int DwmFlush();
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string klasse, string titel);
[DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr fenster);
[DllImport("user32.dll")] public static extern void mouse_event(uint art, int x, int y, uint daten, IntPtr mehr);
'@

# Der Punkt ist ein kleines durchsichtiges Fenster, das sich bewegt. Aussehen, Größe, Gleiten (50 ms) und Verschwinden (1 s) wie in Overlay.cs.
$breit = [Windows.SystemParameters]::PrimaryScreenWidth; $hoch = [Windows.SystemParameters]::PrimaryScreenHeight
$feld = [math]::Min($breit / 16, $hoch / 9); $r = 9 * $feld * 0.011
$ringe = foreach ($k in @((2.4, 0.15, 'Red'), (1.6, 0.3, 'Red'), (1, 1, 'Red'), (0.35, 0.8, 'White'))) { "<Ellipse Width='$(2 * $r * $k[0])' Height='$(2 * $r * $k[0])' Opacity='$($k[1])' Fill='$($k[2])'/>" }
$punkt = [Windows.Markup.XamlReader]::Parse("<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' WindowStyle='None' AllowsTransparency='True' Background='Transparent' ResizeMode='NoResize' ShowInTaskbar='False' ShowActivated='False' Width='$(4.8 * $r)' Height='$(4.8 * $r)'><Grid>$ringe</Grid></Window>")
$von = $nach = $null; $seit = $uhr::StartNew()
function Ort { if ($null -eq $von) { $nach } else { $von + ($nach - $von) * [math]::Min(1, $seit.Elapsed.TotalMilliseconds / 50) } }
function Weg { $script:von = $script:nach = $null; $punkt.Hide() }
function Zeichne {   # einmal je Bild, das der Bildschirm zeigt
    if ($nach -and $seit.ElapsedMilliseconds -gt 1000) { Weg }   # nichts mehr gekommen: Punkt nie stehen lassen
    if ($nach) {
        $p = Ort; $punkt.Left = $p.X - $punkt.Width / 2; $punkt.Top = $p.Y - $punkt.Height / 2
        if (-not $punkt.IsVisible) { $punkt.Topmost = $false; $punkt.Topmost = $true; $punkt.Show() }   # neu nach vorn, auch vor die Show
    }
    $punkt.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::Background, [Action]{})
    [void]$win::DwmFlush()
}
function Farben {   # Bildschirm dort, wo der Punkt sein muss: im Rot, im weißen Kern, daneben auf der Folie
    $k = [Windows.Forms.Screen]::PrimaryScreen.Bounds.Width / $breit; $b = New-Object Drawing.Bitmap 160, 160; $g = [Drawing.Graphics]::FromImage($b)
    $g.CopyFromScreen([int]($ziel.X * $k) - 80, [int]($ziel.Y * $k) - 80, 0, 0, $b.Size); $g.Dispose()
    if ($nach) { $b.Save("$o\punkt.png") }
    foreach ($x in 0.7, 0, 3.5) { $c = $b.GetPixel(80 + [int]($x * $r * $k), 80); "$($c.R),$($c.G),$($c.B)" }
    $b.Dispose()
}

function Laeuft { try { $app.SlideShowWindows.Count -gt 0 } catch { $false } }
function Sende([byte]$art, [byte[]]$inhalt) { $a = Rahmen $art $inhalt; $s.Write($a, 0, $a.Length) }
function Bild($n) { $gesendet[$n] = $uhr::StartNew(); Sende 4 ($null8 + [byte]$n + [IO.File]::ReadAllBytes("$o\laser$n.jpg")) }
function Finde {   # letzte Adresse, Bonjour, Hotspot. Bei der Prüfung nur der Mac, damit ein offenes iPhone nicht stört
    if ($Bluetooth) { return VerbindeFunk 1 }
    $netze = @(Netze | Where-Object Gateway)
    if (-not $Hand) { return Verbinde $netze[0].Gateway 1 }
    if ($letzte) { try { return Verbinde $letzte 1 700 } catch { } }
    foreach ($netz in $netze) {
        $t = Suche $netz '_fh-probe' 900
        foreach ($ip in @($t.Von; $netz.Gateway) | Where-Object { $_ }) { try { $c = Verbinde $ip 1 700; $script:letzte = $ip; return $c } catch { } }
    }
}

$app = New-Object -ComObject PowerPoint.Application
$d = $app.Presentations.Add()   # nie gespeichert, erscheint also nicht unter „Zuletzt verwendet“
$grund = 232, 240, 250; $bildbreite = if ($Bluetooth) { 640 } else { 1280 }   # Bluetooth ist viel langsamer
try {
    $d.SlideMaster.Background.Fill.ForeColor.RGB = $grund[0] + 256 * $grund[1] + 65536 * $grund[2]
    $texte = "Laserpointer-Test$(if ($Bluetooth) { ' über Bluetooth' })`rAm iPhone Folienheld-Probe öffnen, nach dem Verbinden kreist der Punkt 3 s von selbst`rDann Finger kurz auf der Folie halten und bewegen`rEsc am PC beendet den Test",
        "Zielen`rDieses Wort unterstreichen: Photosynthese`rEine Zahl einkreisen: 17   42   99`rVon links nach rechts und schnell zurück",
        "Weiter und Zurück`rDie großen Tasten am iPhone blättern in PowerPoint`rDer Punkt muss beim Loslassen sofort verschwinden`rDas ist die letzte Folie"
    foreach ($n in 1..$texte.Count) {
        $f = $d.Slides.Add($n, 2); $f.Shapes.Item(1).TextFrame.TextRange.Text, $f.Shapes.Item(2).TextFrame.TextRange.Text = $texte[$n - 1] -split "`r", 2
        $f.Export("$o\laser$n.jpg", 'JPG', $bildbreite, $bildbreite * 9 / 16)
    }
    [void]$d.SlideShowSettings.Run(); $v = $app.SlideShowWindows.Item(1).View
    # Von selbst bliebe die Show hinter dem Programm, das gerade vorn ist. Windows erlaubt den Wechsel nur nach einer Eingabe, daher die Mausbewegung um 0.
    $win::mouse_event(1, 0, 0, 0, [IntPtr]::Zero); [void]$win::SetForegroundWindow($win::FindWindow('screenClass', [NullString]::Value))
    $nach = New-Object Windows.Point -1000, -1000; $seit.Restart(); foreach ($i in 1..5) { Zeichne }; Weg   # Fenster vorab anlegen, sonst kommt der erste Punkt 0,3 s zu spät
    $letzte = $woran = $null; $fertig = $false; $ende = $uhr::StartNew(); $grenze = if ($Hand) { 1800 } else { 40 }; $null8 = [byte[]](,0 * 8)
    $punkte = 0; $xs = @(); $ys = @()
    while (-not $fertig -and (Laeuft) -and $ende.Elapsed.TotalSeconds -lt $grenze) {
        $c = try { Finde } catch { if (-not $Hand) { throw }; if ("$_" -ne $woran) { $woran = "$_"; Zeile $woran } }   # von Hand weitersuchen, auch wenn das WLAN gerade wechselt
        if (-not $c) { Start-Sleep -Milliseconds 200; continue }
        Zeile "Verbunden mit $($c.Wer)$(if ($Bluetooth) { ' nach {0:0} ms, davon Suche {1:0} ms' -f $c.Ms, $c.Suche })"
        try {
            $s = $c.Strom; $s.ReadTimeout = 4000; $folie = 0; $gesendet = @{}
            if (-not $Bluetooth) { foreach ($n in 1..$texte.Count) { Bild $n } }   # über Bluetooth erst, wenn die Folie dran ist
            elseif (-not $Hand) { Sende 10 0 }   # das iPhone soll den Punkt kreisen lassen, auch wenn es das schon getan hat
            $gehoert = $uhr::StartNew(); $schlag = $uhr::StartNew(); $blick = $uhr::StartNew()
            while (-not $fertig -and $ende.Elapsed.TotalSeconds -lt $grenze) {
                if ($schlag.ElapsedMilliseconds -ge $(if ($Bluetooth) { 1000 } elseif ($nach) { 30 } else { 100 })) { $schlag.Restart(); Sende 2 $null8 }   # hält den WLAN-Adapter wach
                while ($c.Zu.Available) {   # alles Angekommene auf einmal, sonst hinkt der Punkt immer weiter hinterher
                    $m = LiesRahmen $s; $b = $m.Inhalt; $gehoert.Restart()
                    switch ($m.Art) {
                        2 { Sende 3 $b }
                        5 { Zeile ('Bild von Folie {0} nach {1:0} ms auf dem Handy' -f $b[8], $gesendet[[int]$b[8]].Elapsed.TotalMilliseconds) }
                        7 {
                            Sende 8 $b[0..7]; $punkte++
                            $x = [BitConverter]::ToSingle([byte[]]$b[11..8], 0); $y = [BitConverter]::ToSingle([byte[]]$b[15..12], 0)
                            if ($x -ge 0 -and $x -le 1 -and $y -ge 0 -and $y -le 1) {
                                $von = if ($nach) { Ort }; $seit.Restart()
                                $nach = $ziel = New-Object Windows.Point ($breit / 2 + ($x - 0.5) * 16 * $feld), ($hoch / 2 + ($y - 0.5) * 9 * $feld)
                                if (-not $Hand) { $xs += $x; $ys += $y }
                            } else { Weg }   # Finger neben der Folie
                        }
                        9 {
                            if (-not $Hand) { foreach ($i in 1..12) { Zeichne }; $an = Farben }
                            Weg
                            if (-not $Hand) { foreach ($i in 1..12) { Zeichne }; $aus = Farben }
                        }
                        10 { if ($b[0]) { if ($v.CurrentShowPosition -gt 1) { $v.Previous() } } elseif ($v.CurrentShowPosition -lt $texte.Count) { $v.Next() }; $folie = 0 }
                        11 { $text = [Text.Encoding]::UTF8.GetString($b); Zeile "Handy meldet: $text"; if (-not $Hand -and $text -like 'Laserpointer gemessen*') { $fertig = $true } }
                    }
                }
                if ($gehoert.ElapsedMilliseconds -gt 4000) { throw '4 s nichts gehört' }
                if (-not $folie -or $blick.ElapsedMilliseconds -gt 300) {
                    $blick.Restart(); if (-not (Laeuft)) { $fertig = $true; continue }
                    try { $jetzt = $v.CurrentShowPosition } catch { $jetzt = $folie }   # nach der letzten Folie gibt es keine Nummer
                    if ($jetzt -ne $folie) { $folie = $jetzt; if (-not $gesendet[$folie]) { Bild $folie }; Sende 6 $folie }
                }
                Zeichne
            }
        } catch { Zeile "Verbindung beendet: $($_.Exception.GetBaseException().Message)" } finally { Weg; $c.Zu.Close() }
    }
    if (-not $Hand) {
        $m = { param($w) $w = $w | Measure-Object -Minimum -Maximum; '{0:0.00} bis {1:0.00}' -f $w.Minimum, $w.Maximum }
        Zeile "$punkte Laserpunkte, x $(& $m $xs), y $(& $m $ys) (soll beides 0,20 bis 0,80)"
        $soll = $grund -join ','
        $gut = $an[0] -eq '255,0,0' -and $an[1] -eq '255,204,204' -and $an[2] -eq $soll -and -not ($aus -ne $soll)
        Zeile "$(if ($gut) { 'OK' } else { 'FEHLER' }) Punkt über der Show: Rot $($an[0]), Kern $($an[1]), Folie daneben $($an[2]); nach dem Loslassen $($aus -join ' / ')"
    }
} finally {   # nur die eigene Präsentation schließen; PowerPoint nur, wenn dann nichts mehr offen ist
    $punkt.Close(); Remove-Item "$o\laser?.jpg" -ErrorAction SilentlyContinue
    try { if (Laeuft) { $v.Exit() }; $d.Saved = -1; $d.Close(); if ($app.Presentations.Count + $app.ProtectedViewWindows.Count -eq 0) { $app.Quit() } } catch { }
}

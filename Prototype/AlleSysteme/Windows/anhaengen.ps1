# Folienheld-Tests: Fragen zu PowerPoint, die für die Windows-App noch offen waren. Nutzt nur eine selbst erzeugte Testpräsentation.
$o = $PSScriptRoot
function Zeile($t) { Add-Content "$o\ergebnis.txt" $t -Encoding UTF8 }
$script:fehler = 0
function Schritt($was, $tun) {
    $t = [Diagnostics.Stopwatch]::StartNew()
    try { $r = & $tun; Zeile ("OK {0}: {1} ({2:0} ms)" -f $was, ($r -join ' '), $t.Elapsed.TotalMilliseconds) }
    catch { $script:fehler++; Zeile ("FEHLER {0}: {1}" -f $was, $_.Exception.GetBaseException().Message) }
}
$win = Add-Type -Namespace Folienheld -Name Fenster2 -PassThru -MemberDefinition @'
[DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
[DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr w);
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr w, out uint p);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string klasse, string titel);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr w, System.Text.StringBuilder s, int n);
[DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr w, int[] r);
[DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr w);
[DllImport("user32.dll")] public static extern void mouse_event(uint art, int x, int y, uint daten, IntPtr mehr);
'@
$leer = [NullString]::Value
function Vorn { $p = [uint32]0; [void]$win::GetWindowThreadProcessId($win::GetForegroundWindow(), [ref]$p); try { (Get-Process -Id $p -ErrorAction Stop).ProcessName } catch { 'niemand' } }
function Rahmenfenster { $win::FindWindow('PPTFrameClass', $leer) }
function Angemeldet { try { [Runtime.InteropServices.Marshal]::GetActiveObject('PowerPoint.Application') } catch { $null } }
function Weg($sekunden) { $t = [Diagnostics.Stopwatch]::StartNew(); while ((Get-Process POWERPNT -ErrorAction SilentlyContinue) -and $t.Elapsed.TotalSeconds -lt $sekunden) { Start-Sleep -Milliseconds 100 }; if (Get-Process POWERPNT -ErrorAction SilentlyContinue) { "läuft nach $sekunden s noch" } else { 'beendet nach {0:0.0} s' -f $t.Elapsed.TotalSeconds } }
function Raeume { [GC]::Collect(); [GC]::WaitForPendingFinalizers(); [GC]::Collect() }
function Versuch($tun) { try { "$(& $tun)" } catch { "Fehler 0x{0:X8}" -f $_.Exception.GetBaseException().HResult } }
$datei = "$o\Folienheld-Test Anhaengen.pptx"; $exe = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\powerpnt.exe').'(default)'

Schritt 'Testpräsentation' {
    Remove-Item $datei -ErrorAction SilentlyContinue
    $a = New-Object -ComObject PowerPoint.Application; $d = $a.Presentations.Add(0)
    foreach ($n in 1..3) { $f = $d.Slides.Add($n, 2); $f.Shapes.Item(1).TextFrame.TextRange.Text = "Testfolie $n" }
    $d.SaveAs($datei); $d.Close(); if ($a.Presentations.Count -eq 0) { $a.Quit() }
    $a = $d = $f = $null; Raeume; Weg 10
}
if (Get-Process POWERPNT -ErrorAction SilentlyContinue) { Zeile 'PowerPoint ist nicht zu, Abbruch.'; exit 1 }

Schritt 'anhängen, solange PowerPoint vorn ist' {
    Start-Process $exe "`"$datei`""
    $t = [Diagnostics.Stopwatch]::StartNew(); $erst = $null; $da = $null; $vorn = @()
    while ($t.Elapsed.TotalSeconds -lt 14) {
        $f = Rahmenfenster
        if ($f -ne [IntPtr]::Zero) {
            if (-not $da) { $da = $t.Elapsed.TotalSeconds }
            if ((Vorn) -ne 'POWERPNT') { $win::mouse_event(1, 0, 0, 0, [IntPtr]::Zero); [void]$win::SetForegroundWindow($f) }
        }
        $wer = Vorn; if ($vorn[-1] -ne $wer) { $vorn += $wer }
        if (-not $erst -and ($x = Angemeldet)) { $erst = $t.Elapsed.TotalSeconds; $x = $null }
        Start-Sleep -Milliseconds 100
    }
    Raeume
    "Fenster nach {0:0.0} s, vorn war: {1}, angemeldet {2}" -f $da, ($vorn -join ' > '), $(if ($erst) { 'nach {0:0.0} s' -f $erst } else { 'in 14 s NICHT' })
}
Schritt 'New-Object statt GetActiveObject' {
    $vorher = @(Get-Process POWERPNT).Id
    $script:app = New-Object -ComObject PowerPoint.Application
    "dieselbe Instanz: $((@(Get-Process POWERPNT).Id -join ',') -eq ($vorher -join ',')), Präsentationen $($app.Presentations.Count), aktiv $($app.ActivePresentation.Name); jetzt über GetActiveObject: $([bool](Angemeldet))"
}
if (-not $app) { exit 1 }
$d = $app.ActivePresentation
Schritt 'Seitengröße' { "$($d.PageSetup.SlideWidth) x $($d.PageSetup.SlideHeight)" }
Schritt 'zuletzt gespeichert' {
    $lies = { $p = $d.BuiltInDocumentProperties; $e = [__ComObject].InvokeMember('Item', 'GetProperty', $null, $p, @('Last Save Time')); [__ComObject].InvokeMember('Value', 'GetProperty', $null, $e, $null) }
    $eins = & $lies; Start-Sleep -Milliseconds 1200; $d.Slides.Item(1).Shapes.Item(1).TextFrame.TextRange.Text = 'geändert'
    $offen = "$($d.Saved)"; $d.Save(); $zwei = & $lies
    "vorher $($eins.ToString('HH:mm:ss')), nach dem Speichern $($zwei.ToString('HH:mm:ss')), Datei $((Get-Item $datei).LastWriteTime.ToString('HH:mm:ss')), Saved bei Änderung $offen, FullName ist der Pfad: $($d.FullName -eq $datei)"
}
Schritt 'nie gespeicherte Präsentation' {
    $n = $app.Presentations.Add(); [void]$n.Slides.Add(1, 2)
    $r = "Name '$($n.Name)', FullName '$($n.FullName)', Path '$($n.Path)', zuletzt gespeichert: $(Versuch { $p = $n.BuiltInDocumentProperties; $e = [__ComObject].InvokeMember('Item', 'GetProperty', $null, $p, @('Last Save Time')); [__ComObject].InvokeMember('Value', 'GetProperty', $null, $e, $null) })"
    $n.Saved = -1; $n.Close(); $r
}
Schritt 'Fenster der Show' {
    [void]$d.SlideShowSettings.Run(); Start-Sleep -Milliseconds 1500
    $w = $app.SlideShowWindows.Item(1); $h = [IntPtr][long]$w.HWND; $s = New-Object Text.StringBuilder 100; [void]$win::GetClassName($h, $s, 100); $r = New-Object int[] 4; [void]$win::GetWindowRect($h, $r)
    "HWND-Klasse $s, gleich FindWindow: $($h -eq $win::FindWindow('screenClass', $leer)), Rechteck $($r -join ','), vorn: $(Vorn)"
}
Schritt 'nach der letzten Folie' {
    $v = $app.SlideShowWindows.Item(1).View
    $l = { "State $(Versuch { $v.State }), Position $(Versuch { $v.CurrentShowPosition }), Slide $(Versuch { $v.Slide.SlideIndex }), Klick $(Versuch { $v.GetClickIndex() })/$(Versuch { $v.GetClickCount() }), Shows $($app.SlideShowWindows.Count)" }
    $r = @("auf 2: $($v.GotoSlide(2); Start-Sleep -Milliseconds 400; & $l)"); $r += "auf 3: $($v.GotoSlide(3); Start-Sleep -Milliseconds 400; & $l)"
    $r += "danach: $($v.Next(); Start-Sleep -Milliseconds 700; & $l)"; $r += "zurück: $($v.Previous(); Start-Sleep -Milliseconds 700; & $l)"
    $v.Next(); Start-Sleep -Milliseconds 500; $r += "zweimal weiter: $(Versuch { $v.Next(); 'ging' }); Start-Sleep -Milliseconds 700; Shows $($app.SlideShowWindows.Count)"; $r -join ' | '
}
Schritt 'Show ist zu' { if ($app.SlideShowWindows.Count) { $app.SlideShowWindows.Item(1).View.Exit() }; Start-Sleep -Milliseconds 400; "Shows $($app.SlideShowWindows.Count)" }
$d.Saved = -1; $d = $null; Raeume
Schritt 'Fenster schließen, während wir PowerPoint noch halten' {
    [void](Get-Process POWERPNT).CloseMainWindow(); $r = Weg 6
    $f = Rahmenfenster; "$r; Fenster da: $($f -ne [IntPtr]::Zero -and $win::IsWindowVisible($f)), Präsentationen $(Versuch { $app.Presentations.Count }), Visible $(Versuch { $app.Visible })"
}
Schritt 'nach dem Freigeben' { $script:app = $null; Raeume; Weg 10 }
if (Get-Process POWERPNT -ErrorAction SilentlyContinue) { Zeile 'PowerPoint läuft noch, weitere Schritte ausgelassen.'; exit 1 }
Schritt 'geschützte Ansicht' {
    Set-Content -Path $datei -Stream Zone.Identifier -Value "[ZoneTransfer]`r`nZoneId=3"
    Start-Process $exe "`"$datei`""
    $t = [Diagnostics.Stopwatch]::StartNew(); while ((Rahmenfenster) -eq [IntPtr]::Zero -and $t.Elapsed.TotalSeconds -lt 15) { Start-Sleep -Milliseconds 100 }; Start-Sleep -Seconds 3
    $a = New-Object -ComObject PowerPoint.Application
    $r = "Präsentationen $($a.Presentations.Count), geschützt $($a.ProtectedViewWindows.Count), aktiv: $(Versuch { $a.ActivePresentation.Name })"
    foreach ($i in $a.ProtectedViewWindows.Count..1) { if ($i -ge 1) { [void]$a.ProtectedViewWindows.Item($i).Close() } }
    "$r; danach ohne Präsentation, aktiv: $(Versuch { $a.ActivePresentation.Name }), Fenster da: $((Rahmenfenster) -ne [IntPtr]::Zero)"
    if ($a.Presentations.Count -eq 0) { $a.Quit() }; $a = $null
}
Raeume; Zeile "PowerPoint am Ende: $(Weg 10)"
Remove-Item $datei -ErrorAction SilentlyContinue
Zeile "Offene Fragen: $fehler Fehler"

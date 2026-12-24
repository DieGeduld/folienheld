# Folienheld-Tests: Findet und erreicht Windows ein Handy, ohne Freigabe in der Firewall? Fragt wie Finder.cs und meldet sich an wie Connection.cs.
$o = $PSScriptRoot
. "$o\gemeinsam.ps1"
$netze = Netze
trap { Zeile "FEHLER in Zeile $($_.InvocationInfo.ScriptLineNumber): $_"; exit 1 }
$netze | ForEach-Object { Zeile "Netz: $($_.Name) $($_.Adresse) Gateway $($_.Gateway)" }

$handy = $null
foreach ($netz in $netze) {
    $t = 1..10 | ForEach-Object { Suche $netz '_fh-probe' $(if ($handy -or $_ -eq 1) { 1500 } else { 600 }) }
    if ($t) { $handy = $t[0].Von }
    Zeile "Bonjour über $($netz.Name): $(@($t).Count) von 10 gefunden, $(Reihe $t.Ms), Antwort von $(($t.Von | Select-Object -Unique) -join ',')"
}
$wlan = $netze | Where-Object Gateway | Select-Object -First 1
Zeile "Gegenprobe Bonjour, erfundener Dienst: $(if (Suche $wlan '_fh-nixda' 900) { 'ANTWORT, Prüfung taugt nichts' } else { 'keine Antwort, richtig' })"

foreach ($weg in @(@('Hotspot (Gateway)', $wlan.Gateway), @('über Bonjour gefundene Adresse', $handy))) {
    if (-not $weg[1]) { Zeile "Weg $($weg[0]): keine Adresse"; continue }
    try { $t = 1..10 | ForEach-Object { $v = Verbinde $weg[1] 0; $v.Zu.Close(); $v.Ms }; Zeile "Weg $($weg[0]) $($weg[1]): verbunden und angemeldet, $(Reihe $t)" }
    catch { Zeile "Weg $($weg[0]) $($weg[1]): geht nicht: $($_.Exception.GetBaseException().Message)" }
}

# Dauerhafte Verbindung: Laserpunkte des Handys zurückwerfen, bis es seinen Messwert schickt. Danach Folienbilder senden, falls PowerPoint welche geliefert hat.
$v = Verbinde $(if ($handy) { $handy } else { $wlan.Gateway }) 1; $s = $v.Strom; $s.ReadTimeout = 6000
$ende = $uhr::StartNew(); $laser = 0; $fertig = $false
$takt = $uhr::StartNew(); $abstand = 100; $zeichen = Rahmen 2 ([byte[]](,0 * 8))   # Lebenszeichen wie in Connection.cs: halten den WLAN-Adapter wach
$bilder = @(Get-ChildItem "$o\bild*.jpg" -ErrorAction SilentlyContinue); $gezeigt = 0; $ladezeit = $null
while ($ende.Elapsed.TotalSeconds -lt 20 -and -not ($fertig -and $gezeigt -eq $bilder.Count)) {
    if ($takt.ElapsedMilliseconds -ge $abstand) { $takt.Restart(); $s.Write($zeichen, 0, $zeichen.Length) }
    if (-not $v.Zu.Client.Poll(3000, 'SelectRead')) { continue }
    $r = LiesRahmen $s
    switch ($r.Art) {
        2 { $a = Rahmen 3 $r.Inhalt; $s.Write($a, 0, $a.Length) }
        7 { $a = Rahmen 8 ([byte[]]$r.Inhalt[0..7]); $s.Write($a, 0, $a.Length); $laser++; $abstand = 30 }
        9 { $abstand = 100 }
        5 { $gezeigt++; if ($gezeigt -eq $bilder.Count) { Zeile ("Folienbilder: {0} Stück, {1:0} KB, nach {2:0} ms auf dem Handy" -f $bilder.Count, (($bilder | Measure-Object Length -Sum).Sum / 1KB), $ladezeit.Elapsed.TotalMilliseconds) } }
        11 { $text = [Text.Encoding]::UTF8.GetString($r.Inhalt); Zeile "Handy meldet: $text"
             if ($text -like 'Laserpointer gemessen*') { $fertig = $true; $ladezeit = $uhr::StartNew(); $i = 0
                 foreach ($b in $bilder) { $i++; $a = Rahmen 4 ([byte[]](,0 * 8) + [byte]$i + [IO.File]::ReadAllBytes($b.FullName)); $s.Write($a, 0, $a.Length) } } }
    }
}
Zeile "Sitzung: $laser Laserpunkte zurückgeworfen, $gezeigt von $($bilder.Count) Bildern angekommen, $([math]::Round($ende.Elapsed.TotalSeconds,1)) s ohne Abbruch"
$v.Zu.Close()

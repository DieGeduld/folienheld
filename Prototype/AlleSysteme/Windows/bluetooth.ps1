# Folienheld-Tests: Reicht Bluetooth als Ersatz, wenn es kein gemeinsames WLAN gibt? Braucht ein iPhone in der Nähe, auf dem die Probe offen ist.
$o = $PSScriptRoot
. "$o\gemeinsam.ps1"
. "$o\funk.ps1"
trap { Zeile "FEHLER in Zeile $($_.InvocationInfo.ScriptLineNumber): $($_.Exception.GetBaseException().Message)"; exit 1 }

# Ohne Funk: Was hineingeht, muss in kleinen Stücken unverändert wieder herauskommen
$zuBytes = $puffer.GetMethod('ToArray', [type[]]@((Rt 'Storage.Streams.IBuffer')))
$geklappt = [Threading.Tasks.Task].GetMethod('FromResult').MakeGenericMethod($leStatus).Invoke($null, @($leStatus::Success))
$geklappt = ([WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsAsyncOperation' })[0].MakeGenericMethod($leStatus).Invoke($null, @($geklappt))
$schleife = [pscustomobject]@{ Schlange = New-Object 'Collections.Concurrent.ConcurrentQueue[object]' }
$schleife | Add-Member ScriptMethod WriteValueAsync { param($stueck, $wie) $this.Schlange.Enqueue($zuBytes.Invoke($null, @($stueck))); $geklappt }
$s = [Funkstrom]@{ Merkmal = $schleife; Schlange = $schleife.Schlange; Stueck = 182 }
$inhalt = New-Object byte[] 50000; (New-Object Random 1).NextBytes($inhalt); $a = Rahmen 4 $inhalt; $t = $uhr::StartNew(); $s.Write($a, 0, $a.Length); $m = LiesRahmen $s
Zeile "$(if ($m.Art -eq 4 -and [Linq.Enumerable]::SequenceEqual([byte[]]$m.Inhalt, $inhalt)) { 'OK' } else { 'FEHLER' }) ohne Funk: 50 KB in Stücken von 182 Byte, $([int]$t.ElapsedMilliseconds) ms"

if (-not (FunkAn)) { Zeile 'Bluetooth ist an diesem PC aus.'; exit 1 }
Add-Type -AssemblyName System.Drawing
function Bild($breit) {   # so groß wie eine echte Folie mit Text
    $b = New-Object Drawing.Bitmap $breit, ($breit * 9 / 16); $g = [Drawing.Graphics]::FromImage($b); $g.Clear([Drawing.Color]::White); $g.TextRenderingHint = 'AntiAlias'
    $f = New-Object Drawing.Font 'Segoe UI', ($breit / 40); foreach ($i in 0..8) { $g.DrawString("Testfolie über Bluetooth, Zeile $i, die Folie ist $breit Punkte breit", $f, [Drawing.Brushes]::Black, $breit / 30, $breit / 17 * $i) }
    $m = New-Object IO.MemoryStream; $b.Save($m, [Drawing.Imaging.ImageFormat]::Jpeg); , $m.ToArray()
}

$t = @(1..5 | ForEach-Object { $z = $uhr::StartNew(); try { [void](SucheFunk); $z.Elapsed.TotalMilliseconds } catch { $woran = "$_" } })
Zeile "Suche: $($t.Count) von 5 gefunden, $(Reihe $t) $woran"
foreach ($zugleich in 1, 4) {   # Stücke, die gleichzeitig unterwegs sein dürfen
    $v = VerbindeFunk 1; $s = $v.Strom; $s.Zugleich = $zugleich
    Zeile ("Verbunden nach {0:0} ms, davon Suche {1:0} ms; Stücke von {2} Byte, Signal {3} dBm, kurzer Takt: {4}, Funkkontakt alle {5} ms" -f $v.Ms, $v.Suche, $s.Stueck, $v.Signal, $v.Zu.Wunsch.Status, ($v.Zu.Geraet.GetConnectionParameters().ConnectionInterval * 1.25))
    function Sende([byte]$art, [byte[]]$inhalt) { $a = Rahmen $art $inhalt; $s.Write($a, 0, $a.Length) }
    $bilder = @((Bild 640), (Bild 1280)); $n = 0; $geschickt = $null; $laser = 0
    Sende 10 0   # das Handy soll den Laserpunkt 3 s kreisen lassen
    $ende = $uhr::StartNew(); $schlag = $uhr::StartNew()
    while ($n -lt $bilder.Count + 1 -and $ende.Elapsed.TotalSeconds -lt 25) {
        if ($schlag.ElapsedMilliseconds -gt 1000) { $schlag.Restart(); Sende 2 ([byte[]](,0 * 8)) }
        if (-not $v.Zu.Available) { continue }
        $m = LiesRahmen $s; $weiter = $false
        switch ($m.Art) {
            2 { Sende 3 $m.Inhalt }
            7 { Sende 8 $m.Inhalt[0..7]; $laser++ }
            11 { $text = $utf8.GetString($m.Inhalt); Zeile "Handy meldet: $text"; $weiter = $text -like 'Laserpointer gemessen*' }
            5 { $weiter = $true; Zeile ('Folienbild {0:0} KB nach {1:0} ms auf dem Handy, {2:0} KB/s' -f ($bilder[$n - 1].Length / 1KB), $geschickt.Elapsed.TotalMilliseconds, ($bilder[$n - 1].Length / 1.024 / $geschickt.Elapsed.TotalMilliseconds)) }
        }
        if ($weiter) { $n++; if ($n -le $bilder.Count) { $geschickt = $uhr::StartNew(); Sende 4 ([byte[]](,0 * 8) + [byte]$n + $bilder[$n - 1]) } }   # nacheinander: erst Laser, dann Bild für Bild
    }
    if ($n -le $bilder.Count) { Zeile "ABGEBROCHEN nach $([int]$ende.Elapsed.TotalSeconds) s: $laser Laserpunkte, $([math]::Max(0, $n - 1)) Bilder" }
    $v.Zu.Close()
}

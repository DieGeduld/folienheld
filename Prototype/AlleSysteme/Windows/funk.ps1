# Folienheld-Tests: Verbindung über Bluetooth LE statt WLAN, nur mit Bordmitteln von Windows. VerbindeFunk liefert dasselbe wie Verbinde in
# gemeinsam.ps1, das schon geladen sein muss. Das Gegenstück am Handy ist Probe.iOS/Bluetooth.cs.
Add-Type -AssemblyName System.Runtime.WindowsRuntime, System.Windows.Forms; $post = [Windows.Forms.Application]
function Rt($name) { [type]"Windows.$name,Windows.$($name -replace '\.\w+$'),ContentType=WindowsRuntime" }   # holt einen Typ aus Windows
$dienst, $vomHandy, $zumHandy = 1..3 | ForEach-Object { [guid]"69D7B7A$_-71A1-4936-A86C-DB2846F3F130" }
$leGeraet = Rt 'Devices.Bluetooth.BluetoothLEDevice'; $leTakt = Rt 'Devices.Bluetooth.BluetoothLEPreferredConnectionParameters'
$leSucher = Rt 'Devices.Bluetooth.Advertisement.BluetoothLEAdvertisementWatcher'; $leMerkmal = Rt 'Devices.Bluetooth.GenericAttributeProfile.GattCharacteristic'
$leStatus = Rt 'Devices.Bluetooth.GenericAttributeProfile.GattCommunicationStatus'; $radio = Rt 'Devices.Radios.Radio'
$puffer = [Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions]
$alsAufgabe = ([WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' })[0]
function Aufgabe($vorgang, $art) { $alsAufgabe.MakeGenericMethod($art).Invoke($null, @($vorgang.PSObject.BaseObject)) }   # ohne die Hülle, die PowerShell manchmal darumlegt
function Warte($vorgang, $art, $ms = 5000) { $a = Aufgabe $vorgang $art; if (-not $a.Wait($ms)) { throw "Bluetooth: keine Antwort in $ms ms" }; $a.Result }
function FunkAn { [bool](Warte ($radio::GetRadiosAsync()) ([Collections.Generic.IReadOnlyList[Windows.Devices.Radios.Radio]]) | Where-Object { "$($_.Kind) $($_.State)" -eq 'Bluetooth On' }) }

# Windows meldet Funkereignisse auf eigenen Threads, und dort läuft kein Skriptblock. Ein fertiger Ausdruck legt sie deshalb in eine Warteschlange.
function Fange($quelle, $art, $ereignis, $feld) {
    $schlange = New-Object 'Collections.Concurrent.ConcurrentQueue[object]'; $x = [Linq.Expressions.Expression]
    $melderArt = $art.GetMethod("add_$ereignis").GetParameters()[0].ParameterType
    [Linq.Expressions.ParameterExpression[]]$p = $melderArt.GetMethod('Invoke').GetParameters() | ForEach-Object { $x::Parameter($_.ParameterType) }
    $wert = if ($feld) { $x::Call($puffer.GetMethod('ToArray', [type[]]@((Rt 'Storage.Streams.IBuffer'))), $x::Property($p[1], $feld)) } else { $p[1] }
    [void]$quelle."add_$ereignis"($x::Lambda($melderArt, $x::Call($x::Constant($schlange), $schlange.GetType().GetMethod('Enqueue'), $x::Convert($wert, [object])), $p).Compile())
    , $schlange
}

function SucheFunk($ms = 3000) {   # jedes Mal neu, denn das iPhone wechselt seine Bluetooth-Adresse
    $w = [Activator]::CreateInstance($leSucher); $w.ScanningMode = 'Active'
    [void][Collections.Generic.ICollection[guid]].GetMethod('Add').Invoke($w.AdvertisementFilter.Advertisement.ServiceUuids, @($dienst))   # PowerShell kennt die Methoden dieser Liste nicht
    $gesehen = Fange $w $leSucher 'Received'; $a = $null; $t = $uhr::StartNew(); $w.Start()
    while (-not $gesehen.TryDequeue([ref]$a) -and $t.ElapsedMilliseconds -lt $ms) { Start-Sleep -Milliseconds 5 }
    $w.Stop(); if (-not $a) { throw 'Bluetooth: kein Handy gefunden' }
    $a
}

class Funkstrom {   # für LiesRahmen und Sende dasselbe wie der Datenstrom einer WLAN-Verbindung
    [int]$ReadTimeout = 3000; [int]$Stueck; [int]$Zugleich = 1; $Merkmal; $Schlange; [bool]$Weg
    $Eingang = [Collections.Generic.List[byte]]::new(); $Ausgang = [Collections.Generic.List[byte]]::new(); $Offen = [Collections.Queue]::new()
    [void] Takt() {   # holt Angekommenes ab und schickt weiter, sobald der Funk wieder etwas annimmt
        $p = $null; while ($this.Schlange.TryDequeue([ref]$p)) { $this.Eingang.AddRange([byte[]]$p) }
        while ($this.Offen.Count -and $this.Offen.Peek().IsCompleted) { $a = $this.Offen.Dequeue(); if ($a.IsFaulted -or "$($a.Result)" -ne 'Success') { $this.Weg = $true } }
        while ($this.Ausgang.Count -and $this.Offen.Count -lt $this.Zugleich -and -not $this.Weg) {
            $k = [math]::Min($this.Stueck, $this.Ausgang.Count); $p = $this.Ausgang.GetRange(0, $k).ToArray(); $this.Ausgang.RemoveRange(0, $k)
            $this.Offen.Enqueue((Aufgabe ($this.Merkmal.WriteValueAsync($script:puffer::AsBuffer($p, 0, $k), 'WriteWithoutResponse')) $script:leStatus))
        }
    }
    [bool] Da() {
        $this.Takt()
        if (-not $this.Eingang.Count -and -not $this.Weg) { $script:post::DoEvents(); $this.Takt() }   # Windows stellt Funkereignisse oft erst zu, wenn das Skript sie abholt: bei einem gekoppelten Handy und beim schnellen Wiederverbinden. Warten mit Join(1) täte das auch, dauert aber 16 ms.
        return $this.Eingang.Count -gt 0 -or $this.Weg
    }
    [void] Write([byte[]]$a, [int]$ab, [int]$n) { $this.Ausgang.AddRange([byte[]]$a); $this.Takt() }   # die Skripte senden immer das ganze Feld
    [int] Read([byte[]]$b, [int]$i, [int]$n) {
        $t = [Diagnostics.Stopwatch]::StartNew()
        while (-not $this.Da()) { if ($t.ElapsedMilliseconds -gt $this.ReadTimeout) { throw 'Bluetooth: Handy antwortet nicht' } }
        $k = [math]::Min($n, $this.Eingang.Count); $this.Eingang.CopyTo(0, $b, $i, $k); $this.Eingang.RemoveRange(0, $k); return $k
    }
}

function VerbindeFunk([byte]$sitzung) {
    $t = $uhr::StartNew(); $a = SucheFunk; $gesucht = $t.Elapsed.TotalMilliseconds
    $geraet = Warte ($leGeraet::FromBluetoothAddressAsync($a.BluetoothAddress, $a.BluetoothAddressType)) $leGeraet
    if (-not $geraet) { throw 'Bluetooth: Handy nicht erreichbar' }
    $zu = [pscustomobject]@{ Geraet = $geraet; Dienst = $null; Her = $null; Strom = $null; Wunsch = $null }
    $zu | Add-Member ScriptProperty Available { $this.Strom.Da() }
    $zu | Add-Member ScriptMethod Close {   # abbestellen, damit das Handy es sofort merkt
        try { if ($this.Her) { [void](Warte ($this.Her.WriteClientCharacteristicConfigurationDescriptorAsync('None')) $leStatus 1000) } } catch { }
        if ($this.Dienst) { $this.Dienst.Dispose() }
        $script:halten = $this.Geraet   # nicht schließen: Sonst legt Windows nach einigen Sekunden auf, und das nächste Verbinden dauert über 3 s statt 1 s
    }
    try {
        $zu.Wunsch = $geraet.RequestPreferredConnectionParameters($leTakt::ThroughputOptimized)   # Funkkontakt alle 15 ms statt 30 bis 60
        $r = Warte ($geraet.GetGattServicesForUuidAsync($dienst, 'Uncached')) (Rt 'Devices.Bluetooth.GenericAttributeProfile.GattDeviceServicesResult') 8000
        $zu.Dienst = $r.Services | Select-Object -First 1; if (-not $zu.Dienst) { throw "Bluetooth: Probe nicht gefunden ($($r.Status))" }
        if ("$($zu.Wunsch.Status)" -ne 'Success') { $zu.Wunsch = $geraet.RequestPreferredConnectionParameters($leTakt::ThroughputOptimized) }   # vorher bestand vielleicht noch keine Verbindung
        $m = (Warte ($zu.Dienst.GetCharacteristicsAsync('Uncached')) (Rt 'Devices.Bluetooth.GenericAttributeProfile.GattCharacteristicsResult')).Characteristics
        $zu.Her = $m | Where-Object { $_.Uuid -eq $vomHandy }
        $s = $zu.Strom = [Funkstrom]@{ Merkmal = $m | Where-Object { $_.Uuid -eq $zumHandy }; Schlange = Fange $zu.Her $leMerkmal 'ValueChanged' 'CharacteristicValue'; Stueck = $zu.Dienst.Session.MaxPduSize - 3 }
        $r = Warte ($zu.Her.WriteClientCharacteristicConfigurationDescriptorAsync('Notify')) $leStatus; if ("$r" -ne 'Success') { throw "Bluetooth: Anmeldung abgelehnt ($r)" }
        $h = Rahmen 1 ([byte[]](1, $sitzung) + $utf8.GetBytes('Windows-PC über Bluetooth')); $s.Write($h, 0, $h.Length)
        if ((LiesRahmen $s).Art -ne 1) { throw 'keine Folienheld-Probe' }
    } catch { $zu.Close(); throw }
    [pscustomobject]@{ Ms = $t.Elapsed.TotalMilliseconds; Suche = $gesucht; Signal = $a.RawSignalStrengthInDBm; Strom = $s; Zu = $zu; Wer = 'Handy über Bluetooth' }
}

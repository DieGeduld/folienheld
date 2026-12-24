# Folienheld-Tests: was netz.ps1 und laser.ps1 teilen. Fragt wie Finder.cs, meldet sich an und verpackt Nachrichten wie Connection.cs.
$ErrorActionPreference = 'Stop'
function Zeile($t) { Write-Host $t; Add-Content "$PSScriptRoot\ergebnis.txt" $t -Encoding UTF8 }
$uhr = [Diagnostics.Stopwatch]
$ascii = [Text.Encoding]::ASCII; $utf8 = [Text.Encoding]::UTF8
function Reihe($werte) { $s = @($werte | Sort-Object); if ($s) { 'meist {0:0} ms, höchstens {1:0} ms ({2} Werte)' -f $s[[int][math]::Floor($s.Count / 2)], $s[-1], $s.Count } else { 'keine' } }

function Netze {
    foreach ($n in [Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces()) {
        if ($n.OperationalStatus -ne 'Up' -or $n.NetworkInterfaceType -eq 'Loopback') { continue }
        $p = $n.GetIPProperties()
        foreach ($a in $p.UnicastAddresses) { if ($a.Address.AddressFamily -eq 'InterNetwork' -and "$($a.Address)" -notlike '169.254.*') {
            [pscustomobject]@{ Name = $n.Name; Adresse = $a.Address; Gateway = ($p.GatewayAddresses | Where-Object { $_.Address.AddressFamily -eq 'InterNetwork' } | Select-Object -First 1).Address } } }
    }
}

function Frage($dienst) { [byte[]](0,0,0,0,0,1,0,0,0,0,0,0,$dienst.Length) + $ascii.GetBytes($dienst) + [byte[]](4) + $ascii.GetBytes('_tcp') + [byte[]](5) + $ascii.GetBytes('local') + [byte[]](0,0,12,0x80,1) }
function Suche($netz, $dienst, $grenze) {   # wie Finder.Browse: von einem beliebigen Port aus fragen, alle 300 ms neu
    $udp = New-Object Net.Sockets.UdpClient (New-Object Net.IPEndPoint $netz.Adresse, 0)
    try {
        $udp.Client.SetSocketOption('IP', 'MulticastInterface', $netz.Adresse.GetAddressBytes())
        $udp.Client.ReceiveTimeout = 300
        $f = [byte[]](Frage $dienst); $t = $uhr::StartNew()
        while ($t.ElapsedMilliseconds -lt $grenze) {
            [void]$udp.Send($f, $f.Length, '224.0.0.251', 5353)
            try {
                $wer = New-Object Net.IPEndPoint ([Net.IPAddress]::Any), 0
                $antwort = $udp.Receive([ref]$wer)
                if ($antwort[2] -band 0x80 -and $ascii.GetString($antwort).Contains($dienst)) { return [pscustomobject]@{ Ms = $t.Elapsed.TotalMilliseconds; Von = $wer.Address } }
            } catch [Net.Sockets.SocketException] { }
        }
    } finally { $udp.Close() }
}

function Rahmen([byte]$art, [byte[]]$inhalt) { $l = [BitConverter]::GetBytes([int]$inhalt.Length); [array]::Reverse($l); [byte[]]($l + $art + $inhalt) }
function Lies($strom, $n) { $b = New-Object byte[] $n; $i = 0; while ($i -lt $n) { $k = $strom.Read($b, $i, $n - $i); if (-not $k) { throw 'Gegenseite hat getrennt' }; $i += $k }; ,$b }
function LiesRahmen($strom) { $k = Lies $strom 5; $l = ([int]$k[0] -shl 24) + ([int]$k[1] -shl 16) + ([int]$k[2] -shl 8) + $k[3]; if ($l -lt 0 -or $l -gt 4MB) { throw "Länge $l" }; if (-not $k[4]) { throw 'Handy hat sich abgemeldet' }; $b = if ($l) { Lies $strom $l } else { ,[byte[]]@() }; @{ Art = $k[4]; Inhalt = $b } }
function Verbinde($ip, [byte]$sitzung, $geduld = 3000) {
    $t = $uhr::StartNew(); $c = New-Object Net.Sockets.TcpClient; $c.NoDelay = $true
    if (-not $c.ConnectAsync($ip, 47800).Wait($geduld)) { $c.Close(); throw "keine Antwort von $ip" }
    $s = $c.GetStream(); $s.ReadTimeout = 3000
    $h = Rahmen 1 ([byte[]](1, $sitzung) + $ascii.GetBytes('Windows-PC')); $s.Write($h, 0, $h.Length)
    $r = LiesRahmen $s
    if ($r.Art -ne 1) { throw 'keine Folienheld-Probe' }
    [pscustomobject]@{ Ms = $t.Elapsed.TotalMilliseconds; Strom = $s; Zu = $c; Wer = "$ip" }
}

# Öffnet diesen Windows-PC für ferngesteuerte Tests vom Mac aus (SSH) oder räumt mit -Entfernen wieder auf.
# Bitte über Einrichten.cmd und Entfernen.cmd starten.
#
# Der SSH-Server ist ein Zusatz von Microsoft. Angenommen wird nur der Schlüssel dieses Macs, kein Passwort, und nur aus dem
# eigenen Netz. Der Server startet nicht von selbst: Nach einem Neustart ist der Zugang zu, bis Einrichten.cmd wieder läuft.
#
# Nur Cmdlets und Programme, keine .NET-Aufrufe: Die sperrt Windows auf manchen PCs. Keine typografischen Anführungszeichen:
# Die beenden in PowerShell einen Text.
param([switch]$Entfernen)
$ErrorActionPreference = 'Stop'

function Ende($text) {
    Write-Host "`n$text`n"
    Read-Host 'Eingabetaste schließt das Fenster' | Out-Null
    exit
}
trap { Ende "Das hat nicht geklappt (Zeile $($_.InvocationInfo.ScriptLineNumber)): $_" }

if (-not (whoami /groups | Select-String 'S-1-16-12288')) {   # noch ohne Administratorrechte: Windows danach fragen lassen
    $aufruf = '-NoProfile -ExecutionPolicy Bypass -File "' + $PSCommandPath + '"'
    if ($Entfernen) { $aufruf += ' -Entfernen' }
    try { Start-Process powershell $aufruf -Verb RunAs } catch { Ende 'Abgebrochen. Ohne Administratorrechte geht es nicht.' }
    exit
}

$paket = 'OpenSSH.Server~~~~0.0.1.0'
$ssh = "$env:ProgramData\ssh"
$merker = "$env:ProgramData\Folienheld-Fernzugriff.txt"   # gibt es ihn, kam der SSH-Server durch dieses Skript auf den PC
$regel = 'Folienheld-Fernzugriff'
$eigene = '# Folienheld-Fernzugriff: keine Anmeldung mit Passwort', 'PasswordAuthentication no'
$schluessel = Get-Content "$PSScriptRoot\mac-schluessel.pub" -TotalCount 1

# Zugang bekommt, wer am Bildschirm angemeldet ist: Nur dort können Fenster und PowerPoint erscheinen.
$person = (Get-CimInstance Win32_ComputerSystem).UserName
if (-not $person) { $person = whoami }
$name = ($person -split '\\')[-1]
if ($person -like 'AzureAD\*') { Ende "Das Konto $person gehört zu einer Schule oder Firma. Damit geht die Anmeldung per Schlüssel nicht." }
if ($person -eq (whoami)) {
    # Für Administratoren gilt eine eigene Datei. Der Server erkennt sie am englischen Gruppennamen, und ob das auf einem deutschen
    # Windows klappt, ist nicht sicher. Deshalb kommt der Schlüssel in beide Dateien.
    $zuhause = $env:USERPROFILE
    $dateien = "$ssh\administrators_authorized_keys", "$zuhause\.ssh\authorized_keys"
} else {
    $sid = (Get-CimInstance Win32_UserAccount -Filter "LocalAccount=True AND Name='$name'").SID
    $zuhause = (Get-CimInstance Win32_UserProfile -Filter "SID='$sid'").LocalPath
    if (-not $zuhause) { throw "Zum Konto $person gibt es keinen Benutzerordner." }
    $dateien = @("$zuhause\.ssh\authorized_keys")
}

function Warten {
    for ($i = 0; $i -lt 100; $i++) {
        if (Get-NetTCPConnection -LocalPort 22 -State Listen -ErrorAction SilentlyContinue) { return }
        Start-Sleep -Milliseconds 200
    }
    throw 'Der SSH-Server antwortet nicht.'
}

if ($Entfernen) {
    Unregister-ScheduledTask Folienheld-Probe -Confirm:$false -ErrorAction SilentlyContinue
    Stop-Process -Name Folienheld-Probe -Force -ErrorAction SilentlyContinue
    if (Test-Path "$zuhause\Folienheld-Probe") { Remove-Item "$zuhause\Folienheld-Probe" -Recurse -Force }
    foreach ($datei in $dateien | Where-Object { Test-Path $_ }) {   # fremde Schlüssel behalten
        $rest = @(Get-Content $datei | Where-Object { $_ -and $_ -ne $schluessel })
        if ($rest) { Set-Content $datei $rest } else { Remove-Item $datei }
    }
    Remove-NetFirewallRule -Name $regel -ErrorAction SilentlyContinue
    if (Test-Path $merker) {
        Write-Host 'Entferne den SSH-Server von Windows. Das kann einige Minuten dauern ...'
        Stop-Service sshd -ErrorAction SilentlyContinue
        if (Test-Path "$ssh\sshd_config") { Set-Content "$ssh\sshd_config" @(Get-Content "$ssh\sshd_config" | Where-Object { $eigene -notcontains $_ }) }
        Remove-WindowsCapability -Online -Name $paket | Out-Null
        Remove-NetFirewallRule -Name OpenSSH-Server-In-TCP -ErrorAction SilentlyContinue
        Remove-Item $merker
    }
    Ende 'Der Zugang ist entfernt.'
}

if ((Get-WindowsCapability -Online -Name $paket).State -ne 'Installed') {
    Set-Content $merker 'Der SSH-Server auf diesem PC dient nur Tests von Folienheld. Entfernen.cmd nimmt ihn wieder weg.'
    Write-Host 'Installiere den SSH-Server von Windows. Das kann einige Minuten dauern ...'
    Add-WindowsCapability -Online -Name $paket | Out-Null
}
Start-Service sshd   # legt beim ersten Mal seine Einstellungen an
Warten
if (Test-Path $merker) {   # einen SSH-Server, den es schon vorher gab, nicht umstellen
    $config = @(Get-Content "$ssh\sshd_config")
    if ($config -notcontains $eigene[1]) { Set-Content "$ssh\sshd_config" ($eigene + $config) }   # oben, denn unten gälte es nur für Administratoren
    & "$env:windir\System32\OpenSSH\sshd.exe" -t
    if ($LASTEXITCODE) { throw 'Die Einstellungen des SSH-Servers sind fehlerhaft.' }
    Restart-Service sshd
    Warten
    Disable-NetFirewallRule -Name OpenSSH-Server-In-TCP -ErrorAction SilentlyContinue   # ließe auch fremde Netze zu
}

foreach ($datei in $dateien) {
    New-Item -ItemType Directory -Force (Split-Path $datei) | Out-Null
    if (-not (Test-Path $datei) -or (Get-Content $datei) -notcontains $schluessel) { Add-Content $datei "`r`n$schluessel" }
    if ($datei -like "$ssh\*") {   # Der SSH-Server beachtet die Datei nur, wenn niemand sonst darauf zugreifen darf.
        icacls $datei /inheritance:r /grant '*S-1-5-32-544:F' /grant '*S-1-5-18:F' | Out-Null
        if ($LASTEXITCODE) { throw 'Die Rechte der Schlüsseldatei ließen sich nicht setzen.' }
    }
}
if (-not (Get-NetFirewallRule -Name $regel -ErrorAction SilentlyContinue)) {
    New-NetFirewallRule -Name $regel -DisplayName 'Folienheld-Tests: Zugriff vom Mac (SSH)' -Direction Inbound -Protocol TCP -LocalPort 22 -RemoteAddress LocalSubnet -Action Allow | Out-Null
}

$adresse = (Get-NetIPConfiguration | Where-Object { $_.IPv4DefaultGateway }).IPv4Address.IPAddress -join ' oder '
Ende "Fertig. Bitte gib Claude am Mac diese Zeile:`n`n    $name@$env:COMPUTERNAME   $adresse"

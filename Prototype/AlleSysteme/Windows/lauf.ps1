# Prüft auf diesem Windows-PC das Netz und PowerPoint, aufgerufen vom Mac über windows.sh. Nur Skripte, kein eigenes Programm.
# -Start kommt über SSH: richtet eine Aufgabe ein, startet sie und zeigt ihr Ergebnis. Ohne -Start läuft es in dieser Aufgabe, also am
# Bildschirm des angemeldeten Kontos und ohne erhöhte Rechte. Direkt über SSH wären Fenster unsichtbar.
param([switch]$Start, [string]$Teil)   # Teil: powerpoint, netz, laser, bluetooth oder bluetoothlaser, sonst die ersten beiden
$o = $PSScriptRoot
$aus = "$o\ergebnis.txt"
if ($Start) {
    [Console]::OutputEncoding = [Text.Encoding]::UTF8
    Remove-Item $aus -ErrorAction SilentlyContinue
    $aufgabe = New-ScheduledTaskAction -Execute powershell.exe -Argument "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$PSCommandPath`"$(if ($Teil) { " -Teil $Teil" })"
    $wer = New-ScheduledTaskPrincipal -UserId (whoami) -LogonType Interactive -RunLevel Limited
    $wie = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Minutes 5)
    Register-ScheduledTask Folienheld-Probe -Action $aufgabe -Principal $wer -Settings $wie -Force | Out-Null
    Start-ScheduledTask Folienheld-Probe
    for ($i = 0; $i -lt 100 -and -not (Test-Path $aus); $i++) { Start-Sleep -Milliseconds 200 }
    while ((Get-ScheduledTask Folienheld-Probe).State -eq 'Running') { Start-Sleep -Milliseconds 500 }   # erst danach lesen, sonst gehen Zeilen verloren
    Get-Content $aus -Encoding UTF8
    exit
}
function Zeile($t) { Add-Content $aus $t -Encoding UTF8 }
$gesperrt = [bool](Get-Process LogonUI -ErrorAction SilentlyContinue)
$offen = [bool](Get-Process POWERPNT -ErrorAction SilentlyContinue)
Zeile "Vorprüfung: ohne erhöhte Rechte $(-not (whoami /groups | Select-String 'S-1-16-12288')), gesperrt $gesperrt, PowerPoint schon offen $offen"
# Bildschirm und PC wach halten, solange dieses Skript läuft. Ändert keine Einstellung.
$strom = Add-Type -Namespace Folienheld -Name Strom -PassThru -MemberDefinition '[DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint s);'
$null = $strom::SetThreadExecutionState([uint32]2147483651)
foreach ($s in $(if ($Teil) { $Teil } else { 'powerpoint', 'netz' })) {
    Zeile "== $s"
    if ($s -notin 'netz', 'bluetooth' -and ($gesperrt -or $offen)) { Zeile 'AUSGELASSEN: Bitte den PC entsperren und PowerPoint schließen.'; continue }
    $datei, $wie = if ($s -eq 'bluetoothlaser') { 'laser', ' -Bluetooth' } else { $s, '' }
    $p = Start-Process powershell "-NoProfile -ExecutionPolicy Bypass -File `"$o\$datei.ps1`"$wie" -WindowStyle Hidden -PassThru
    if (-not $p.WaitForExit(80000)) {   # nur das eigene Skript beenden, nie PowerPoint: Dort könnte etwas Fremdes offen sein
        Zeile "ZEIT ABGELAUFEN: $s. Bitte am PC nachsehen, ob PowerPoint etwas fragt."; Stop-Process -Id $p.Id -Force
    }
}
Zeile 'FERTIG'

# Baut die fertige App, startet sie wie ein Benutzer und sieht nach, ob sie sich richtig verhält. Läuft bei GitHub, nicht am eigenen Rechner:
# Dort träfe es die echte App und ihre Daten.
$ErrorActionPreference = 'Stop'
if (-not $env:GITHUB_ACTIONS) { throw 'Nur für GitHub gedacht.' }
$art = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'win-arm64' } else { 'win-x64' }
dotnet publish "$PSScriptRoot/../Rechner.Windows" -c Release -v q -r $art --self-contained -o app
if ($LASTEXITCODE) { exit 1 }
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
$bilder = (New-Item -ItemType Directory -Force bilder).FullName
$fehler = 0
function Pruefe($was, $gut, $mehr = '') { "$(if ($gut) { '✓' } else { '✗'; $script:fehler++ }) $was$(if ("$mehr") { " ($mehr)" })" }
function Bild($name) {
    $f = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $b = New-Object Drawing.Bitmap $f.Width, $f.Height; $g = [Drawing.Graphics]::FromImage($b)
    $g.CopyFromScreen(0, 0, 0, 0, $b.Size); $b.Save("$bilder/$name.png"); $g.Dispose(); $b.Dispose()
}
function Fenster { $app.Refresh(); $app.MainWindowTitle }
function Warte($bis, $s = 15) { $t = [Diagnostics.Stopwatch]::StartNew(); while (-not (& $bis) -and $t.Elapsed.TotalSeconds -lt $s) { Start-Sleep -Milliseconds 50 }; [math]::Round($t.Elapsed.TotalSeconds, 1) }

$app = Start-Process app/Folienheld.exe -PassThru
$s = Warte { (Fenster) -eq 'Folienheld' }
Pruefe 'App startet und zeigt ihr Fenster' ((Fenster) -eq 'Folienheld') "$s s"
Start-Sleep 2; Bild 'App 1 Start'
$zweite = Start-Process app/Folienheld.exe -PassThru
Pruefe 'Ein zweiter Start endet von selbst' $zweite.WaitForExit(10000)
[void]$app.CloseMainWindow(); [void](Warte { -not (Fenster) } 5)
Pruefe 'Schließen versteckt nur das Fenster' (-not (Fenster) -and -not $app.HasExited)
Start-Sleep 3; $app.Refresh(); $vorher = $app.TotalProcessorTime.TotalSeconds; Start-Sleep 10; $app.Refresh()
Pruefe 'Im Hintergrund fast keine Rechenzeit' (($app.TotalProcessorTime.TotalSeconds - $vorher) -lt 0.5) ('{0:0.00} s in 10 s, {1:0} MB' -f ($app.TotalProcessorTime.TotalSeconds - $vorher), ($app.PrivateMemorySize64 / 1MB))
Start-Process app/Folienheld.exe; [void](Warte { Fenster } 10)
Pruefe 'Noch einmal gestartet: Fenster wieder da' ((Fenster) -eq 'Folienheld')
Start-Sleep 1; Bild 'App 2 wieder da'
$ordner = "$env:LOCALAPPDATA/Folienheld"
$text = Get-Content "$ordner/protokoll.txt" -Raw
Pruefe 'Kein Absturz im Protokoll' ($text -notmatch 'Abgestürzt|Fehler (in der App|im Fenster)')
Get-ChildItem $ordner | Select-Object Name, Length | Format-Table | Out-String
$text
if (-not $app.HasExited) { $app.Kill() }
Pruefe 'Lief bis zum Schluss' ($app.WaitForExit(5000) -and $app.ExitCode -eq -1) $app.ExitCode

$app = Start-Process app/Folienheld.exe --leise -PassThru   # so startet Windows sie beim Anmelden
Start-Sleep 4
Pruefe 'Beim Anmelden gestartet: läuft, aber ohne Fenster' (-not $app.HasExited -and -not (Fenster))
Start-Process app/Folienheld.exe; [void](Warte { Fenster } 10)
Pruefe 'Von Hand gestartet: Fenster da' ((Fenster) -eq 'Folienheld')
Pruefe 'Auch dabei kein Fehler im Protokoll' ((Get-Content "$ordner/protokoll.txt" -Raw) -notmatch 'Abgestürzt|Fehler (in der App|im Fenster)')
$app.Kill()
exit $fehler

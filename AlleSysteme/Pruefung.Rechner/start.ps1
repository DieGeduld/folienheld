# Baut die fertige App, startet sie wie ein Benutzer und sieht nach, ob sie sich richtig verhält. Läuft bei GitHub, nicht am eigenen Rechner:
# Dort träfe es die echte App und ihre Daten.
$ErrorActionPreference = 'Stop'
if (-not $env:GITHUB_ACTIONS) { throw 'Nur für GitHub gedacht.' }
$art = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'win-arm64' } else { 'win-x64' }
dotnet publish "$PSScriptRoot/../Rechner.Windows" -c Release -v q -r $art --self-contained -o app
if ($LASTEXITCODE) { exit 1 }
Add-Type -AssemblyName System.Drawing, System.Windows.Forms, UIAutomationClient, UIAutomationTypes
Add-Type -Namespace Win -Name U -MemberDefinition @'
[DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string windowClass, string title);
[DllImport("user32")] public static extern bool IsWindowVisible(IntPtr window);
[DllImport("user32")] public static extern bool PostMessage(IntPtr window, uint message, IntPtr w, IntPtr l);
[DllImport("user32")] public static extern int GetWindowLong(IntPtr window, int index);
[DllImport("user32")] public static extern IntPtr GetWindow(IntPtr window, uint which);
[DllImport("user32")] public static extern bool GetWindowRect(IntPtr window, out Rect rect);
[DllImport("user32")] public static extern IntPtr GetForegroundWindow();
[DllImport("user32")] public static extern bool SystemParametersInfo(uint what, uint a, IntPtr value, uint how);
[DllImport("user32")] public static extern void mouse_event(uint what, int x, int y, uint data, IntPtr more);
public struct Rect { public int Left, Top, Right, Bottom; }
'@
$bilder = (New-Item -ItemType Directory -Force bilder).FullName
$fehler = 0
function Pruefe($was, $gut, $mehr = '') { "$(if ($gut) { '✓' } else { '✗'; $script:fehler++ }) $was$(if ("$mehr") { " ($mehr)" })" }
function Bild($name) {
    $f = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $b = New-Object Drawing.Bitmap $f.Width, $f.Height; $g = [Drawing.Graphics]::FromImage($b)
    $g.CopyFromScreen(0, 0, 0, 0, $b.Size); $b.Save("$bilder/$name.png"); $g.Dispose(); $b.Dispose()
}
# Nach dem Titel gesucht: Ein Fenster ohne Knopf in der Taskleiste zählt für `Process.MainWindowTitle` nicht.
function Fenster($titel = 'Folienheld') { $f = [Win.U]::FindWindow([NullString]::Value, $titel); if ($f -ne 0 -and [Win.U]::IsWindowVisible($f)) { $f } }
function Schliesse($titel = 'Folienheld') { [void][Win.U]::PostMessage((Fenster $titel), 0x10, 0, 0) }   # wie ein Klick auf das X
function Klick($titel, $name) {
    $gesucht = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty), $name
    $knopf = [Windows.Automation.AutomationElement]::FromHandle((Fenster $titel)).FindFirst('Descendants', $gesucht)
    $knopf.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}
# Ohne WS_EX_APPWINDOW und mit einem Besitzer bekommt ein Fenster keinen Knopf in der Taskleiste.
function Taskleiste($titel) { $f = Fenster $titel; ([Win.U]::GetWindowLong($f, -20) -band 0x40000) -or [Win.U]::GetWindow($f, 4) -eq 0 }
function Verkleinern($titel) { [bool]([Win.U]::GetWindowLong((Fenster $titel), -16) -band 0x20000) }
function Vorn { [Win.U]::GetForegroundWindow() -eq (Fenster) }
# Steht es gleich über der Uhr, also unten rechts?
function Ecke($titel) {
    if (-not (Fenster $titel)) { return $false }
    $o = New-Object Win.U+Rect; [void][Win.U]::GetWindowRect((Fenster $titel), [ref]$o); $frei = [Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    $rechts = $frei.Right - $o.Right; $unten = $frei.Bottom - $o.Bottom; $script:abstand = "$rechts und $unten Punkte vom Rand"
    $rechts -ge 0 -and $rechts -lt 40 -and $unten -ge 0 -and $unten -lt 40 -and $o.Top -ge $frei.Top
}
# Echte Mausklicks: irgendwo links am Bildschirm und aufs Symbol neben der Uhr
function Maus($x, $y) { [Windows.Forms.Cursor]::Position = "$x,$y"; [Win.U]::mouse_event(2, 0, 0, 0, 0); Start-Sleep -Milliseconds 80; [Win.U]::mouse_event(4, 0, 0, 0, 0); Start-Sleep 1 }
function Daneben { Maus 60 300 }
function Symbol {
    $leiste = [Windows.Automation.AutomationElement]::FromHandle([Win.U]::FindWindow('Shell_TrayWnd', [NullString]::Value))
    $alle = $leiste.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition); $wir = $alle | Where-Object { $_.Current.Name -like 'Folienheld*' } | Select-Object -First 1
    if (-not $wir) { "Symbol nicht gefunden, dort stehen: $(($alle | ForEach-Object { $_.Current.Name } | Where-Object { $_ }) -join ', ')"; return }
    $o = $wir.Current.BoundingRectangle; Maus ([int]($o.X + $o.Width / 2)) ([int]($o.Y + $o.Height / 2))
}
function Sagt($text) {
    $f = Fenster; if (-not $f) { return $false }
    [bool][Windows.Automation.AutomationElement]::FromHandle($f).FindFirst('Descendants', (New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty), $text))
}
$hinweis = 'Folienheld läuft weiter'; $klassen = 'Klassen und Mitarbeit – Folienheld'
function Warte($bis, $s = 15) { $t = [Diagnostics.Stopwatch]::StartNew(); while (-not (& $bis) -and $t.Elapsed.TotalSeconds -lt $s) { Start-Sleep -Milliseconds 50 }; [math]::Round($t.Elapsed.TotalSeconds, 1) }

$app = Start-Process app/Folienheld.exe -PassThru
$s = Warte { Fenster }
Pruefe 'App startet und klappt auf' (Fenster) "$s s"
Pruefe 'Kein Knopf in der Taskleiste, kein Verkleinern' (-not (Taskleiste 'Folienheld') -and -not (Verkleinern 'Folienheld'))
Start-Sleep 2; Bild 'App 1 Start'
Pruefe 'Es steht unten rechts über der Uhr' (Ecke 'Folienheld') $abstand
Daneben
Pruefe 'Beim Koppeln bleibt es offen, auch wenn man daneben klickt' (Fenster)
$zweite = Start-Process app/Folienheld.exe -PassThru
Pruefe 'Ein zweiter Start endet von selbst' $zweite.WaitForExit(10000)
Start-Sleep 1; Klick 'Folienheld' 'Abbrechen'; Start-Sleep 1
Pruefe 'Auch die kleinere Übersicht steht über der Uhr' (Ecke 'Folienheld') $abstand
Bild 'App 1 Übersicht'
# Auf der Maschine mit ARM liegt die Ersteinrichtung von Windows über allem. Dort kommt kein Mausklick an.
if ($art -eq 'win-arm64') { Schliesse } else { Daneben }
$s = Warte { -not (Fenster) -and (Fenster $hinweis) } 5
Pruefe 'Daneben geklickt: zugeklappt, beim ersten Mal kommt der Hinweis, die App läuft' (-not (Fenster) -and (Fenster $hinweis) -and -not $app.HasExited) "$s s"
Pruefe 'Der Hinweis steht unten rechts über der Uhr' (Ecke $hinweis) $abstand
Start-Sleep 1; Bild 'App 2 Hinweis'
Schliesse $hinweis; [void](Warte { -not (Fenster $hinweis) } 5)
Start-Sleep 3; $app.Refresh(); $vorher = $app.TotalProcessorTime.TotalSeconds; Start-Sleep 10; $app.Refresh()
Pruefe 'Im Hintergrund fast keine Rechenzeit' (($app.TotalProcessorTime.TotalSeconds - $vorher) -lt 0.5) ('{0:0.00} s in 10 s, {1:0} MB' -f ($app.TotalProcessorTime.TotalSeconds - $vorher), ($app.PrivateMemorySize64 / 1MB))
Start-Process app/Folienheld.exe; [void](Warte { Fenster } 10)
Pruefe 'Noch einmal gestartet: wieder da' (Fenster)
Klick 'Folienheld' 'Abbrechen'; Start-Sleep 1; Klick 'Folienheld' 'Klassen und Mitarbeit …'; [void](Warte { Fenster $klassen } 10)
Pruefe 'Auch die Klassen: kein Knopf in der Taskleiste, kein Verkleinern' ((Fenster $klassen) -and -not (Taskleiste $klassen) -and -not (Verkleinern $klassen))
Start-Sleep 1; Bild 'App 3 Klassen'; [void](Warte { -not (Fenster) } 15)
Pruefe 'Der Sitzplan ist offen, der Rest zugeklappt, kein zweiter Hinweis' (-not (Fenster) -and -not (Fenster $hinweis))
Schliesse $klassen; [void](Warte { -not (Fenster $klassen) } 5)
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
if ($art -ne 'win-arm64') {
    # Neue Symbole versteckt Windows hinter dem kleinen Pfeil. Hier holt es die Prüfung hervor, sonst zieht es der Benutzer heraus.
    Get-ChildItem 'HKCU:\Control Panel\NotifyIconSettings' | Where-Object { $_.GetValue('ExecutablePath') -like '*Folienheld.exe' } | Set-ItemProperty -Name IsPromoted -Value 1
    # Bis 200 s nach der letzten Eingabe lässt Windows kein anderes Programm nach vorn. Nur auf dieser Maschine ist die Sperre aus, also an damit.
    $sperre = [Win.U]::SystemParametersInfo(0x2001, 0, 200000, 0)
    Start-Sleep 2; Symbol; Pruefe 'Ein Klick aufs Symbol klappt es auf, und es ist vorn' (Vorn) "Sperre: $sperre"
    if (Fenster) { Klick 'Folienheld' 'Abbrechen' }; Start-Sleep 1; Bild 'App 4 am Symbol'
    Symbol; Pruefe 'Noch ein Klick aufs Symbol klappt es zu, und es bleibt zu' (-not (Fenster))
    Symbol; Pruefe 'Und der nächste wieder auf' (Fenster)
    if (Fenster) { Klick 'Folienheld' 'Abbrechen' }; Start-Sleep 1; $da = Fenster; Daneben
    Pruefe 'Ein Klick daneben klappt es gleich zu' ($da -and -not (Fenster))
    # Nach einem Update klappt es auf, während man vielleicht woanders arbeitet, und darf wegen der Sperre nicht nach vorn. Ein zweiter Start der App
    # wäre die erlaubte Ausnahme, daher hier nur das Zeichen, das auch er gibt.
    [void][Threading.EventWaitHandle]::OpenExisting('Local\Folienheld').Set(); [void](Warte { Sagt 'Abbrechen' })
    if (Fenster) { Klick 'Folienheld' 'Abbrechen' }; Start-Sleep 1; $da = Fenster; $vorn = Vorn
    Daneben; $s = Warte { -not (Fenster) }
    Pruefe 'Darf es nicht nach vorn, klappt es von selbst wieder zu' ($da -and -not $vorn -and -not (Fenster)) "$s s nach einem Klick daneben, vorn: $vorn"
}
Start-Process app/Folienheld.exe; [void](Warte { Fenster } 10)
Pruefe 'Von Hand gestartet: Fenster da' (Fenster)
Schliesse; [void](Warte { -not (Fenster) } 5); Start-Sleep 1
Pruefe 'Auch nach einem Neustart kein Hinweis mehr' (-not (Fenster) -and -not (Fenster $hinweis))
Start-Process app/Folienheld.exe; [void](Warte { Fenster } 10); Klick 'Folienheld' 'Abbrechen'; Start-Sleep 1; Klick 'Folienheld' 'Beenden'
Pruefe '„Beenden“ beendet sie' ($app.WaitForExit(5000) -and $app.ExitCode -eq 0) $app.ExitCode
Pruefe 'Auch dabei kein Fehler im Protokoll' ((Get-Content "$ordner/protokoll.txt" -Raw) -notmatch 'Abgestürzt|Fehler (in der App|im Fenster)')

# Ein echtes Update, wie es ein Benutzer macht. Der Ordner heißt absichtlich umständlich, und es liegt etwas Fremdes darin.
$hier = "$PWD/Meine Apps ä/Folienheld"; $exe = "$hier/Folienheld.exe"
[void](New-Item -ItemType Directory -Force "$PWD/Meine Apps ä", web/latest/download)
Copy-Item app $hier -Recurse; 'bleibt' | Set-Content "$hier/Hausübung.txt"
dotnet publish "$PSScriptRoot/../Rechner.Windows" -c Release -v q -r $art --self-contained -p:Version=99.0.0 -o neu/Folienheld
if ($LASTEXITCODE) { exit 1 }
function Veroeffentliche($nummer) {
    $ziel = "$PWD/web/download/v$nummer"; [void](New-Item -ItemType Directory -Force $ziel)
    [IO.Compression.ZipFile]::CreateFromDirectory("$PWD/neu", "$ziel/Folienheld-Windows.zip")
    "$nummer`n$((Get-FileHash "$ziel/Folienheld-Windows.zip").Hash)" | Set-Content web/latest/download/version.txt
}
# Steht das da? Ist es zugeklappt, klappt es wie bei einem Benutzer erst wieder auf, und ohne Handy steht dann immer zuerst der QR-Code da.
function Zeigt($text) {
    if (-not (Fenster)) { Start-Process $exe; [void](Warte { Fenster } 10) }
    if (Sagt 'Abbrechen') { Klick 'Folienheld' 'Abbrechen'; [void](Warte { -not (Sagt 'Abbrechen') }) }
    Sagt $text
}
function Suche($nummer) {
    [void](Warte { Zeigt 'Nach Updates suchen' }); Klick 'Folienheld' 'Nach Updates suchen'; [void](Warte { Zeigt "Version $nummer ist da." })
    Pruefe "Update auf $nummer gefunden" (Zeigt "Version $nummer ist da.")
}
function Neue { -not (Get-ChildItem neu/Folienheld -Recurse -File | Where-Object { (Get-FileHash $_).Hash -ne (Get-FileHash "$hier/$([IO.Path]::GetRelativePath("$PWD/neu/Folienheld", $_))").Hash }) }
$web = Start-Process python -ArgumentList '-m http.server 47890 --bind 127.0.0.1 --directory web' -PassThru -WindowStyle Hidden
$env:FOLIENHELD_UPDATES = 'http://127.0.0.1:47890/'
Veroeffentliche '99.0.0'
$app = Start-Process $exe -PassThru; [void](Warte { Fenster })
Suche '99.0.0'; Bild 'App 5 Update'
$vorher = (Get-FileHash "$ordner/einstellungen.json").Hash
[void](Zeigt 'Jetzt aktualisieren'); Klick 'Folienheld' 'Jetzt aktualisieren'
$s = Warte { $app.HasExited } 60
try { Start-Process $exe } catch { }   # ein ungeduldiger Doppelklick mitten im Tausch
Pruefe 'Die alte Version beendet sich, wenn die neue läuft' $app.HasExited "$s s"
$s = Warte { Fenster } 60; Start-Sleep 1; Bild 'App 6 Nach dem Update'
$app = Get-Process Folienheld
Pruefe 'Danach läuft nur die neue, am selben Ort' (@($app).Count -eq 1 -and $app.Path -eq (Get-Item $exe).FullName -and $app.FileVersion -eq '99.0.0.0') "$($app.FileVersion) nach $s s"
Pruefe 'Jede Datei der App ist die neue' (Neue)
Pruefe 'Der Zwischenordner ist wieder weg' (-not (Test-Path "$ordner/update"))
Pruefe 'Fremdes im Ordner und die Einstellungen sind unberührt' ((Get-Content "$hier/Hausübung.txt") -eq 'bleibt' -and (Get-FileHash "$ordner/einstellungen.json").Hash -eq $vorher)

# Windows kann eine neue Version sperren, oder es fehlt ihr etwas. Dann muss die alte weiterlaufen.
function Stand { (Get-ChildItem $hier -Recurse -File | Get-FileHash | ForEach-Object { "$($_.Path) $($_.Hash)" }) -join "`n" }
$stand = Stand; Move-Item neu/Folienheld/QRCoder.dll heil.dll; 'kaputt' | Set-Content neu/Folienheld/QRCoder.dll
Veroeffentliche '100.0.0'
Suche '100.0.0'
Klick 'Folienheld' 'Jetzt aktualisieren'
$s = Warte { Zeigt 'Die neue Version startet auf diesem Rechner nicht. Es bleibt bei 99.0.0.' } 90; Bild 'App 7 Kaputtes Update'
Pruefe 'Kaputtes Update: Die alte läuft weiter und sagt es' ((Zeigt 'Die neue Version startet auf diesem Rechner nicht. Es bleibt bei 99.0.0.') -and -not $app.HasExited -and @(Get-Process Folienheld).Count -eq 1) "$s s"
Pruefe 'Kaputtes Update: keine Datei verändert' ((Stand) -eq $stand)

# Der Tausch bleibt mittendrin stecken, weil ein anderes Programm eine der letzten Dateien festhält. Dann müssen die schon getauschten zurück.
Move-Item heil.dll neu/Folienheld/QRCoder.dll -Force; Add-Content neu/Folienheld/Folienheld.runtimeconfig.json ' '   # nur damit sie anders ist
Veroeffentliche '101.0.0'
$fest = [IO.File]::Open("$hier/WindowsBase.dll", 'Open', 'Read', 'Read')
Suche '101.0.0'
Klick 'Folienheld' 'Jetzt aktualisieren'; [void](Warte { $app.HasExited } 60)
$s = Warte { Sagt 'Abbrechen' } 60; $fest.Dispose()
[void](Warte { Zeigt 'Das Update hat nicht geklappt. Es bleibt bei 99.0.0.' }); Bild 'App 8 Festgehalten'
Pruefe 'Datei festgehalten: Die alte startet wieder und sagt es' ((Zeigt 'Das Update hat nicht geklappt. Es bleibt bei 99.0.0.') -and @(Get-Process Folienheld).Count -eq 1) "$s s"
Pruefe 'Datei festgehalten: alle Dateien wie zuvor' ((Stand) -eq $stand)
$app = Get-Process Folienheld
$text = Get-Content "$ordner/protokoll.txt" -Raw; $text
Pruefe 'Auch dabei kein Absturz im Protokoll' ($text -notmatch 'Abgestürzt|Fehler (in der App|im Fenster)')
Get-ChildItem $ordner | Select-Object Name, Length | Format-Table | Out-String
$app.Kill(); $web.Kill()
exit $fehler

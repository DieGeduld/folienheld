#!/usr/bin/env python3
# Schreibt Lizenzen.txt: welche Software von anderen in den Apps steckt und unter welchen Lizenzen. Jede App zeigt daraus, was in ihr selbst steckt.
# Alle vier müssen vorher gebaut sein (windows-bauen.sh, mac-bauen.sh, handy.sh, android.sh), die fehlenden Texte kommen aus dem Internet.
# Mit „pruefen“ dahinter schreibt es nichts und vergleicht nur, ob die Liste noch zu den Paketen passt. Was nicht gebaut ist, lässt es dann aus.
import json, re, sys, urllib.request
from pathlib import Path

hier, pakete, packs = Path(__file__).resolve().parent, Path.home() / '.nuget/packages', Path.home() / 'Library/Developer/Folienheld/dotnet/packs'
datei = hier / 'Lizenzen.txt'
gebaut = {'Windows': 'fuer-windows/obj/Rechner.Windows', 'Mac': 'mac/obj/Rechner.Mac', 'iPhone': 'simulator/obj/Handy.iOS', 'Android': 'android/obj/Handy.Android'}
# Das steht in keiner Paketliste.
dabei = {'Windows': ['.NET 10', 'Windows SDK für .NET'], 'Mac': ['.NET 10', 'Microsoft.macOS'], 'iPhone': ['.NET 10', 'Microsoft.iOS'], 'Android': ['.NET 10', 'Microsoft.Android']}
github, apache = 'https://raw.githubusercontent.com', 'https://www.apache.org/licenses/LICENSE-2.0.txt'
# Name, Lizenz, welche Pakete dazugehören, wo die Texte liegen. {} ist die Nummer des ersten Pakets.
gruppen = [
    ('.NET', 'MIT', r'\.NET 10|System\..+|Microsoft\.Win32\..+', [pakete / 'microsoft.netcore.app.runtime.osx-arm64/*/LICENSE.TXT', pakete / 'microsoft.netcore.app.runtime.osx-arm64/*/THIRD-PARTY-NOTICES.TXT']),
    ('.NET für macOS und iOS', 'MIT', r'Microsoft\.(macOS|iOS)', [packs / 'Microsoft.macOS.Ref.*/*/LICENSE']),
    ('.NET für Android', 'MIT', r'Microsoft\.Android', [packs / 'Microsoft.Android.Ref.*/*/LICENSE*', packs / 'Microsoft.Android.Ref.*/*/THIRD-PARTY-NOTICES.TXT']),
    ('Windows SDK für .NET', 'Windows-SDK-Lizenz, C#/WinRT: MIT', r'Windows SDK für \.NET', ['https://aka.ms/WinSDKLicenseURL', f'{github}/microsoft/CsWinRT/master/LICENSE']),
    ('Avalonia', 'MIT', r'Avalonia(\.(?!Angle|Fonts).+)?', [f'{github}/AvaloniaUI/Avalonia/{{}}/licence.md', f'{github}/AvaloniaUI/Avalonia/{{}}/NOTICE.md']),
    ('MicroCom', 'MIT', r'MicroCom\..+', [f'{github}/kekekeks/MicroCom/master/LICENSE']),
    ('Inter, die Schrift', 'SIL Open Font License 1.1', r'Avalonia\.Fonts\.Inter', [f'{github}/rsms/inter/master/LICENSE.txt']),
    ('ANGLE', 'BSD', r'Avalonia\.Angle\..+', [pakete / 'avalonia.angle.windows.natives/{}/LICENSE']),
    ('SkiaSharp und HarfBuzzSharp', 'MIT, Skia: BSD', r'(SkiaSharp|HarfBuzzSharp)(\..+)?', [pakete / 'skiasharp/*/LICENSE.txt', pakete / 'skiasharp.nativeassets.macos/*/THIRD-PARTY-NOTICES.txt']),
    ('QRCoder', 'MIT', r'QRCoder', [pakete / 'qrcoder/{}/LICENSE.txt']),
    ('ZXing.Net', 'Apache 2.0', r'ZXing\.Net', [apache]),
    ('AndroidX, Kotlin und Guava', 'Apache 2.0, die Anbindung an .NET: MIT', r'Xamarin\..+', [pakete / 'xamarin.androidx.core/*/LICENSE.md', apache]),
]


def inhalt(system):
    """Alles, was in dieser App steckt. None: Sie ist hier nicht gebaut."""
    liste = hier / 'ausgabe' / gebaut[system] / 'project.assets.json'
    if not liste.exists():
        return None
    ziele = json.loads(liste.read_text())['targets']
    ziel = ziele[max(ziele, key=len)]   # das eine mit Prozessor im Namen
    echt = lambda paket: any(not d.endswith('_._') for art in ('runtime', 'native', 'runtimeTargets') for d in paket.get(art, {}))
    return dabei[system] + sorted(name.replace('/', ' ') for name, paket in ziel.items() if paket['type'] == 'package' and echt(paket))


def text(quelle, nummer):
    quelle = str(quelle).format(nummer)
    if quelle == 'https://aka.ms/WinSDKLicenseURL':
        return f'Der Text steht unter {quelle}.'   # eine Webseite, und nur für Windows
    if quelle.startswith('https:'):
        roh = urllib.request.urlopen(quelle, timeout=30).read()
    else:
        roh = sorted(Path('/').glob(quelle[1:]))[-1].read_bytes()
    zeilen = [re.sub(r'^\s*//+ ?', '', z).rstrip() for z in roh.decode('utf-8-sig').splitlines()]
    return re.sub(r'\n{3,}', '\n\n', '\n'.join('' if re.fullmatch(r'\s*[#=*_%-]{5,}\s*', z) else z for z in zeilen)).strip()   # ohne Zierlinien


apps = {system: drin for system in gebaut if (drin := inhalt(system)) is not None}
fremd = {p for drin in apps.values() for p in drin if not any(re.fullmatch(g[2], p.split(' ')[0]) or re.fullmatch(g[2], p) for g in gruppen)}
if fremd:
    sys.exit(f'✗ Lizenzen: Zu {", ".join(sorted(fremd))} fehlt eine Zeile in lizenzen.py')

if sys.argv[1:] == ['pruefen']:
    steht = datei.read_text()
    for system, drin in apps.items():
        liste = {p for zeile in re.findall(rf'^{system}: (.+)$', steht, re.M) for p in zeile.split(', ')} - {'Folienheld'}
        if liste != set(drin):
            sys.exit(f'✗ Lizenzen: {system} passt nicht mehr, bitte lizenzen.py ausführen: {", ".join(sorted(liste ^ set(drin)))}')
    print(f'✓ Lizenzen: Die Liste passt zu den Paketen ({", ".join(apps) or "nichts gebaut"})')
    sys.exit()

if len(apps) < len(gebaut):
    sys.exit(f'Noch nicht gebaut: {", ".join(gebaut.keys() - apps.keys())}')
teile = ['Folienheld | MIT\n' + '\n'.join(f'{system}: Folienheld' for system in apps) + '\n\n' + (hier.parent / 'LICENSE').read_text().strip()]
for name, lizenz, muster, quellen in gruppen:
    je = {system: [p for p in drin if re.fullmatch(muster, p.split(' ')[0]) or re.fullmatch(muster, p)] for system, drin in apps.items()}
    nummer = next(p for liste in je.values() for p in liste).split(' ')[-1]
    teile.append(f'{name} | {lizenz}\n' + '\n'.join(f'{system}: {", ".join(liste)}' for system, liste in je.items() if liste) + '\n\n' + '\n\n'.join(text(q, nummer) for q in quellen))
if any('\n=== ' in t for t in teile):
    sys.exit('Ein Text enthält eine Zeile, die wie eine Überschrift aussieht.')
datei.write_text(''.join(f'=== {t}\n\n' for t in teile))
print(f'{datei.name}: {len(teile)} Teile, {datei.stat().st_size // 1024} KB')

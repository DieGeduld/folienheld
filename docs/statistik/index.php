<?php
// Zeigt, was seite.php gezählt hat. Nirgends verlinkt. Ein Passwort bekommt der Ordner in Plesk unter „Passwortgeschützte Verzeichnisse“.
date_default_timezone_set('Europe/Vienna');
header('X-Robots-Tag: noindex');
$tage = json_decode((string) @file_get_contents(dirname(__DIR__, 2) . '/statistik.json'), true) ?: [];
$monat = [];
for ($i = 29; $i >= 0; $i--) {
    $tag = date('Y-m-d', strtotime("-$i days"));
    $monat[$tag] = array_sum($tage[$tag]['Seiten'] ?? []);
}
$hoch = max(1, max($monat));
$datum = fn($tag) => date('j. n.', strtotime($tag));

function tabelle($titel, $art, $tage, $monat, $leer) {
    $summe = [];
    foreach (array_intersect_key($tage, $monat) as $tag) foreach ($tag[$art] ?? [] as $was => $zahl) $summe[$was] = ($summe[$was] ?? 0) + $zahl;
    arsort($summe);
    echo "<section><h2>$titel</h2>";
    if (!$summe) echo "<p>$leer</p>";
    else echo '<table>', implode('', array_map(fn($was, $zahl) => '<tr><td>' . htmlspecialchars($was) . "</td><td>$zahl</td></tr>", array_keys(array_slice($summe, 0, 12)), array_slice($summe, 0, 12))), '</table>';
    echo '</section>';
}
?>
<!DOCTYPE html>
<html lang="de">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <title>Statistik – Folienheld</title>
  <link rel="icon" href="../favicon.png">
  <link rel="stylesheet" href="../style.css">
  <style>
    article { --balken: #3359eb; --leiser: var(--leise); --strich: var(--linie); }
    .zahlen { display: flex; flex-wrap: wrap; gap: 8px 44px; margin: 0 0 30px; }
    .zahlen div { display: flex; flex-direction: column-reverse; }
    .zahlen dt, .achse, article section p { color: var(--leiser); font-size: 15px; }
    .zahlen dd { margin: 0; font-size: 40px; line-height: 1.1; font-weight: 650; }
    .tage { display: flex; align-items: flex-end; height: 180px; margin: 0; padding: 0; list-style: none; border-bottom: 1px solid var(--strich); }
    .tage li { position: relative; flex: 1; height: 100%; margin: 0; display: flex; align-items: flex-end; justify-content: center; }
    .tage i { width: calc(100% - 2px); max-width: 24px; height: var(--h); min-height: var(--mind); background: var(--balken); border-radius: 4px 4px 0 0; }
    .tage span { display: none; position: absolute; bottom: calc(var(--h) + 6px); z-index: 1; padding: 3px 9px; border-radius: 7px; background: var(--tinte); color: #fff; font-size: 14px; white-space: nowrap; }
    .tage li:hover span, .tage li:focus span { display: block; }
    .tage li:nth-child(-n+4) span { left: 0; } .tage li:nth-last-child(-n+4) span { right: 0; }
    .achse { display: flex; justify-content: space-between; }
    .listen { display: grid; grid-template-columns: repeat(auto-fit, minmax(240px, 1fr)); gap: 0 44px; }
    .listen table { width: 100%; margin: 6px 0 0; rotate: none; background: none; box-shadow: none; }   /* ohne den schiefen Zettel von der Startseite */
    .listen :is(td, th) { padding: 7px 0; border: solid var(--strich); border-width: 0 0 1px; font: inherit; color: inherit; background: none; text-align: right; font-variant-numeric: tabular-nums; }
    .listen th { color: var(--leiser); } .listen :is(td, th):first-child { text-align: left; }
    article > p:last-child { margin-top: 34px; }
    @media (prefers-color-scheme: dark) { article { --balken: #74d4ff; --leiser: #b9bbd6; --strich: #34315c; } .tage span { background: #fff; color: #15133a; } }
  </style>
</head>
<body>
<header class="wrap top"><a class="marke" href="../index.html"><img src="../icon.png" alt="" width="32" height="32">Folienheld</a></header>
<main>
<article>
  <h1>Statistik</h1>
  <dl class="zahlen">
    <div><dt>Aufrufe heute</dt><dd><?= end($monat) ?></dd></div>
    <div><dt>in 7 Tagen</dt><dd><?= array_sum(array_slice($monat, -7)) ?></dd></div>
    <div><dt>in 30 Tagen</dt><dd><?= array_sum($monat) ?></dd></div>
  </dl>
  <ol class="tage" aria-label="Aufrufe je Tag"><?php foreach ($monat as $tag => $zahl): ?><li tabindex="0" style="--h:<?= round(85 * $zahl / $hoch, 1) ?>%;--mind:<?= $zahl ? '3px' : 0 ?>"><i></i><span><?= $datum($tag) ?>: <b><?= $zahl ?></b></span></li><?php endforeach ?></ol>
  <div class="achse"><span><?= $datum(array_key_first($monat)) ?></span><span>heute</span></div>
  <div class="listen">
    <?php
    tabelle('Geräte', 'Geräte', $tage, $monat, 'Noch nichts gezählt.');
    tabelle('Kommen von', 'Von', $tage, $monat, 'Bisher kam niemand über eine andere Webseite.');
    tabelle('Seiten', 'Seiten', $tage, $monat, 'Noch nichts gezählt.');
    ?>
    <section><h2>Downloads</h2><table id="laden"><tr><th>Version</th><th>Mac</th><th>Windows</th></tr></table></section>
  </div>
  <p>Gezählt wird, wie oft jemand eine Seite öffnet, nicht wie viele Menschen das sind. Suchmaschinen zählen nicht mit. Bei den Downloads sind Updates und eigene Tests dabei.</p>
</article>
</main>
<script>
  fetch('https://api.github.com/repos/DieGeduld/folienheld/releases').then(a => a.json()).then(alle => {
    const zahl = (v, name) => v.assets.filter(a => name.test(a.name)).reduce((s, a) => s + a.download_count, 0);
    for (const v of alle) {
      const zeile = document.getElementById('laden').insertRow();
      for (const t of [v.tag_name, zahl(v, /Mac/), zahl(v, /Windows/)]) zeile.insertCell().textContent = t;
    }
  }).catch(() => document.getElementById('laden').insertRow().insertCell().textContent = 'GitHub antwortet gerade nicht.');
</script>
</body>
</html>

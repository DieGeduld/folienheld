<?php
// Gibt eine Seite aus, wie sie ist, und zählt sie: je Tag, welche Seite, mit welcher Art von Gerät und von welcher anderen Webseite aus. Gespeichert
// werden nur diese Zahlen, keine Adresse, keine Kennung und kein einzelner Besuch. Zu sehen sind sie unter statistik/.
date_default_timezone_set('Europe/Vienna');
$seite = basename((string) parse_url($_SERVER['REQUEST_URI'] ?? '', PHP_URL_PATH));
if (!in_array($seite, ['datenschutz.html', 'impressum.html'], true)) $seite = 'index.html';
$stand = gmdate('D, d M Y H:i:s', filemtime(__DIR__ . "/$seite")) . ' GMT';
header('Content-Type: text/html; charset=utf-8');
header('Cache-Control: no-cache');   // der Browser fragt nach, ob sich etwas geändert hat
header("Last-Modified: $stand");
if (($_SERVER['HTTP_IF_MODIFIED_SINCE'] ?? '') === $stand) http_response_code(304);
else readfile(__DIR__ . "/$seite");
if (function_exists('fastcgi_finish_request')) fastcgi_finish_request();   // Niemand wartet aufs Zählen, und ein Fehler darin stört niemanden.

$browser = $_SERVER['HTTP_USER_AGENT'] ?? '';
if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'GET' || !str_contains($browser, 'Mozilla') || preg_match('/bot|crawl|spider|slurp|preview|headless|https?:/i', $browser)) exit;   // Suchmaschinen und andere Programme
$geraet = match (true) {
    preg_match('/iPhone|iPad/', $browser) === 1 => 'iPhone, iPad',
    str_contains($browser, 'Android') => 'Android',
    str_contains($browser, 'Windows') => 'Windows',
    str_contains($browser, 'Macintosh') => 'Mac',   // auch manches iPad, es gibt sich so aus
    default => 'anderes',
};
$von = preg_replace('/^www\./', '', strtolower((string) parse_url($_SERVER['HTTP_REFERER'] ?? '', PHP_URL_HOST)));
if ($von === 'folienheld.at' || !preg_match('/^[a-z0-9.-]{3,60}$/', $von)) $von = null;

$datei = fopen(dirname(__DIR__) . '/statistik.json', 'c+');   // neben httpdocs, von außen also nicht zu erreichen
flock($datei, LOCK_EX);
$bisher = stream_get_contents($datei);
$tage = $bisher === '' ? [] : json_decode($bisher, true);
if (!is_array($tage)) exit;   // beschädigt: lieber nicht zählen als alles überschreiben
$tag = &$tage[date('Y-m-d')];
foreach (['Seiten' => $seite, 'Geräte' => $geraet, 'Von' => $von] as $art => $was)
    if ($was !== null && (isset($tag[$art][$was]) || count($tag[$art] ?? []) < 50)) $tag[$art][$was] = ($tag[$art][$was] ?? 0) + 1;   // Höchstens 50 verschiedene je Tag: Den Absender kann jeder erfinden.
rewind($datei);
ftruncate($datei, 0);
fwrite($datei, json_encode($tage, JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES));

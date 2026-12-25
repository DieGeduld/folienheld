// Fernbedienung zum Ausprobieren auf der Startseite: Das iPhone steuert die Leinwand daneben. Folien, Notizen und Klasse wie in der Demo der App.
{
  const $ = id => document.getElementById(id), alle = s => document.querySelectorAll(s), demo = $('demo'), feld = $('feld');
  const folien = [
    ['Das Sonnensystem', 'Fragen: Welche Planeten kennt ihr schon?\nLicht aus, sobald alle sitzen.', [[.59, .23], [.845, .24], [.72, .81], [.45, .83]]],
    ['Die acht Planeten', 'Reihum vorlesen lassen und mit dem Laserpointer zeigen: Finger auf die Folie legen und kurz halten.\nPluto gilt seit 2006 als Zwergplanet.', [[.29, .59], [.506, .59], [.668, .59]]],
    ['Gestein oder Gas?', 'Auf Merkur, Venus, Erde und Mars könnte man stehen, auf den vier Riesen nicht.', [[.32, .65], [.595, .65]]],
    ['Wie lange ist das Licht unterwegs?', 'Ginge die Sonne plötzlich aus, würden wir es erst nach gut 8 Minuten merken.\nBei Neptun dauert es mehr als 4 Stunden.', [[.2, .37], [.74, .787]]],
    ['Auf welchem Planeten tobt ein Sturm, der größer ist als die Erde?', 'Antwort: Jupiter. Sein Großer Roter Fleck ist breiter als die Erde.\nWer sich meldet, bekommt oben unter „Mitarbeit“ einen Tipp auf den Namen.', [[.94, .8], [.75, .4]]],
    ['So merkst du dir die Reihenfolge', 'Alle sprechen den Merksatz gemeinsam.\nHausübung: einen eigenen Merksatz erfinden.', [[.1, .5], [.93, .5]]],
  ];
  const bild = n => `bilder/folie${n}.webp`;
  let nr = 1, selbst = false;   // selbst: Der Besucher bedient, die Vorführung ist vorbei

  const zeige = n => {
    nr = Math.min(folien.length, Math.max(1, n));
    const letzte = nr === folien.length;
    $('wand').src = $('blatt').src = bild(nr);
    $('wand').alt = 'Folie auf der Leinwand: ' + folien[nr - 1][0];
    $('notiz').textContent = folien[nr - 1][1];
    $('notiz').scrollTop = 0;
    $('naechste').hidden = letzte; $('ende').hidden = !letzte;
    if (!letzte) $('naechste').src = bild(nr + 1);
    alle('.zahl').forEach(z => z.textContent = `${nr} / ${folien.length}`);
  };
  const laser = (x, y) => { demo.style.setProperty('--x', x); demo.style.setProperty('--y', y); demo.classList.add('an'); };
  const laserAus = () => demo.classList.remove('an');
  const uebernehmen = () => { if (!selbst) { selbst = true; laserAus(); } };

  zeige(1);
  addEventListener('load', () => folien.forEach((_, i) => { new Image().src = bild(i + 1); }));
  alle('.weiter').forEach(b => b.onclick = () => { uebernehmen(); zeige(nr + 1); });
  alle('.zurueck').forEach(b => b.onclick = () => { uebernehmen(); zeige(nr - 1); });

  // Laserpointer: mit der Maus sofort, mit dem Finger wie in der App erst nach kurzem Halten, sonst könnte man hier nicht scrollen.
  let halten, start;
  const punkt = e => { const r = feld.getBoundingClientRect(); laser(Math.min(1, Math.max(0, (e.clientX - r.left) / r.width)), Math.min(1, Math.max(0, (e.clientY - r.top) / r.height))); };
  const los = () => { clearTimeout(halten); start = null; laserAus(); };
  feld.addEventListener('pointerdown', e => {
    uebernehmen();
    if (e.pointerType === 'mouse') return;
    start = e; halten = setTimeout(() => { feld.setPointerCapture(e.pointerId); punkt(start); }, 200);
  });
  feld.addEventListener('pointermove', e => {
    if (e.pointerType === 'mouse') { uebernehmen(); punkt(e); return; }
    if (!start) return;
    if (demo.classList.contains('an')) punkt(e);
    else if (Math.hypot(e.clientX - start.clientX, e.clientY - start.clientY) > 12) los(); else if (e.pointerId === start.pointerId) start = e;
  });
  for (const ende of ['pointerup', 'pointercancel', 'pointerleave']) feld.addEventListener(ende, los);
  feld.addEventListener('touchmove', e => { if (demo.classList.contains('an') && selbst) e.preventDefault(); }, { passive: false });
  feld.addEventListener('contextmenu', e => e.preventDefault());

  // Notizen größer und kleiner, Uhr, Wechsel zur Mitarbeit
  let groesse = 13;
  const schrift = d => () => { groesse = Math.min(21, Math.max(11, groesse + d)); $('notiz').style.setProperty('--notiz', groesse + 'px'); };
  $('kleiner').onclick = schrift(-2); $('groesser').onclick = schrift(2);
  const seit = Date.now();
  setInterval(() => { const s = Math.floor((Date.now() - seit) / 1000); $('uhr').textContent = `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`; }, 1000);
  const ansicht = m => () => {
    uebernehmen();
    $('folien').hidden = m; $('mitarbeit').hidden = !m;
    $('zuFolien').setAttribute('aria-pressed', !m); $('zuMitarbeit').setAttribute('aria-pressed', m);
  };
  $('zuFolien').onclick = ansicht(false); $('zuMitarbeit').onclick = ansicht(true);

  // Sitzplan: einmal tippen zählt, doppelt tippen nimmt zurück
  const heute = { Ben: 1, Emma: 2, Klara: 1, Leo: 1, Mia: 3, Paul: 2 };
  const plan = 'Anna Ben - Clara David Emma Felix - Greta Hannes Ida Jonas - Klara Leo Mia Noah - Olga Paul'.split(' ');
  const summe = () => { $('heute').textContent = `heute: ${Object.values(heute).reduce((a, b) => a + b, 0)} ×`; };
  for (const name of plan) {
    if (name === '-') { $('plan').append(document.createElement('span')); continue; }
    const b = document.createElement('button'), zeichen = document.createElement('b');
    let warten;
    const male = () => { const n = heute[name] || 0; b.dataset.n = Math.min(3, n); zeichen.textContent = ['', '~', '+', '++'][Math.min(3, n)]; summe(); };
    const zaehle = d => { heute[name] = Math.max(0, (heute[name] || 0) + d); male(); };
    b.append(name, zeichen);
    b.onclick = () => { if (warten) { clearTimeout(warten); warten = 0; zaehle(-1); } else warten = setTimeout(() => { warten = 0; zaehle(1); }, 280); };
    $('plan').append(b); male();
  }

  // Vorführung, bis jemand selbst bedient: Der Punkt wandert von Ziel zu Ziel. Nur solange die Leinwand zu sehen ist.
  let sichtbar = true;
  new IntersectionObserver(e => { sichtbar = e[0].isIntersecting; }).observe($('wand'));
  if (matchMedia('(prefers-reduced-motion: reduce)').matches) laser(...folien[0][2][0]);
  else {
    const lauf = t => {
      if (selbst) return;
      requestAnimationFrame(lauf);
      if (!sichtbar) return;
      const ziele = folien[nr - 1][2], takt = t / 2200, i = Math.floor(takt) % ziele.length, k = Math.min(1, (takt % 1) * 1.7), s = k * k * (3 - 2 * k);
      const [a, b] = [ziele[i], ziele[(i + 1) % ziele.length]];
      laser(a[0] + (b[0] - a[0]) * s, a[1] + (b[1] - a[1]) * s);
    };
    requestAnimationFrame(lauf);
  }
}

// Die Startseite ist eine Präsentation, das iPhone darauf ihre Fernbedienung. Nur die Scrollposition bestimmt, wie die Folien liegen;
// Rad, Finger, Tasten und iPhone verschieben sie. Ohne Skript und in sehr niedrigen Fenstern stehen die Folien einfach untereinander.
{
  const $ = id => document.getElementById(id), alle = s => document.querySelectorAll(s), html = document.documentElement, buehne = $('buehne'), leinwand = $('leinwand'), feld = $('feld');
  const folien = [...alle('.folie')], N = folien.length, grenze = (v, a, b) => Math.min(b, Math.max(a, v)), zufall = (a, b) => a + Math.random() * (b - a);
  const hoch = matchMedia('(min-height: 481px)'), ruhig = matchMedia('(prefers-reduced-motion: reduce)');
  const LASER = 2, MELDEN = 3, LAUT = 4, PRIVAT = 5, SCHLUSS = 6;   // Folien, auf denen die Klasse etwas Eigenes tut, ab 0 gezählt

  // Download fürs Gerät des Besuchers. Ein iPad gibt sich als Mac aus, hat aber einen Touchscreen. Unbekannt: Der Knopf führt zu allen.
  const ua = navigator.userAgent, geraet = /iPhone|iPad/.test(ua) || (/Macintosh/.test(ua) && navigator.maxTouchPoints > 1) ? 'ios' : /Android/.test(ua) ? 'android' : /Windows/.test(ua) ? 'windows' : /Macintosh/.test(ua) ? 'mac' : '';
  if (geraet) {
    html.dataset.geraet = geraet;
    const seiner = document.querySelector(`[data-fuer=${geraet}]`), oben = seiner.cloneNode(true);
    seiner.classList.add('seiner'); oben.id = 'holen'; $('holen').replaceWith(oben); $('andere').hidden = false;
    if (oben.href) oben.onclick = () => geh(N);   // der Handzettel sagt, wie es nach dem Laden weitergeht
  }

  // Planeten: Name, Mitte, Radius, Farbe
  $('planeten').innerHTML = [['Merkur', 122, 13, '#c9c3e6'], ['Venus', 204, 21, '#ffbf69'], ['Erde', 288, 23, '#74d4ff'], ['Mars', 364, 17, '#ff6b21'], ['Jupiter', 480, 66, '#ffb38a'], ['Saturn', 664, 50, '#ffe02e'], ['Uranus', 820, 34, '#9ff0e8'], ['Neptun', 930, 32, '#5b7bff']].map(([n, x, r, f]) =>
    `<g>${n === 'Saturn' ? `<ellipse cx="${x}" cy="110" rx="92" ry="20" fill="none" stroke="#ff86c0" stroke-width="10" transform="rotate(-14 ${x} 110)"/>` : ''}<circle data-ziel cx="${x}" cy="110" r="${r}" fill="${f}"/>${n === 'Jupiter' ? `<path d="M417 92h126M417 126h126" stroke="#ff6b21" stroke-width="13" opacity=".7"/>` : ''}<path d="M${x} ${110 - r}a${r} ${r} 0 0 1 0 ${2 * r}a${r * 1.35} ${r * 1.35} 0 0 0 0 ${-2 * r}z" fill="#1b1552" opacity=".28"/><text x="${x}" y="212">${n}</text></g>`).join('');

  // Die Klasse: Name, Kopf, Haar, Kleid, Haar hinter dem Kopf, Haar davor. Die ersten vier sitzen hinten.
  const T = '#15133a', O = '#ff7a3d', W = '#fff3dc', V = '#8b7bff', B = '#3f6bff', G = '#12a06c', Y = '#ffc400', R = '#ff3d4d', L = '#5a2ed1';
  const kinder = [
    ['Anna', O, T, W, 'M30 118c0-60 26-88 70-88s70 28 70 88v34c0 10-8 16-18 16H48c-10 0-18-6-18-16z', 'M39 100c-1-46 25-66 61-66s62 20 61 66c-40 7-82 7-122 0z'],
    ['David', V, T, O, '', 'M36 96a24 24 0 0 1 6-42a26 26 0 0 1 34-26a27 27 0 0 1 48 0a26 26 0 0 1 34 26a24 24 0 0 1 6 42c-12 4-16-10-20-20c-28 8-60 8-88 0c-4 10-8 24-20 20z'],
    ['Ben', O, W, Y, '', 'M37 104c-4-46 21-72 66-72 40 0 64 22 60 70-9-5-15-15-18-27-30 9-64 9-86 2-5 13-12 21-22 27z'],
    ['Paul', W, B, R, '', 'M34 104c-5-46 21-74 66-74s71 28 66 74l-15-15-11 13-15-15-14 15-14-15-15 15-13-13z'],
    ['Jonas', W, R, L, '', 'M36 102l-9-36 24 9-1-31 25 16 14-32 20 28 23-22 5 30 26-8-9 28 11 18c-20-7-42-11-66-11s-44 4-63 11z'],
    ['Emma', O, L, G, 'M4 132a27 27 0 1 1 54 0a27 27 0 1 1-54 0zM142 132a27 27 0 1 1 54 0a27 27 0 1 1-54 0z', 'M38 104c-2-46 24-70 62-70s64 24 62 70c-22-4-48-22-62-48c-14 26-40 44-62 48z'],
    ['Clara', V, T, B, 'M100-8a28 28 0 1 1 0 56a28 28 0 1 1 0-56z', 'M38 108c-2-50 24-74 62-74s64 24 62 74c-13-25-34-36-62-36s-49 11-62 36z'],
    ['Mia', L, Y, R, '', 'M20 122c0-66 30-100 80-100s80 34 80 100c0 48-24 88-80 88s-80-40-80-88zM50 112c0 34 18 56 50 56s50-22 50-56-18-52-50-52-50 18-50 52z'],
  ];
  $('klasse').innerHTML = kinder.map(([n, kopf, haar, kleid, hinten, vorn], i) => `<div class="kind${i < 4 ? ' hinten' : ''}${i % 4 === 3 ? ' links' : ''}" style="--x:${(i % 4) * 25 + (i < 4 ? 7 : 19)}%;--v:${-zufall(0, 6).toFixed(1)}s;--i:${i}">
    <svg viewBox="0 0 200 260"><path fill="${haar}" d="${hinten}"/><path fill="${kleid}" d="M8 262c0-54 36-84 92-84s92 30 92 84v90H8z"/><path fill="${kopf}" d="M80 150h40v36c0 12-40 12-40 0z"/><path d="M80 164c12 8 28 8 40 0v10c-12 8-28 8-40 0z" opacity=".2"/>
      <path fill="${kopf}" d="M27 116a13 13 0 1 1 26 0a13 13 0 1 1-26 0zM147 116a13 13 0 1 1 26 0a13 13 0 1 1-26 0zM100 44c42 0 60 24 60 64s-20 62-60 62-60-22-60-62 18-64 60-64z"/><path fill="${haar}" fill-rule="evenodd" d="${vorn}"/></svg>
    <i class="auge"></i><i class="auge"></i>${n === 'David' ? `<svg viewBox="0 0 200 260" fill="none" stroke="${T}" stroke-width="6"><circle cx="77" cy="113" r="25"/><circle cx="123" cy="113" r="25"/></svg>` : ''}<i class="balken"></i>
    <svg class="arm" viewBox="0 0 200 260"><path fill="${kopf}" d="M160 290V66a21 21 0 0 1 2-26V-8a8 8 0 0 1 16 0v32a22 22 0 0 1 18 38V290z"/><path fill="${kleid}" d="M152 330V178a26 26 0 0 1 52 0v152z"/></svg><b class="name">${n}</b></div>`).join('');
  const klasse = [...$('klasse').children].map((el, i) => ({ el, name: kinder[i][0], x: 0, y: 0, ax: 0, ay: 0, zx: 0, zy: 0, bis: 0, traege: zufall(.1, .24) }));
  const paul = klasse[3]; paul.el.classList.add('schlaeft');

  // iPhone: Folie, nächste Folie und Übersicht sind dieselben Folien in kleineren Rahmen, denn deren Maße hängen nur am Rahmen
  const mini = (ziel, n) => {
    const kopie = folien[n].cloneNode(true);
    kopie.classList.add(kopie.id);
    kopie.querySelectorAll('.notiz').forEach(e => e.remove());
    for (const e of [kopie, ...kopie.querySelectorAll('[id]')]) e.removeAttribute('id');
    kopie.removeAttribute('style'); kopie.inert = true;
    ziel.replaceChildren(kopie);
  };
  let nr = -1, soll = null, dunkel = false, selbstGewaehlt = false;
  const schwarz = an => { dunkel = an; if (an) klasse.forEach(k => k.el.classList.remove('meldet', 'redet')); buehne.classList.toggle('schwarz', an || nr === SCHLUSS); buehne.classList.toggle('aus', an); $('schwarz').textContent = an ? 'Bild wieder an' : 'Bildschirm schwarz'; };
  const ansicht = m => { $('folien').hidden = m; $('mitarbeit').hidden = !m; $('zuFolien').setAttribute('aria-pressed', !m); $('zuMitarbeit').setAttribute('aria-pressed', m); };
  const zeige = n => {
    if (n === nr) return;
    const erste = nr < 0;
    nr = n;
    buehne.dataset.folie = n;
    mini(feld, n);
    $('naechste').hidden = n === N - 1; $('ende').hidden = n < N - 1;
    if (n < N - 1) mini($('naechste'), n + 1);
    $('notiz').innerHTML = folien[n].querySelector('.notiz').innerHTML; $('notiz').scrollTop = 0;
    alle('.zahl').forEach(z => z.textContent = `${n + 1} / ${N}`);
    if (!erste) $('ansage').textContent = `Folie ${n + 1} von ${N}: ${folien[n].querySelector('h1, h2').textContent}`;
    schwarz(false); menue(false); $('uebersicht').hidden = true;
    if (!selbstGewaehlt) ansicht(n === MELDEN);
    if (n) paul.el.classList.remove('schlaeft');
    klasse.forEach(k => k.el.classList.remove('meldet', 'redet'));
  };

  // Blättern. H ist die Höhe einer Folie, `soll` das Ziel, solange die Seite noch dorthin rollt.
  let H = 1, stelle = 0, reise = 0, ruhe = 0;   // ruhe: die Folie, auf der zuletzt Halt war
  const lege = () => {
    if (!html.classList.contains('js')) return;
    stelle = (scrollY - $('schau').offsetTop) / H;
    html.classList.toggle('schauen', soll === null && $('handzettel').getBoundingClientRect().top > 1);   // Safari klappt seine Leiste ein, dann beginnt der Handzettel tiefer als bei N
    folien.forEach((f, i) => {
      const t = stelle - i, da = ruhig.matches ? Math.abs(t) <= .5 || (i === N - 1 && t > 0) : t > -1 && (t < 1 || i === N - 1);
      f.style.visibility = da ? 'visible' : 'hidden';
      if (!da || ruhig.matches) { f.style.transform = ''; return; }
      const rein = 1 - grenze((t + 1) / .68, 0, 1), raus = i === N - 1 ? 0 : grenze((t - .4) / .6, 0, 1);   // erst kommt die neue, dann geht die alte
      f.style.transform = rein || raus ? `translateX(${rein * rein * 112 - raus * raus * 118}%) rotate(${rein * 9 - raus * 6}deg)` : '';
    });
    zeige(soll ?? grenze(Math.round(stelle), 0, N - 1));
  };
  const halt = () => { cancelAnimationFrame(reise); soll = null; };
  const geh = n => {   // N ist der Handzettel
    n = grenze(n, 0, N);
    const von = scrollY, nach = $('schau').offsetTop + n * H + (n === N ? buehne.offsetHeight - H : 0), start = performance.now();
    halt(); soll = Math.min(n, N - 1);
    html.classList.remove('schauen');   // Einrasten stört beim Rollen
    const lauf = jetzt => {
      const k = ruhig.matches ? 1 : grenze((jetzt - start) / 620, 0, 1);   // das Bild kann vor `start` begonnen haben
      if (k === 1) { soll = null; ruhe = n; }
      scrollTo({ top: von + (nach - von) * (1 - (1 - k) ** 3), behavior: 'instant' });
      lege();
      if (k < 1) reise = requestAnimationFrame(lauf);
    };
    reise = requestAnimationFrame(lauf);
  };
  const blaettre = d => geh((soll ?? grenze(Math.round(stelle), 0, N)) + d);
  // Mit dem Finger rastet der Browser die Folien selbst ein (style.css). Mausrad und Trackpad schieben die nächste nur an, danach legt sie sich von selbst hin:
  // Das Einrasten des Browsers würde sie nach einer einzelnen Raste des Mausrads wieder zurückziehen.
  const zeiger = matchMedia('(hover: hover)');
  let warten, beruehrt = false;
  const rasten = () => {
    clearTimeout(warten);
    if (soll !== null || beruehrt || !zeiger.matches || !html.classList.contains('js')) return;
    const weg = stelle - ruhe;
    if (stelle > N - .02) ruhe = N;
    else if (Math.abs(stelle - Math.round(stelle)) < .003) ruhe = Math.round(stelle);
    else geh(Math.abs(weg) < .01 ? ruhe : Math.abs(weg) < .5 ? ruhe + Math.sign(weg) : Math.round(stelle));   // ein kleiner Schubs reicht, ein weiter Schwung überspringt nichts
  };
  addEventListener('scroll', () => { lege(); clearTimeout(warten); warten = setTimeout(rasten, 120); }, { passive: true });
  addEventListener('scrollend', rasten);
  for (const e of ['wheel', 'touchstart']) addEventListener(e, a => { beruehrt = e === 'touchstart'; if (soll !== null && !a.target.closest('button')) { halt(); lege(); } }, { passive: true });   // schnelles Tippen auf „Weiter“ hält nicht an
  for (const e of ['touchend', 'touchcancel']) addEventListener(e, () => { beruehrt = false; }, { passive: true });
  alle('.weiter').forEach(b => b.onclick = () => blaettre(1));
  alle('.zurueck').forEach(b => b.onclick = () => blaettre(-1));
  addEventListener('keydown', e => {   // Tasten wie in PowerPoint, auch für Presenter
    if (!html.classList.contains('js') || stelle > N - .5 || e.metaKey || e.ctrlKey || e.altKey) return;
    if (e.key === 'Escape') { menue(false); uebersicht(false); return; }
    if ((e.key === ' ' || e.key === 'Enter') && e.target.closest('a, button')) return;
    const d = { ArrowRight: 1, ArrowDown: 1, PageDown: 1, ' ': e.shiftKey ? -1 : 1, ArrowLeft: -1, ArrowUp: -1, PageUp: -1 }[e.key];
    if (d) blaettre(d); else if (e.key === 'b' || e.key === 'B' || e.key === '.') schwarz(!dunkel); else if (e.key === 'Home') geh(0); else return;
    e.preventDefault();
  });

  // Laserpointer: mit der Maus sofort, mit dem Finger wie in der App erst nach kurzem Halten, sonst könnte man hier nicht scrollen.
  const punkt = { x: .5, y: .3, an: false }, maus = { x: 0, y: 0, zeit: -1e9 };
  let selbst = false, halten, finger = null, B0 = { width: 1, height: 1, left: 0, top: 0 };
  const zeig = e => { Object.assign(punkt, { x: grenze(e.offsetX / feld.clientWidth, 0, 1), y: grenze(e.offsetY / feld.clientHeight, 0, 1), an: true }); selbst = true; };
  const los = () => { clearTimeout(halten); finger = null; punkt.an = false; };
  feld.addEventListener('pointerdown', e => {
    if (e.pointerType === 'mouse') return;
    finger = e; halten = setTimeout(() => { feld.setPointerCapture(e.pointerId); zeig(finger); }, 200);
  });
  feld.addEventListener('pointermove', e => {
    if (e.pointerType === 'mouse' || (finger && punkt.an && selbst)) { zeig(e); return; }
    if (finger && Math.hypot(e.offsetX - finger.offsetX, e.offsetY - finger.offsetY) > 12) los();
  });
  for (const ende of ['pointerup', 'pointercancel', 'pointerleave']) feld.addEventListener(ende, los);
  feld.addEventListener('touchmove', e => { if (finger && punkt.an) e.preventDefault(); }, { passive: false });
  feld.addEventListener('contextmenu', e => e.preventDefault());
  buehne.addEventListener('pointermove', e => { if (e.pointerType === 'mouse') Object.assign(maus, { x: e.clientX, y: e.clientY, zeit: performance.now() }); });

  // Menü, Übersicht, Notizgröße, Uhr
  const menue = an => { $('menue').hidden = !an; $('mehr').setAttribute('aria-expanded', an); };
  const uebersicht = an => {
    $('uebersicht').hidden = !an;
    if (an) $('alle').replaceChildren(...folien.map((_, n) => { const b = document.createElement('button'), m = document.createElement('div'); m.className = 'mini'; mini(m, n); b.append(m, n + 1); b.ariaLabel = `Folie ${n + 1}`; b.ariaCurrent = n === nr; b.onclick = () => { uebersicht(false); geh(n); }; return b; }));
  };
  let seit = Date.now(), groesse = 13;
  const uhr = () => { const s = Math.floor((Date.now() - seit) / 1000); $('uhr').textContent = `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`; };
  const nullen = () => { seit = Date.now(); uhr(); menue(false); }, schrift = d => () => { groesse = grenze(groesse + d, 11, 23); $('notiz').style.setProperty('--notiz', groesse + 'px'); };
  setInterval(uhr, 1000);
  $('uhr').onclick = $('nullen').onclick = nullen;
  $('kleiner').onclick = schrift(-2); $('groesser').onclick = schrift(2);
  $('mehr').onclick = () => menue($('menue').hidden);
  $('schwarz').onclick = () => { schwarz(!dunkel); menue(false); };
  $('zurUebersicht').onclick = () => { menue(false); uebersicht(true); };
  $('beenden').onclick = () => { menue(false); geh(N); };
  $('fertig').onclick = () => uebersicht(false);
  addEventListener('click', e => { if (e.target.closest('a[href="#laden"]')) html.classList.remove('schauen'); });   // sonst holt das Einrasten den Sprung zum Handzettel zurück
  document.querySelector('#f7 .ende a').onclick = e => { e.preventDefault(); geh(N); };
  $('zuFolien').onclick = () => { selbstGewaehlt = true; ansicht(false); }; $('zuMitarbeit').onclick = () => { selbstGewaehlt = true; menue(false); ansicht(true); };
  addEventListener('pointerdown', e => { if (!e.target.closest('#menue, #mehr')) menue(false); });

  // Sitzplan: einmal tippen zählt, doppelt tippen nimmt zurück
  const heute = { Ben: 1, Emma: 2, Clara: 1, Mia: 3 };
  for (const k of klasse) {
    const b = document.createElement('button'), zeichen = document.createElement('b');
    let warten;
    const male = () => { const n = Math.min(3, heute[k.name] || 0); b.dataset.n = n; zeichen.textContent = ['', '~', '+', '++'][n]; k.el.querySelector('.name').dataset.zeichen = ` ${zeichen.textContent}`; $('heute').textContent = `heute: ${Object.values(heute).reduce((a, b) => a + b, 0)} ×`; };
    const zaehle = d => { heute[k.name] = Math.max(0, (heute[k.name] || 0) + d); male(); if (d > 0 && k.el.classList.contains('meldet')) { k.el.classList.add('notiert'); setTimeout(() => k.el.classList.remove('meldet', 'notiert'), 1100); } };
    b.append(k.name, zeichen);
    b.onclick = () => { if (warten) { clearTimeout(warten); warten = 0; zaehle(-1); } else warten = setTimeout(() => { warten = 0; zaehle(1); }, 280); };
    $('plan').append(b); male();
  }
  // Auf Folie 4 zeigen immer wieder welche auf, auf Folie 5 wird getratscht, bis die Leinwand schwarz ist.
  const worte = ['bla bla', 'haha!', 'psst!', 'echt?', 'und dann …', 'was?', 'hihi', 'na und?'];
  setInterval(() => {
    if (document.hidden || dunkel || (nr !== MELDEN && nr !== LAUT)) return;
    const art = nr === MELDEN ? 'meldet' : 'redet', dran = k => k?.el.classList.contains(art);
    const still = klasse.filter((k, i) => ![i - 1, i, i + 1, 9 - i].some(n => dran(klasse[n]))), k = still[Math.floor(Math.random() * still.length)];   // Nachbarn und Paul mit Clara nie zugleich, sonst liegen ihre Schilder übereinander
    if (!k || klasse.filter(dran).length > 2) return;
    k.el.querySelector('.name').textContent = nr === MELDEN ? k.name : worte[Math.floor(Math.random() * worte.length)];
    k.el.classList.add(art);
    if (nr === LAUT) setTimeout(() => k.el.classList.remove(art), 1800);
  }, 700);

  // Ein Bild je Durchlauf: Punkt setzen, Augen nachführen. Läuft nur, solange die Bühne zu sehen ist.
  let sichtbar = true;
  new IntersectionObserver(e => { sichtbar = e[0].isIntersecting; if (sichtbar) requestAnimationFrame(bild); }).observe(leinwand);
  const ort = e => { const r = e.getBoundingClientRect(); return [(r.left + r.width / 2 - B0.left) / B0.width, (r.top + r.height / 2 - B0.top) / B0.height]; };
  let laeuft = 0;
  const bild = jetzt => {
    if (!sichtbar || jetzt === laeuft) return;
    laeuft = jetzt;
    requestAnimationFrame(bild);
    if (!html.classList.contains('js')) return;
    const mausNeu = jetzt - maus.zeit < 2500, ziele = !selbst && !mausNeu && soll === null && !ruhig.matches && !dunkel && (nr === 0 || nr === LASER) ? folien[nr].querySelectorAll('[data-ziel]') : [];
    if (ziele.length) {   // Vorführung, bis jemand selbst zeigt
      const takt = jetzt / 1500, i = Math.floor(takt) % ziele.length, k = Math.min(1, (takt % 1) * 1.8), s = k * k * (3 - 2 * k), a = ort(ziele[i]), b = ort(ziele[(i + 1) % ziele.length]);
      Object.assign(punkt, { x: a[0] + (b[0] - a[0]) * s, y: a[1] + (b[1] - a[1]) * s, an: true });
    } else if (!selbst) punkt.an = false;
    buehne.classList.toggle('an', punkt.an && !dunkel);
    $('laser').style.translate = `${punkt.x * B0.width}px ${punkt.y * B0.height}px`;
    feld.parentNode.style.setProperty('--x', punkt.x * 100 + '%'); feld.parentNode.style.setProperty('--y', punkt.y * 100 + '%');

    const zuDir = dunkel || nr === SCHLUSS, ziel = punkt.an ? [punkt.x * B0.width, punkt.y * B0.height] : mausNeu ? [maus.x - B0.left, maus.y - B0.top] : null;
    for (const k of klasse) {
      if (zuDir || k.el.classList.contains('meldet')) k.zx = k.zy = 0;
      else if (nr === LAUT || (nr === PRIVAT && !ziel) || (!ziel && nr !== 1)) { if (jetzt > k.bis) { const w = zufall(0, 6.3); [k.zx, k.zy, k.bis] = [Math.cos(w), Math.sin(w) * .6, jetzt + zufall(500, 2200)]; } }
      else { const [x, y] = ziel ?? [B0.width * .9, B0.height * .52], dx = x - k.x, dy = y - k.y, l = Math.hypot(dx, dy), m = Math.min(1, l / 60) / (l || 1); k.zx = dx * m; k.zy = dy * m; if (l < B0.height * .13) paul === k && k.el.classList.remove('schlaeft'); }
      k.ax += (k.zx - k.ax) * k.traege; k.ay += (k.zy - k.ay) * k.traege;
      k.el.style.setProperty('--bx', (k.ax * 40).toFixed(1) + '%'); k.el.style.setProperty('--by', (k.ay * 40).toFixed(1) + '%');
    }
  };

  const mass = () => {
    html.classList.toggle('js', hoch.matches);
    if (!hoch.matches) { folien.forEach(f => f.removeAttribute('style')); html.classList.remove('schauen'); return; }
    const vorher = H, n = Math.round(stelle);
    H = $('mass').offsetHeight;
    B0 = leinwand.getBoundingClientRect(); B0 = { width: B0.width, height: B0.height, left: B0.left, top: 0 };
    buehne.style.setProperty('--breite', Math.round(B0.width)); buehne.style.setProperty('--hoehe', Math.round(B0.height));
    buehne.style.setProperty('--s', Math.min(B0.height / 790, B0.width * .0062 / 7.9));
    for (const k of klasse) { k.x = k.el.offsetLeft; k.y = $('klasse').offsetTop + k.el.offsetTop + k.el.offsetHeight * .43; }
    if (vorher > 1 && H !== vorher && stelle < N - .02) { halt(); ruhe = n; scrollTo({ top: $('schau').offsetTop + n * H, behavior: 'instant' }); }   // neue Fenstergröße, dieselbe Folie
    lege();
  };
  // Am Seitenende sitzt nur noch Paul da
  $('pause').append(paul.el.cloneNode(true));
  $('pause').firstChild.classList.remove('hinten');

  $('schau').style.setProperty('--n', N);
  $('schau').insertAdjacentHTML('beforeend', folien.map((_, i) => `<i class="halt" style="top:calc(${i} * 100svh)"></i>`).join('') + '<i class="halt" style="top:100%"></i>');
  mass(); addEventListener('resize', mass); addEventListener('load', mass);
  requestAnimationFrame(bild);
  if (location.hash.length > 1) { html.classList.remove('schauen'); $(location.hash.slice(1))?.scrollIntoView({ behavior: 'instant' }); }   // erst jetzt stimmen die Höhen
}

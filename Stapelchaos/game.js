/* STAPELCHAOS – Einzelspieler-Bestenliste + lokaler Mehrspieler (2–4, abwechselnd am selben Gerät) */
(() => {
'use strict';
const { Engine, Bodies, Body, Composite } = Matter;

/* ---------- Konstanten ---------- */
const PLAYER_COLORS = ['#ff5d73', '#3fb8ff', '#ffd23f', '#5be37d'];
const PALETTE = ['#ff6b6b', '#ffa94d', '#ffd43b', '#69db7c', '#38d9a9', '#4dabf7', '#9775fa', '#f783ac'];
const TABLE_TOP = 0;                            // Tischplatte = Standfläche der Steine (Weltkoordinate y = 0)
const CAM_BASE = 0.72;                          // Brett sitzt anfangs bei 72 % der Bildhöhe
const FALL_BOTTOM = 25;                         // Unterkante tiefer als die Tischplatte => vom Tisch gefallen
const TABLE_RX = 380, TABLE_RY = 80, TABLE_TH = 28;   // runder Tisch (Halbachsen, Plattendicke)
const ROOM_ZOOM = 1.45;                         // Raum (Couch usw.) wird größer als die Steine gezeichnet
const COLLAPSE_DIST = 35;                       // alter Stein bewegt sich so weit => Einsturz
const HOVER_DROP = 26;                          // so tief fällt der Stein nur noch (Abstand Unterkante Stein <-> Turmspitze)
const STEP = 1000 / 60;
const AIM_TIME = 10.0;                          // so lange hat man pro Zug, danach fällt der Stein automatisch
const STAND_TIME = 5.0;                         // Turm muss nach dem Aufprall so lange stehen, dann wird er fest
const LS_BOARD = 'stapelchaos.board.v1';           // Klassisch (alt, bleibt erhalten)
const LS_BOARD_HOUSE = 'stapelchaos.board.house.v1';
const LS_THEME = 'stapelchaos.theme.v1';
const boardKey = (t) => (t === 'house' ? LS_BOARD_HOUSE : LS_BOARD);
const LS_NAME = 'stapelchaos.name.v1';

/* ---------- DOM ---------- */
const $ = (id) => document.getElementById(id);
const cv = $('cv');
let ctx = cv.getContext('2d');
const screens = ['menu', 'soloSetup', 'multiSetup', 'board', 'result'];
function showScreen(id) { screens.forEach(s => $(s).classList.toggle('show', s === id)); $('topbtns').classList.toggle('show', id !== 'menu' && id !== 'soloSetup' && id !== 'multiSetup' && id !== 'board' && id !== 'result' && G.mode !== 'menu'); }

/* ---------- Physik ---------- */
const engine = Engine.create({ positionIterations: 10, velocityIterations: 8 });
engine.gravity.y = 0.65;
const world = engine.world;
const table = Bodies.rectangle(0, TABLE_TOP + 100, TABLE_RX * 2, 200, { isStatic: true, friction: 0.8, frictionStatic: 1 });
Composite.add(world, [table]);

function makeBody(spec, x, y, angle) {
  const o = { friction: 0.9, frictionStatic: 1.3, restitution: 0.02, density: 0.002, slop: 0.06, frictionAir: 0.012, angle: angle || 0 };
  let b;
  if (spec.kind === 'tri') b = Bodies.polygon(x, y, 3, spec.r, o);
  else if (spec.kind === 'circle') b = Bodies.circle(x, y, spec.r, o);
  else b = Bodies.rectangle(x, y, spec.w, spec.h, o);
  return b;
}

const SPECS = {
  plank:  () => ({ kind: 'plank',  w: 130, h: 24, eyeDX: 12, eyeR: 4.5 }),
  square: () => ({ kind: 'square', w: 56,  h: 56, eyeDX: 11, eyeR: 6, mouth: true }),
  tall:   () => ({ kind: 'tall',   w: 30,  h: 92, eyeDX: 6,  eyeR: 5, mouth: true }),
  small:  () => ({ kind: 'small',  w: 46,  h: 30, eyeDX: 9,  eyeR: 5 }),
  tri:    () => ({ kind: 'tri',    r: 44,  eyeDX: 9, eyeR: 5, eyeDY: 4, mouth: true }),
  circle: () => ({ kind: 'circle', r: 25,  eyeDX: 9, eyeR: 6, mouth: true }),
};
const pick = (arr) => arr[Math.floor(Math.random() * arr.length)];
const COV = ['#c0392b', '#2e86c1', '#27ae60', '#8e44ad', '#e67e22', '#16a085', '#d4a017'];
const HSPECS = {
  book:    () => ({ kind: 'rect', art: 'book', w: 112, h: 22, fill: pick(COV), eyeDX: 12, eyeR: 4 }),
  tome:    () => ({ kind: 'rect', art: 'book', w: 92, h: 36, fill: pick(COV), eyeDX: 12, eyeR: 5, mouth: true }),
  mug:     () => ({ kind: 'rect', art: 'mug', w: 42, h: 46, fill: pick(['#ffffff', '#f4c542', '#e06c75', '#61afef']), eyeDX: 9, eyeR: 5, mouth: true }),
  can:     () => ({ kind: 'rect', art: 'can', w: 38, h: 54, fill: pick(['#d9534f', '#5cb85c', '#f0ad4e', '#5bc0de']), eyeDX: 8, eyeR: 4.5, eyeDY: -4, mouth: true }),
  pizza:   () => ({ kind: 'rect', art: 'pizza', w: 124, h: 16, fill: '#c99a5b', eyeDX: 16, eyeR: 3.5 }),
  shoebox: () => ({ kind: 'rect', art: 'shoebox', w: 92, h: 42, fill: pick(['#e67e22', '#3498db', '#9b59b6']), eyeDX: 12, eyeR: 5, eyeDY: 3, mouth: true }),
  pillow:  () => ({ kind: 'rect', art: 'pillow', w: 100, h: 38, fill: pick(['#f4a3b8', '#9ad0f5', '#f7dc6f', '#a9dfbf']), eyeDX: 13, eyeR: 5, mouth: true }),
  remote:  () => ({ kind: 'rect', art: 'remote', w: 92, h: 18, fill: '#2d3436', eyeDX: 10, eyeR: 3.5 }),
  bottle:  () => ({ kind: 'rect', art: 'bottle', w: 26, h: 88, fill: '#2e8b57', eyeDX: 5, eyeR: 4, eyeDY: -6 }),
  cereal:  () => ({ kind: 'rect', art: 'cereal', w: 46, h: 82, fill: pick(['#e74c3c', '#3498db', '#f39c12']), eyeDX: 9, eyeR: 5, eyeDY: -8, mouth: true }),
  phone:   () => ({ kind: 'rect', art: 'phone', w: 34, h: 64, fill: '#1d1f27', eyeDX: 7, eyeR: 4.5, eyeDY: -4, mouth: true }),
  toast:   () => ({ kind: 'rect', art: 'toast', w: 52, h: 52, fill: '#c68642', eyeDX: 11, eyeR: 5.5, mouth: true }),
  cheese:  () => ({ kind: 'tri', art: 'cheese', r: 42, fill: '#f6c744', eyeDX: 8, eyeR: 5, eyeDY: 0, mouth: true }),
  roll:    () => ({ kind: 'circle', art: 'roll', r: 23, fill: '#f5f5f0', eyeDX: 11, eyeR: 5.5 }),
  tennis:  () => ({ kind: 'circle', art: 'tennis', r: 18, fill: '#d4e82a', eyeDX: 6, eyeR: 4.5 }),
  cookie:  () => ({ kind: 'circle', art: 'cookie', r: 18, fill: '#c98f4e', eyeDX: 6, eyeR: 4.5, mouth: true }),
};
function pickSpec(n, theme) {
  // Schwierigkeitsstufen: anfangs nur breite, stabile Formen; Kniffliges kommt erst später
  const house = theme === 'house';
  const table = house ? HSPECS : SPECS;
  let pool;
  if (n === 0) pool = house ? [['book', 3], ['tome', 3], ['shoebox', 3], ['pizza', 1]] : [['plank', 3], ['square', 3]];   // erster Stein: sicher
  else {
    pool = house
      ? [['book', 4], ['tome', 3], ['shoebox', 3], ['pizza', 2], ['pillow', 3], ['toast', 3], ['mug', 2], ['can', 2]]
      : [['plank', 5], ['square', 4], ['small', 3]];
    if (n >= 5) pool.push(...(house ? [['phone', 2], ['remote', 2], ['bottle', 1.5], ['cereal', 2]] : [['tall', 3]]));
    if (n >= 8) pool.push([house ? 'cheese' : 'tri', 2]);
    if (n >= 12) pool.push(house ? ['roll', 1.5] : ['circle', 1.5]);
    if (n >= 15) pool.push(...(house ? [['tennis', 1.5], ['cookie', 1], ['cheese', 1]] : [['tri', 1], ['circle', 1.5]]));
  }
  const total = pool.reduce((s, p) => s + p[1], 0);
  let r = Math.random() * total;
  for (const [k, w] of pool) { if ((r -= w) <= 0) return table[k](); }
  return table[pool[0][0]]();
}

/* ---------- Auswahl (3 Steine pro Zug), Schwierigkeit steigt ---------- */
const TIERS = {   // 1 = leicht, 2 = mittel, 3 = schwer
  classic: { 1: ['plank', 'square', 'small'], 2: ['tall'], 3: ['tri', 'circle'] },
  house:   { 1: ['book', 'tome', 'shoebox', 'pizza', 'pillow', 'toast'], 2: ['mug', 'can', 'phone', 'remote', 'bottle', 'cereal'], 3: ['cheese', 'roll', 'tennis', 'cookie'] },
};
const NAMES = { plank: 'Brett', square: 'Würfel', tall: 'Latte', small: 'Klotz', tri: 'Dreieck', circle: 'Kugel', book: 'Buch', tome: 'Dickes Buch', mug: 'Tasse', can: 'Dose',
  pizza: 'Pizzakarton', shoebox: 'Schuhkarton', pillow: 'Kissen', remote: 'Fernbedienung', bottle: 'Flasche', cereal: 'Cornflakes', phone: 'Handy',
  toast: 'Toast', cheese: 'Käse', roll: 'Klopapier', tennis: 'Tennisball', cookie: 'Keks' };
const TIER_COL = { 1: '#5be37d', 2: '#ffb347', 3: '#ff5d73' };
function tierWeights(n) {                 // [leicht, mittel, schwer]: je höher der Turm, desto weniger Leichtes
  if (n < 3) return [1, 0, 0];
  if (n < 6) return [0.55, 0.45, 0];
  if (n < 9) return [0.25, 0.55, 0.2];
  if (n < 13) return [0, 0.6, 0.4];
  return [0, 0.35, 0.65];
}
function genOffers(n, theme) {
  const table = theme === 'house' ? HSPECS : SPECS, tiers = TIERS[theme === 'house' ? 'house' : 'classic'];
  const used = new Set(), out = [];
  const w = tierWeights(n);
  for (let i = 0; i < 3; i++) {
    let t = 1, r = Math.random();
    for (let k = 0; k < 3; k++) { if ((r -= w[k]) < 0) { t = k + 1; break; } }
    let cand = tiers[t].filter(k => !used.has(k));
    if (!cand.length) cand = [1, 2, 3].filter(x => w[x - 1] > 0).flatMap(x => tiers[x]).filter(k => !used.has(k));
    if (!cand.length) cand = tiers[t];
    const key = pick(cand); used.add(key);
    const spec = table[key](); spec.key = key; spec.tier = t;
    out.push(spec);
  }
  // erster Stein: immer breit & sicher
  return out;
}

/* ---------- Spielzustand ---------- */
const G = {
  mode: 'menu',          // menu | solo | multi
  state: 'menu',         // menu | aim | settle | pause
  placed: [],            // letzter stabiler Turm [{spec,x,y,a,color,by}]
  bodies: [],            // Matter-Körper (gleiche Reihenfolge wie placed, ggf. + neuer Stein)
  cur: null,             // Schwebestein {spec,angle,color,preview}
  hx: 0, targetX: 0,     // Schwebe-X
  camTop: -600, shake: 0,
  settleT: 0, calmT: 0, failT: 0, collapsing: false, landed: false, landT: 0, aimT: 5, dragging: false, grabDX: 0, offers: [], sel: 0,
  lockUntil: 0,
  // Mehrspieler
  players: [], rounds: 3, round: 0, alive: [], turn: 0, snapAlive: [], streak: [], lastRoundStart: 0,
  // Einzelspieler
  name: '',
  theme: 'classic', swayT: 0, lastX: 0,
};
window.__G = G; // fürs Debuggen/Testen

let W = 0, H = 0, DPR = 1, scale = 1, viewH = 700;
function resize() {
  DPR = Math.min(window.devicePixelRatio || 1, 2);
  W = window.innerWidth; H = window.innerHeight;
  cv.width = W * DPR; cv.height = H * DPR;
  scale = Math.min(W / 700, H / 640);
  viewH = H / scale;
}
window.addEventListener('resize', resize); resize();

function towerTop() {
  let top = 0;
  for (let i = 0; i < G.placed.length; i++) {
    const b = G.bodies[i]; if (!b) continue;
    top = Math.min(top, b.bounds.min.y);
  }
  return top;
}
const stonesCount = () => G.placed.length;

/* ---------- Partikel ---------- */
const parts = [];
function burst(x, y, color, n = 14, power = 120) {
  for (let i = 0; i < n; i++) {
    const a = Math.random() * Math.PI * 2, s = power * (0.3 + Math.random());
    parts.push({ x, y, vx: Math.cos(a) * s, vy: Math.sin(a) * s - 40, life: 0.7 + Math.random() * 0.4, t: 0, c: color, r: 2 + Math.random() * 3 });
  }
}
function updateParts(dt) {
  for (let i = parts.length - 1; i >= 0; i--) {
    const p = parts[i]; p.t += dt; if (p.t > p.life) { parts.splice(i, 1); continue; }
    p.vy += 400 * dt; p.x += p.vx * dt; p.y += p.vy * dt;
  }
}
function drawParts() {
  for (const p of parts) { ctx.globalAlpha = 1 - p.t / p.life; ctx.fillStyle = p.c; ctx.fillRect(p.x - p.r / 2, p.y - p.r / 2, p.r, p.r); }
  ctx.globalAlpha = 1;
}

/* ---------- Sound ---------- */
let muted = localStorage.getItem('stapelchaos.mute') === '1';
let actx = null;
function tone(f, d = 0.12, type = 'square', vol = 0.06, slide = 0) {
  if (muted) return;
  try {
    actx = actx || new (window.AudioContext || window.webkitAudioContext)();
    const o = actx.createOscillator(), g = actx.createGain();
    o.type = type; o.frequency.value = f;
    if (slide) o.frequency.linearRampToValueAtTime(f + slide, actx.currentTime + d);
    g.gain.value = vol; g.gain.exponentialRampToValueAtTime(0.0001, actx.currentTime + d);
    o.connect(g); g.connect(actx.destination); o.start(); o.stop(actx.currentTime + d);
  } catch (e) { /* kein Audio – egal */ }
}
const sfx = {
  drop: () => tone(260, 0.1, 'triangle', 0.08, -120),
  ok:   () => { tone(520, 0.09, 'square', 0.05); setTimeout(() => tone(780, 0.12, 'square', 0.05), 80); },
  fail: () => { tone(220, 0.5, 'sawtooth', 0.08, -170); },
  win:  () => [523, 659, 784, 1047].forEach((f, i) => setTimeout(() => tone(f, 0.18, 'triangle', 0.08), i * 110)),
  turn: () => tone(660, 0.07, 'sine', 0.06),
};

/* ---------- Toast & HUD ---------- */
let toastTimer = 0;
function toast(text, ms = 1500, color) {
  const t = $('toast'); t.textContent = text; t.style.color = color || '#fff';
  t.classList.add('show'); clearTimeout(toastTimer);
  toastTimer = setTimeout(() => t.classList.remove('show'), ms);
}
function renderHUD() {
  const hud = $('hud');
  if (G.mode === 'solo') {
    const best = loadBoard()[0];
    hud.innerHTML = `<div class="chip big" style="color:var(--accent)">Steine: ${stonesCount()}<small>Höhe ${heightM().toFixed(1)} m${best ? ' · Rekord ' + best.score : ''}</small></div>`;
    $('roundInfo').style.display = 'none';
  } else if (G.mode === 'multi') {
    hud.innerHTML = G.players.map((p, i) => {
      const cls = ['chip', G.alive[G.turn] === i && G.state !== 'pause' ? 'active' : '', p.out ? 'out' : ''].join(' ');
      return `<div class="${cls}" style="border-color:${p.color};color:${p.color}"><span style="color:#fff">${esc(p.name)}</span><small style="color:#fff">${p.points} Pkt · ${p.total + p.roundStones} 🧱</small></div>`;
    }).join('');
    const ri = $('roundInfo'); ri.style.display = 'block';
    ri.textContent = `Runde ${G.round}/${G.rounds} · Steine im Turm: ${stonesCount()}`;
  } else { hud.innerHTML = ''; $('roundInfo').style.display = 'none'; }
}
const esc = (s) => String(s).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
const heightM = () => Math.max(0, -towerTop()) / 100;

/* ---------- Bestenliste ---------- */
function loadBoard(t = G.theme) { try { return JSON.parse(localStorage.getItem(boardKey(t))) || []; } catch (e) { return []; } }
function saveScore(name, score, height) {
  const b = loadBoard();
  const entry = { name, score, height: +height.toFixed(1), date: Date.now() };
  b.push(entry);
  b.sort((a, c) => c.score - a.score || c.height - a.height || a.date - c.date);
  const top = b.slice(0, 20);
  try { localStorage.setItem(boardKey(G.theme), JSON.stringify(top)); } catch (e) {}
  return { rank: top.indexOf(entry), top };
}
function boardHTML(top, highlight) {
  if (!top.length) return '<p class="sub">Noch keine Einträge – leg los!</p>';
  const rows = top.slice(0, 10).map((e, i) =>
    `<tr class="${i === highlight ? 'me' : ''}"><td>${i + 1}.</td><td>${esc(e.name)}</td><td class="n">${e.score} 🧱</td><td class="n">${e.height} m</td></tr>`).join('');
  return `<table><tr><th></th><th>Name</th><th class="n">Steine</th><th class="n">Höhe</th></tr>${rows}</table>`;
}

/* ---------- Turm auf-/abbauen ---------- */
function clearWorld() { for (const b of G.bodies) Composite.remove(world, b); G.bodies = []; }
function rebuild() {
  clearWorld();
  for (const s of G.placed) {
    const b = makeBody(s.spec, s.x, s.y, s.a); b.color = s.color;
    Composite.add(world, b); G.bodies.push(b);
  }
  freezeTower();
}
// Ist der Turm zur Ruhe gekommen, wird er eingefroren (statisch), bis der nächste Stein fällt.
// So kann er nicht mehr von allein wegdriften oder umkippen.
function freezeTower() { for (const b of G.bodies) { Body.setVelocity(b, { x: 0, y: 0 }); Body.setAngularVelocity(b, 0); Body.setStatic(b, true); } }
function thawTower() { for (const b of G.bodies) { if (!b.isStatic) continue; Body.setStatic(b, false); Body.setVelocity(b, { x: 0, y: 0 }); Body.setAngularVelocity(b, 0); } }
// Aufprall des neuen Steins: erst jetzt fängt der Turm an zu wackeln
Matter.Events.on(engine, 'collisionStart', ev => {
  if (G.state !== 'settle') return;
  const nb = G.bodies[G.bodies.length - 1];
  for (const p of ev.pairs) {
    if (p.bodyA !== nb && p.bodyB !== nb) continue;
    const other = p.bodyA === nb ? p.bodyB : p.bodyA;
    if (other === table && G.placed.length > 0) G.collapsing = true;       // am Turm vorbei auf den Tisch gefallen
    if (!G.landed) { G.landed = true; G.landT = 0; thawTower(); }
  }
});
function resetTower() { G.placed = []; clearWorld(); G.camTop = -CAM_BASE * viewH; }

/* ---------- Schwebestein ---------- */
function baseAngle(spec) { return spec.kind === 'tri' ? Math.PI / 2 : 0; }   // immer gerade/flach, Dreiecke mit der Spitze nach oben
function setCur(spec, color) {
  const ang = baseAngle(spec);
  G.cur = { spec, angle: ang, color, preview: makeBody(spec, 0, 0, ang) };
}
// Kleines Vorschaubild eines Steins für die Auswahlleiste
function renderSpecIcon(canvas, spec, color) {
  const dpr = 2, cw = canvas.clientWidth || 72, ch = canvas.clientHeight || 58;
  canvas.width = cw * dpr; canvas.height = ch * dpr;
  const b = makeBody(spec, 0, 0, baseAngle(spec));
  const w = b.bounds.max.x - b.bounds.min.x, h = b.bounds.max.y - b.bounds.min.y;
  const s = Math.min(1.25, (cw - 10) / w, (ch - 8) / h);
  const saved = ctx; ctx = canvas.getContext('2d');
  ctx.save(); ctx.scale(dpr, dpr); ctx.translate(cw / 2, ch / 2); ctx.scale(s, s);
  drawBlock(b, spec, color, false);
  ctx.restore(); ctx = saved;
}
function renderTray() {
  const tray = $('tray'); tray.innerHTML = '';
  G.offers.forEach((spec, i) => {
    const card = document.createElement('button'); card.className = 'card' + (i === G.sel ? ' sel' : '');
    card.innerHTML = `<span class="key">${i + 1}</span><span class="tier" style="background:${TIER_COL[spec.tier]}"></span><canvas></canvas><span class="nm">${NAMES[spec.key] || ''}</span>`;
    card.addEventListener('pointerdown', e => { e.preventDefault(); selectOffer(i); });
    tray.appendChild(card);
    renderSpecIcon(card.querySelector('canvas'), spec, G.cur ? G.cur.color : PALETTE[i % PALETTE.length]);
  });
}
function selectOffer(i) {
  if (G.state !== 'aim' || !G.offers[i] || i === G.sel) return;
  G.sel = i; setCur(G.offers[i], G.cur.color); sfx.turn();
  $('tray').querySelectorAll('.card').forEach((c, k) => c.classList.toggle('sel', k === i));
}
function newHover(color) {
  G.offers = genOffers(stonesCount(), G.theme); G.sel = 0;
  const spec = G.offers[0];
  // Zufälliger Startpunkt: nicht über dem letzten Stein, und die Maus steuert nur relativ
  let sx = (Math.random() * 2 - 1) * 230;
  if (Math.abs(sx - G.lastX) < 90) sx += (sx >= G.lastX ? 1 : -1) * 110;
  sx = Math.max(-250, Math.min(250, sx));
  G.hx = G.targetX = sx; G.swayT = Math.random() * 6;
  setCur(spec, color);
  G.state = 'aim'; G.aimT = AIM_TIME; G.tickAt = 99;
  $('controls').classList.add('show');
  renderTray();
  hint();
}
function hint() {
  $('hint').textContent = G.state === 'aim' ? 'Stein anfassen & ziehen · Loslassen = fallen · Auswahl 1/2/3 · Q/E = drehen' : '';
}
function hoverY() {
  // Schwebehöhe passt sich Größe/Drehung des Steins an: Unterkante immer nur HOVER_DROP über der Turmspitze
  const c = G.cur, ext = c ? (c.preview.bounds.max.y - c.preview.bounds.min.y) / 2 : 30;
  return towerTop() - ext - HOVER_DROP;
}
function swayAmp() { return Math.min(34, 3 + stonesCount() * 1.4); }
function hoverX() { return Math.max(-270, Math.min(270, G.hx + Math.sin(G.swayT * 1.6) * swayAmp())); }
function rotateCur(deg) {
  // Gedreht wird nur in Schritten, bei denen der Stein flach aufliegt (Viereck 90°, Dreieck 120°) – wie im echten Leben
  if (!G.cur || G.state !== 'aim') return;
  const step = G.cur.spec.kind === 'tri' ? 120 : 90;
  G.cur.angle += Math.sign(deg) * step * Math.PI / 180;
  Body.setAngle(G.cur.preview, G.cur.angle);
}

function drop(force) {
  if (G.state !== 'aim' || (!force && performance.now() < G.lockUntil)) return;
  const c = G.cur, hxNow = hoverX(), b = makeBody(c.spec, hxNow, hoverY(), c.angle);
  G.lastX = hxNow;
  b.color = c.color; Composite.add(world, b); G.bodies.push(b);
  G.dragging = false; G.state = 'settle'; G.settleT = 0; G.calmT = 0; G.failT = 0; G.collapsing = false; G.landed = false; G.landT = 0;
  $('controls').classList.remove('show'); hint(); sfx.drop();
}

/* ---------- Auswertung nach dem Abwurf ---------- */
function updateSettle(dt) {
  G.settleT += dt;
  let fell = false, maxSp = 0;
  for (let i = 0; i < G.bodies.length; i++) {
    const b = G.bodies[i];
    if (b.bounds.max.y > FALL_BOTTOM) fell = true;
    if (i < G.placed.length) {
      const s = G.placed[i];
      if (Math.hypot(b.position.x - s.x, b.position.y - s.y) > COLLAPSE_DIST) G.collapsing = true;
      if (Math.abs(b.angle - s.a) > 0.6) G.collapsing = true;          // alter Stein kippt weg
    }
    maxSp = Math.max(maxSp, b.speed, Math.abs(b.angularSpeed) * 40);
  }
  if (fell || G.collapsing) {
    G.failT += dt;
    if (G.failT > 0.6) resolveDrop(false);
    return;
  }
  if (G.landed) {
    G.landT += dt;
    if (G.landT < STAND_TIME) {
      $('hint').textContent = `Turm wackelt … noch ${(STAND_TIME - G.landT).toFixed(1)} s`;
    } else {
      // Zeit um: erst festfrieren, wenn der Turm WIRKLICH ruhig steht (nicht mitten im Fallen)
      $('hint').textContent = 'Turm wackelt noch …';
      G.calmT = maxSp < 0.12 ? G.calmT + dt : 0;
      if (G.calmT >= 0.25 || G.landT > STAND_TIME + 6) resolveDrop(true);
    }
  } else if (G.settleT > 6) resolveDrop(true);   // Sicherheitsnetz (Stein landet nirgends)
}

function resolveDrop(ok) {
  const cur = G.cur;
  if (ok) {
    const nb = G.bodies[G.bodies.length - 1];
    G.placed.push({ spec: cur.spec, x: 0, y: 0, a: 0, color: cur.color });
    G.placed.forEach((s, i) => { const b = G.bodies[i]; s.x = b.position.x; s.y = b.position.y; s.a = b.angle; });
    freezeTower();
    sfx.ok(); burst(nb.position.x, nb.bounds.max.y, cur.color, 12, 90);
    if (G.mode === 'solo') afterSoloSuccess(); else afterMultiSuccess();
  } else {
    G.shake = 14; sfx.fail();
    for (const b of G.bodies) if (b.bounds.max.y > FALL_BOTTOM || G.collapsing) burst(b.position.x, Math.min(b.bounds.max.y, TABLE_TOP), b.color, 4, 160);
    rebuild();
    if (G.mode === 'solo') soloGameOver(); else afterMultiFail();
  }
}

/* ---------- Einzelspieler ---------- */
function startSolo() {
  G.mode = 'solo'; G.name = ($('soloName').value.trim() || 'Anonym').slice(0, 14);
  try { localStorage.setItem(LS_NAME, G.name); } catch (e) {}
  resetTower(); showScreen(null); renderHUD();
  G.lockUntil = performance.now() + 300;
  newHover(PALETTE[0]);
}
function afterSoloSuccess() {
  renderHUD();
  newHover(PALETTE[stonesCount() % PALETTE.length]);
  G.lockUntil = performance.now() + 60;
}
function soloGameOver() {
  G.state = 'pause'; G.cur = null; $('controls').classList.remove('show');
  const n = stonesCount(), h = heightM();
  const { rank, top } = saveScore(G.name, n, h);
  $('resTitle').textContent = 'Eingestürzt! 💥';
  $('resBody').innerHTML = `<div class="big">${n} Steine</div><p class="sub">Höhe: ${h.toFixed(1)} m${rank === 0 && n > 0 ? ' · 🎉 Neuer Rekord!' : rank >= 0 ? ` · Platz ${rank + 1}` : ''}</p>` + boardHTML(top, rank);
  $('resBtns').innerHTML = `<button class="btn" id="rAgain">Nochmal</button><button class="btn ghost" id="rMenu">Menü</button>`;
  $('rAgain').onclick = startSolo; $('rMenu').onclick = toMenu;
  setTimeout(() => showScreen('result'), 500);
}

/* ---------- Mehrspieler ---------- */
let setup = { n: 2, rounds: 5, names: ['Spieler 1', 'Spieler 2', 'Spieler 3', 'Spieler 4'] };

function startMulti() {
  G.mode = 'multi';
  G.players = [];
  for (let i = 0; i < setup.n; i++) {
    G.players.push({ name: (setup.names[i] || '').trim() || `Spieler ${i + 1}`, color: PLAYER_COLORS[i], points: 0, total: 0, roundStones: 0, out: false });
  }
  G.rounds = setup.rounds; G.round = 0; G.lastRoundStart = -1;
  showScreen(null); startRound();
}
function startRound() {
  G.round++;
  resetTower();
  G.players.forEach(p => { p.out = false; p.roundStones = 0; });
  G.lastRoundStart = (G.lastRoundStart + 1) % G.players.length;
  // Reihenfolge: Startspieler rotiert jede Runde
  G.alive = G.players.map((_, i) => (i + G.lastRoundStart) % G.players.length);
  G.turn = 0; G.snapAlive = [...G.alive]; G.streak = [];
  beginTurn(`Runde ${G.round}`);
}
function beginTurn(prefix) {
  const pi = G.alive[G.turn], p = G.players[pi];
  G.lockUntil = performance.now() + 450;
  newHover(p.color); renderHUD(); sfx.turn();
  const solo = G.alive.length === 1 && G.snapAlive.length === 1;
  toast((prefix ? prefix + ' · ' : '') + (solo ? `${p.name}: letzter Mann!` : `${p.name} ist dran`), 1400, p.color);
}
function afterMultiSuccess() {
  const pi = G.alive[G.turn], p = G.players[pi];
  G.placed[G.placed.length - 1].by = pi;
  G.placed[G.placed.length - 1].color = p.color;
  p.roundStones++;
  G.snapAlive = [...G.alive]; G.streak = [];
  G.turn = (G.turn + 1) % G.alive.length;
  beginTurn();
}
function afterMultiFail() {
  const pi = G.alive[G.turn], p = G.players[pi];
  G.streak.push(pi);
  // Alle, die in dieser Turmlage dran waren, scheitern => Remis
  if (G.snapAlive.length >= 2 && G.streak.length === G.snapAlive.length) { endRound(null); return; }
  p.out = true;
  G.alive.splice(G.turn, 1);
  if (G.alive.length === 0) { endRound(pi); return; }       // letzter Mann ist gestürzt => er gewinnt
  if (G.turn >= G.alive.length) G.turn = 0;
  renderHUD();
  toast(`${p.name} ist raus! 💥`, 1300, p.color);
  setTimeout(() => { if (G.mode === 'multi' && G.state === 'pause') beginTurn(); }, 800);
  G.state = 'pause'; G.cur = null; $('controls').classList.remove('show');
}
function endRound(winner) {
  G.state = 'pause'; G.cur = null; $('controls').classList.remove('show');
  G.players.forEach(p => { p.total += p.roundStones; p.roundStones = 0; });
  if (winner !== null) G.players[winner].points++;
  renderHUD();
  const last = G.round >= G.rounds;
  const title = winner === null ? `Remis in Runde ${G.round}` : `${G.players[winner].name} gewinnt Runde ${G.round}!`;
  if (winner !== null) sfx.win();
  const rows = [...G.players].map((p, i) => ({ p, i })).sort((a, b) => b.p.points - a.p.points || b.p.total - a.p.total);
  $('resTitle').textContent = last ? '🏁 Spielende' : title;
  let body = '';
  if (last) {
    const champ = rows[0];
    const tie = rows.length > 1 && rows[1].p.points === champ.p.points && rows[1].p.total === champ.p.total;
    body += `<p class="sub">${esc(title)}</p>`;
    body += tie ? `<div class="big">Unentschieden!</div>` : `<div class="big" style="color:${champ.p.color}">${esc(champ.p.name)} 🏆</div>`;
  } else {
    body += winner === null ? '<p class="sub">Alle sind am gleichen Stein gescheitert – keine Punkte.</p>' : '<p class="sub">Punkt für den Letzten, der noch stand.</p>';
  }
  body += `<table><tr><th>#</th><th>Spieler</th><th class="n">Punkte</th><th class="n">Steine</th></tr>` +
    rows.map((r, k) => `<tr><td>${k + 1}.</td><td style="color:${r.p.color};font-weight:800">${esc(r.p.name)}</td><td class="n">${r.p.points}</td><td class="n">${r.p.total}</td></tr>`).join('') + '</table>';
  $('resBody').innerHTML = body;
  $('resBtns').innerHTML = last
    ? `<button class="btn" id="rAgain">Revanche</button><button class="btn ghost" id="rMenu">Menü</button>`
    : `<button class="btn" id="rNext">Nächste Runde</button>`;
  if (last) { $('rAgain').onclick = startMulti; $('rMenu').onclick = toMenu; }
  else $('rNext').onclick = () => { showScreen(null); startRound(); };
  setTimeout(() => showScreen('result'), 700);
}

/* ---------- Modus (Klassisch / Haushalt) ---------- */
try { const t = localStorage.getItem(LS_THEME); if (t === 'house' || t === 'classic') G.theme = t; } catch (e) {}
function syncTheme() { document.querySelectorAll('.segTheme button').forEach(b => b.classList.toggle('on', b.dataset.v === G.theme)); }
document.querySelectorAll('.segTheme').forEach(seg => seg.addEventListener('click', e => {
  const v = e.target.dataset && e.target.dataset.v; if (!v) return;
  G.theme = v; try { localStorage.setItem(LS_THEME, v); } catch (err) {}
  syncTheme();
  if (seg.id === 'boardTheme') $('boardBody').innerHTML = boardHTML(loadBoard());
}));
syncTheme();

/* ---------- Menü-Navigation ---------- */
function toMenu() { G.mode = 'menu'; G.state = 'menu'; G.cur = null; resetTower(); $('hud').innerHTML = ''; $('roundInfo').style.display = 'none';
  $('controls').classList.remove('show'); $('hint').textContent = ''; showScreen('menu'); }
$('mSolo').onclick = () => { $('soloName').value = localStorage.getItem(LS_NAME) || ''; showScreen('soloSetup'); };
$('mMulti').onclick = () => { renderSetup(); showScreen('multiSetup'); };
$('mBoard').onclick = () => { syncTheme(); $('boardBody').innerHTML = boardHTML(loadBoard()); showScreen('board'); };
document.querySelectorAll('[data-back]').forEach(b => b.onclick = () => showScreen('menu'));
$('soloGo').onclick = startSolo;
$('multiGo').onclick = () => { readNames(); startMulti(); };
$('soloName').addEventListener('keydown', e => { if (e.key === 'Enter') startSolo(); });

function renderSetup() {
  $('segPlayers').querySelectorAll('button').forEach(b => b.classList.toggle('on', +b.dataset.v === setup.n));
  $('segRounds').querySelectorAll('button').forEach(b => b.classList.toggle('on', +b.dataset.v === setup.rounds));
  $('nameRows').innerHTML = Array.from({ length: setup.n }, (_, i) =>
    `<div class="prow"><span class="dot" style="background:${PLAYER_COLORS[i]}"></span><input type="text" maxlength="12" data-i="${i}" value="${esc(setup.names[i])}" placeholder="Spieler ${i + 1}"></div>`).join('');
}
function readNames() { $('nameRows').querySelectorAll('input').forEach(inp => { setup.names[+inp.dataset.i] = inp.value; }); }
$('segPlayers').onclick = (e) => { const v = e.target.dataset && e.target.dataset.v; if (!v) return; readNames(); setup.n = +v; renderSetup(); };
$('segRounds').onclick = (e) => { const v = e.target.dataset && e.target.dataset.v; if (!v) return; readNames(); setup.rounds = +v; renderSetup(); };

/* ---------- Mute / Menü-Buttons ---------- */
const syncMute = () => { $('btnMute').textContent = muted ? '🔇' : '🔊'; };
syncMute();
$('btnMute').onclick = () => { muted = !muted; try { localStorage.setItem('stapelchaos.mute', muted ? '1' : '0'); } catch (e) {} syncMute(); };
let menuArm = 0;
$('btnMenu').onclick = () => {
  if (G.mode === 'menu') return;
  if (performance.now() < menuArm) { menuArm = 0; toMenu(); return; }
  menuArm = performance.now() + 2500; toast('Nochmal ☰ tippen = Spiel abbrechen', 2000);
};

/* ---------- Eingaben ---------- */
function worldXFromClient(cx) { return Math.max(-260, Math.min(260, (cx - W / 2) / scale)); }
// Stein anklicken/anfassen und ziehen, beim Loslassen fällt er. Pointer-Capture: Bewegung zählt auch außerhalb des Fensters.
const pointerWorld = (e) => ({ x: (e.clientX - W / 2) / scale, y: e.clientY / scale + G.camTop });
function overStone(p) {
  if (G.state !== 'aim' || !G.cur) return false;
  const bd = G.cur.preview.bounds, hw = (bd.max.x - bd.min.x) / 2 + 40, hh = (bd.max.y - bd.min.y) / 2 + 40;
  return Math.abs(p.x - hoverX()) < hw && Math.abs(p.y - hoverY()) < hh;
}
cv.addEventListener('pointerdown', e => {
  if (e.pointerType === 'mouse' && e.button === 2) { rotateCur(15); return; }
  if (e.button !== 0 && e.pointerType === 'mouse') return;
  const p = pointerWorld(e);
  if (!overStone(p)) return;
  G.dragging = true; G.grabDX = p.x - G.targetX;   // Pendeln läuft in der Hand weiter, kein Sprung beim Greifen
  try { cv.setPointerCapture(e.pointerId); } catch (err) {}
  cv.style.cursor = 'grabbing';
});
cv.addEventListener('pointermove', e => {
  const p = pointerWorld(e);
  if (G.dragging) G.targetX = Math.max(-260, Math.min(260, p.x - G.grabDX));
  else cv.style.cursor = overStone(p) ? 'grab' : 'default';
});
const endDrag = (e, doDrop) => {
  if (!G.dragging) return;
  if (doDrop) drop();                              // zuerst fallen lassen (genau an der angezeigten Stelle) ...
  G.dragging = false; cv.style.cursor = 'default';  // ... dann den Zug-Zustand beenden
  try { cv.releasePointerCapture(e.pointerId); } catch (err) {}
};
cv.addEventListener('pointerup', e => endDrag(e, true));
cv.addEventListener('pointercancel', e => endDrag(e, false));
cv.addEventListener('contextmenu', e => e.preventDefault());
cv.addEventListener('wheel', e => { rotateCur(e.deltaY > 0 ? 15 : -15); e.preventDefault(); }, { passive: false });
$('rotL').addEventListener('pointerdown', e => { e.preventDefault(); rotateCur(-15); });
$('rotR').addEventListener('pointerdown', e => { e.preventDefault(); rotateCur(15); });
$('dropBtn').addEventListener('pointerdown', e => { e.preventDefault(); drop(); });
const keys = {};
window.addEventListener('keydown', e => {
  if (e.target.tagName === 'INPUT') return;
  keys[e.key.toLowerCase()] = true;
  if (e.key === ' ' || e.key === 'Enter' || e.key === 'ArrowDown') { e.preventDefault(); drop(); }
  if (e.key.toLowerCase() === 'q' || e.key === 'ArrowUp') rotateCur(-15);
  if (e.key.toLowerCase() === 'e') rotateCur(15);
  if (e.key >= '1' && e.key <= '3') selectOffer(+e.key - 1);
});
window.addEventListener('keyup', e => { keys[e.key.toLowerCase()] = false; });

/* ---------- Zeichnen ---------- */
function shade(hex, amt) {
  const n = parseInt(hex.slice(1), 16);
  const f = (v) => Math.max(0, Math.min(255, v + amt));
  return `rgb(${f(n >> 16)},${f((n >> 8) & 255)},${f(n & 255)})`;
}
/* ---- Comic-Wohnzimmer: Wand/Möbel (Parallax) + Esstisch vorn ---- */
let seed = 7; const rnd = () => (seed = (seed * 16807) % 2147483647) / 2147483647;
const GRAIN = Array.from({ length: 90 }, () => ({ x: (rnd() - 0.5) * 1300, y: 6 + rnd() * 105, l: 30 + rnd() * 120, a: 0.08 + rnd() * 0.12, d: rnd() < 0.55 }));
const OUT = '#4a2c17';
function rrO(x, y, w, h, r, fill, lw = 3) { ctx.beginPath(); ctx.roundRect(x, y, w, h, r); ctx.fillStyle = fill; ctx.fill(); ctx.lineWidth = lw; ctx.strokeStyle = OUT; ctx.lineJoin = 'round'; ctx.stroke(); }
function ellO(x, y, rx, ry, fill, rot = 0, lw = 3) { ctx.beginPath(); ctx.ellipse(x, y, rx, ry, rot, 0, 7); ctx.fillStyle = fill; ctx.fill(); ctx.lineWidth = lw; ctx.strokeStyle = OUT; ctx.stroke(); }
function polyO(pts, fill, lw = 3) { ctx.beginPath(); ctx.moveTo(pts[0][0], pts[0][1]); for (let i = 1; i < pts.length; i++) ctx.lineTo(pts[i][0], pts[i][1]); ctx.closePath(); ctx.fillStyle = fill; ctx.fill(); ctx.lineWidth = lw; ctx.strokeStyle = OUT; ctx.lineJoin = 'round'; ctx.stroke(); }
function eyesAt(x, y, d = 5, r = 3.2, smile = true) {
  ctx.fillStyle = '#fff'; for (const s of [-1, 1]) { ctx.beginPath(); ctx.arc(x + s * d, y, r, 0, 7); ctx.fill(); }
  ctx.fillStyle = '#1a1a2e'; for (const s of [-1, 1]) { ctx.beginPath(); ctx.arc(x + s * d, y + 0.6, r * 0.5, 0, 7); ctx.fill(); }
  if (smile) { ctx.strokeStyle = '#1a1a2e'; ctx.lineWidth = 1.8; ctx.beginPath(); ctx.arc(x, y + r * 1.2, 3.2, 0.15 * Math.PI, 0.85 * Math.PI); ctx.stroke(); }
}

function pillow(x, y, rot, w, h, fill, face) {
  ctx.save(); ctx.translate(x, y); ctx.rotate(rot); rrO(-w / 2, -h / 2, w, h, 12, fill);
  ctx.strokeStyle = 'rgba(90,60,30,.25)'; ctx.lineWidth = 1.5; ctx.beginPath(); ctx.moveTo(-w / 2 + 6, 0); ctx.lineTo(w / 2 - 6, 0); ctx.stroke();
  if (face) eyesAt(0, -4, 7, 3.6);
  ctx.restore();
}
function couch(cx) {
  ctx.save(); ctx.translate(cx, 0);
  rrO(-140, -9, 14, 11, 3, '#5a3a22', 2.5); rrO(126, -9, 14, 11, 3, '#5a3a22', 2.5);
  rrO(-162, -108, 324, 104, 44, '#efe3cc');                         // runder Rücken (Bouclé)
  rrO(-180, -70, 50, 66, 24, '#e6d6b9'); rrO(130, -70, 50, 66, 24, '#e6d6b9');   // Armlehnen
  rrO(-134, -60, 134, 52, 20, '#f7eedd'); rrO(0, -60, 134, 52, 20, '#f7eedd');   // Sitzkissen
  ctx.fillStyle = 'rgba(150,115,70,.18)';                                        // Bouclé-Tupfer
  for (let i = 0; i < 26; i++) { const x = -150 + (i * 53) % 300, y = -100 + (i * 29) % 90; ctx.beginPath(); ctx.arc(x, y, 1.8, 0, 7); ctx.fill(); }
  pillow(-112, -94, -0.12, 42, 46, '#d2a063'); pillow(-60, -98, 0.05, 42, 46, '#ffffff');
  pillow(0, -96, 0, 46, 46, '#c99455', true); pillow(60, -98, -0.05, 42, 46, '#ffffff'); pillow(112, -94, 0.12, 42, 46, '#d2a063');
  ctx.restore();
}
function armchair(cx) {
  ctx.save(); ctx.translate(cx, 0);
  rrO(-44, -9, 12, 11, 3, '#5a3a22', 2.5); rrO(32, -9, 12, 11, 3, '#5a3a22', 2.5);
  rrO(-56, -104, 112, 100, 38, '#efe3cc');
  rrO(-70, -68, 36, 64, 18, '#e6d6b9'); rrO(34, -68, 36, 64, 18, '#e6d6b9');
  rrO(-42, -56, 84, 48, 16, '#f7eedd');
  pillow(-20, -88, -0.1, 36, 40, '#d2a063');
  ctx.restore();
}
function bigPlant(cx, s = 1) {
  ctx.save(); ctx.translate(cx, 0); ctx.scale(s, s);
  const greens = ['#3f9d52', '#4cb862', '#2f8a47'];
  [-72, -46, -20, 8, 34, 58, 80].forEach((deg, i) => {
    ctx.save(); ctx.translate(0, -52); ctx.rotate(deg * Math.PI / 180);
    ellO(0, -52 - (i % 3) * 5, 15, 44 + (i % 3) * 6, greens[i % 3], 0, 2.5);
    ctx.strokeStyle = 'rgba(255,255,255,.45)'; ctx.lineWidth = 2; ctx.beginPath(); ctx.moveTo(0, -16); ctx.lineTo(0, -82); ctx.stroke();
    ctx.restore();
  });
  polyO([[-22, -46], [22, -46], [16, 0], [-16, 0]], '#d9603b');
  rrO(-26, -54, 52, 12, 5, '#ec7a4f');
  eyesAt(0, -26, 6, 3.4);
  ctx.restore();
}
function cactus(cx) {
  ctx.save(); ctx.translate(cx, 0);
  rrO(-11, -86, 22, 66, 11, '#58b368');
  rrO(-27, -66, 18, 14, 7, '#58b368'); rrO(-27, -66, 10, 30, 5, '#58b368');
  rrO(9, -76, 18, 14, 7, '#58b368'); rrO(17, -76, 10, 28, 5, '#58b368');
  ctx.fillStyle = '#ff7eb6'; ctx.beginPath(); ctx.arc(0, -90, 4.5, 0, 7); ctx.fill(); ctx.strokeStyle = OUT; ctx.lineWidth = 2; ctx.stroke();
  polyO([[-18, -28], [18, -28], [13, 0], [-13, 0]], '#7aa7e0');
  rrO(-21, -34, 42, 10, 4, '#93bcf0'); eyesAt(0, -15, 5, 2.8, false);
  ctx.restore();
}
function floorLamp(cx) {
  ctx.save(); ctx.translate(cx, 0);
  const g = ctx.createRadialGradient(0, -170, 6, 0, -170, 120);
  g.addColorStop(0, 'rgba(255,238,170,.55)'); g.addColorStop(1, 'rgba(255,238,170,0)');
  ctx.fillStyle = g; ctx.fillRect(-130, -300, 260, 300);
  const leg = (x1, y1, x2, y2) => {
    ctx.lineCap = 'round'; ctx.strokeStyle = OUT; ctx.lineWidth = 9; ctx.beginPath(); ctx.moveTo(x1, y1); ctx.lineTo(x2, y2); ctx.stroke();
    ctx.strokeStyle = '#c08a52'; ctx.lineWidth = 5; ctx.beginPath(); ctx.moveTo(x1, y1); ctx.lineTo(x2, y2); ctx.stroke();
  };
  leg(0, -112, -42, 0); leg(0, -112, 42, 0); leg(0, -112, 4, -2);
  ctx.lineCap = 'butt';
  rrO(-3, -150, 6, 44, 2, '#3a3a3f', 2.5);
  polyO([[-30, -196], [30, -196], [24, -150], [-24, -150]], '#fffaf0');
  ctx.fillStyle = 'rgba(255,230,150,.45)'; ctx.fillRect(-20, -192, 40, 38);
  ctx.restore();
}
function pendant(x, shadeY) {
  ctx.save();
  ctx.strokeStyle = '#2b2b30'; ctx.lineWidth = 2.5; ctx.beginPath(); ctx.moveTo(x, -4000); ctx.lineTo(x, shadeY - 10); ctx.stroke();
  const g = ctx.createRadialGradient(x, shadeY + 30, 4, x, shadeY + 30, 90);
  g.addColorStop(0, 'rgba(255,236,160,.55)'); g.addColorStop(1, 'rgba(255,236,160,0)');
  ctx.fillStyle = g; ctx.fillRect(x - 100, shadeY - 20, 200, 160);
  rrO(x - 5, shadeY - 14, 10, 9, 2, '#2b2b30', 2);
  ctx.beginPath(); ctx.moveTo(x - 30, shadeY + 24); ctx.quadraticCurveTo(x - 30, shadeY - 8, x, shadeY - 8); ctx.quadraticCurveTo(x + 30, shadeY - 8, x + 30, shadeY + 24); ctx.closePath();
  ctx.fillStyle = '#3a3a40'; ctx.fill(); ctx.lineWidth = 3; ctx.strokeStyle = OUT; ctx.lineJoin = 'round'; ctx.stroke();
  ctx.fillStyle = 'rgba(255,255,255,.18)'; ctx.beginPath(); ctx.ellipse(x - 10, shadeY + 4, 6, 10, -0.5, 0, 7); ctx.fill();
  ctx.fillStyle = '#ffe9a8'; ctx.beginPath(); ctx.ellipse(x, shadeY + 24, 22, 4, 0, 0, 7); ctx.fill(); ctx.stroke();
  ctx.restore();
}
function bigArt(cx, y) {
  rrO(cx - 48, y - 160, 96, 160, 3, '#b98a58', 4);
  ctx.fillStyle = '#efe6d6'; ctx.fillRect(cx - 41, y - 153, 82, 146);
  ctx.fillStyle = '#d9c4a3'; ctx.beginPath(); ctx.arc(cx - 6, y - 90, 28, Math.PI, 0); ctx.fill();
  ctx.fillStyle = '#c99455'; ctx.beginPath(); ctx.arc(cx + 12, y - 60, 20, Math.PI, 0); ctx.fill();
  ctx.fillStyle = '#b5a086'; ctx.fillRect(cx - 30, y - 60, 60, 4);
}
function frameArt(x, y, w, h, kind) {
  rrO(x - 5, y - 5, w + 10, h + 10, 4, '#8a5a2e'); ctx.fillStyle = '#fff6e0'; ctx.fillRect(x, y, w, h);
  ctx.save(); ctx.beginPath(); ctx.rect(x, y, w, h); ctx.clip();
  if (kind === 0) { ctx.fillStyle = '#9ed3f5'; ctx.fillRect(x, y, w, h); ctx.fillStyle = '#ffd23f'; ctx.beginPath(); ctx.arc(x + w * 0.7, y + h * 0.35, h * 0.2, 0, 7); ctx.fill(); ctx.fillStyle = '#6fbf73'; ctx.beginPath(); ctx.arc(x + w * 0.3, y + h * 1.05, w * 0.6, 0, 7); ctx.fill(); }
  else if (kind === 1) { ctx.fillStyle = '#ffd6e0'; ctx.fillRect(x, y, w, h); ctx.fillStyle = '#7b6df0'; ctx.beginPath(); ctx.moveTo(x, y + h); ctx.lineTo(x + w * 0.4, y + h * 0.35); ctx.lineTo(x + w * 0.75, y + h); ctx.fill(); ctx.fillStyle = '#5a4fd0'; ctx.beginPath(); ctx.moveTo(x + w * 0.5, y + h); ctx.lineTo(x + w * 0.8, y + h * 0.5); ctx.lineTo(x + w, y + h); ctx.fill(); }
  else { ctx.fillStyle = '#ffe8a8'; ctx.fillRect(x, y, w, h); ctx.fillStyle = '#ff7a59'; ctx.beginPath(); ctx.arc(x + w * 0.35, y + h * 0.5, h * 0.28, 0, 7); ctx.fill(); ctx.fillStyle = '#2fb8a8'; ctx.fillRect(x + w * 0.55, y + h * 0.25, w * 0.3, h * 0.5); }
  ctx.restore();
}
function windowCurtains(cx, y) {
  ctx.save(); ctx.translate(cx, y);
  rrO(-48, -70, 96, 130, 5, '#8a5a2e'); ctx.fillStyle = '#a5dcf7'; ctx.fillRect(-42, -64, 84, 118);
  ctx.fillStyle = 'rgba(255,255,255,.8)'; ctx.beginPath(); ctx.arc(-14, -34, 10, 0, 7); ctx.arc(0, -38, 13, 0, 7); ctx.arc(14, -34, 10, 0, 7); ctx.fill();
  ctx.fillStyle = '#fff'; ctx.fillRect(-3, -64, 6, 118); ctx.fillRect(-42, -8, 84, 6);
  polyO([[-60, -78], [-30, -78], [-38, 20], [-62, 28]], '#ff9aa8', 2.5); polyO([[30, -78], [60, -78], [62, 28], [38, 20]], '#ff9aa8', 2.5);
  rrO(-66, -86, 132, 8, 4, '#6b4423', 2.5);
  ctx.restore();
}
function shelf(cx, y) {
  ctx.save(); ctx.translate(cx, y);
  rrO(-48, 0, 96, 8, 3, '#a06a3a');
  rrO(-38, -30, 16, 30, 5, '#5ec2d6'); ellO(-30, -32, 6, 3, '#4aa9bd', 0, 2); ctx.strokeStyle = '#3f9d52'; ctx.lineWidth = 2.5; ctx.beginPath(); ctx.moveTo(-30, -33); ctx.lineTo(-32, -50); ctx.moveTo(-30, -33); ctx.lineTo(-24, -48); ctx.stroke();
  ellO(-33, -52, 4, 4, '#ff7eb6', 0, 2); ellO(-23, -50, 4, 4, '#ffd23f', 0, 2);
  rrO(-8, -22, 12, 22, 2, '#e8604a', 2.5); rrO(5, -18, 11, 18, 2, '#ffd166', 2.5); rrO(17, -26, 14, 26, 2, '#7b6df0', 2.5);
  ellO(40, -9, 8, 8, '#ff9f45', 0, 2.5);
  ctx.restore();
}
function wallClock(cx, y) {
  ctx.save(); ctx.translate(cx, y);
  ellO(0, 0, 22, 22, '#fff6e0', 0, 3.5);
  ctx.strokeStyle = OUT; ctx.lineWidth = 2; for (let i = 0; i < 12; i++) { const a = i * Math.PI / 6; ctx.beginPath(); ctx.moveTo(Math.sin(a) * 17, -Math.cos(a) * 17); ctx.lineTo(Math.sin(a) * 20, -Math.cos(a) * 20); ctx.stroke(); }
  const d = new Date(), m = d.getMinutes() + d.getSeconds() / 60, h = (d.getHours() % 12) + m / 60;
  ctx.lineWidth = 3; ctx.lineCap = 'round';
  ctx.beginPath(); ctx.moveTo(0, 0); ctx.lineTo(Math.sin(h * Math.PI / 6) * 11, -Math.cos(h * Math.PI / 6) * 11); ctx.stroke();
  ctx.lineWidth = 2; ctx.beginPath(); ctx.moveTo(0, 0); ctx.lineTo(Math.sin(m * Math.PI / 30) * 16, -Math.cos(m * Math.PI / 30) * 16); ctx.stroke();
  ctx.restore();
}
const TABLE_CY = TABLE_TOP + 30;
const TABLE_BACK = TABLE_CY - TABLE_RY;
function drawBackground() {
  const rs = scale * ROOM_ZOOM;
  const floorWorld = TABLE_BACK - 70;                              // Fußleiste (Weltkoordinate): knapp hinter dem Tisch
  const floorY = (floorWorld - G.camTop) * scale;
  // Wand
  ctx.fillStyle = '#e9ddc9'; ctx.fillRect(0, 0, W, H);
  ctx.save(); ctx.translate(W / 2, floorY); ctx.scale(rs, rs);
  const hw = W / 2 / rs + 40, topEdge = -floorY / rs - 30;
  ctx.fillStyle = 'rgba(255,255,255,.22)';
  for (let x = -hw - ((hw) % 240); x < hw; x += 240) ctx.fillRect(x, topEdge, 120, -topEdge);
  // Boden mit Dielen + Fußleiste
  const fh = (H - floorY) / rs + 40;
  ctx.fillStyle = '#dcc299'; ctx.fillRect(-hw, 0, hw * 2, fh);
  ctx.strokeStyle = '#c5a679'; ctx.lineWidth = 2;
  for (let y = 24, r = 0; y < fh; y += 28, r++) { ctx.beginPath(); ctx.moveTo(-hw, y); ctx.lineTo(hw, y); ctx.stroke(); for (let x = -hw + (r % 2) * 80; x < hw; x += 160) { ctx.beginPath(); ctx.moveTo(x, y - 28); ctx.lineTo(x, y); ctx.stroke(); } }
  rrO(-hw, -13, hw * 2, 13, 0, '#f8f2e6', 3);
  // Teppich: liegt komplett auf dem Boden, Tisch UND Couch stehen darauf
  const tcy = (TABLE_CY - floorWorld) / ROOM_ZOOM, rcy = tcy + 6, rry = 100, rrx = TABLE_RX / ROOM_ZOOM + 115;
  ellO(0, rcy, rrx, rry, '#f3e8d2', 0, 4); ellO(0, rcy, rrx - 22, rry - 14, '#e3cda6', 0, 2.5); ellO(0, rcy, rrx - 46, rry - 28, '#f3e8d2', 0, 2.5);
  // Möbel + Deko (Reihenfolge: hinten nach vorn)
  const k = Math.min(1, (W / 2 / rs) / 330);     // schmale Bildschirme: Seitenmöbel rücken zur Mitte
  bigArt(300 * k, -70);
  frameArt(-205 * k, -215, 52, 66, 1);
  ctx.save(); ctx.translate(0, 30);                // Möbel stehen etwas vor der Wand, auf dem Teppich
  bigPlant(-338 * k, 0.85); floorLamp(-262 * k);
  armchair(290 * k); bigPlant(212 * k, 0.55);
  couch(0);
  ctx.restore();
  pendant(-44, -212); pendant(46, -166);
  // weitere Deko weiter oben (für hohe Türme): wechselnd links/rechts, immer anderes Motiv
  for (let i = 1; i < 60; i++) {
    const y = -(330 + i * 190), sy = floorY + y * rs;
    if (sy < -160 * rs || sy > H + 100) continue;
    const side = i % 2 ? 1 : -1, k = i % 5, x = side * (230 + (i % 3) * 30);
    if (k === 0) windowCurtains(x, y);
    else if (k === 1) frameArt(x - 35, y - 28, 70, 56, i % 3);
    else if (k === 2) wallClock(x, y);
    else if (k === 3) shelf(x, y);
    else { frameArt(x - 55, y - 30, 44, 60, 1); frameArt(x + 8, y - 22, 46, 44, 2); }
  }
  ctx.restore();
  // warmes Licht + sanfte Vignette
  const l = ctx.createRadialGradient(W * 0.5, H * 0.25, 10, W * 0.5, H * 0.25, Math.max(W, H));
  l.addColorStop(0, 'rgba(255,245,215,.32)'); l.addColorStop(1, 'rgba(255,245,215,0)');
  ctx.fillStyle = l; ctx.fillRect(0, 0, W, H);
  const v = ctx.createRadialGradient(W / 2, H / 2, Math.min(W, H) * 0.45, W / 2, H / 2, Math.max(W, H) * 0.85);
  v.addColorStop(0, 'rgba(0,0,0,0)'); v.addColorStop(1, 'rgba(70,40,20,0.2)');
  ctx.fillStyle = v; ctx.fillRect(0, 0, W, H);
}
function drawTable() {                 // Weltkoordinaten: runder Holztisch, Steine stehen direkt auf der Platte (y = 0)
  const cy = TABLE_CY, rx = TABLE_RX, ry = TABLE_RY, th = TABLE_TH;
  ctx.fillStyle = 'rgba(60,35,15,.30)'; ctx.beginPath(); ctx.ellipse(0, cy + th + 50, rx + 30, ry * 0.85, 0, 0, 7); ctx.fill();      // Schatten am Boden
  rrO(-30, cy + th, 60, 180, 6, '#7a4727', 4);                                                                                         // Standfuß
  ctx.beginPath(); ctx.ellipse(0, cy + th, rx, ry, 0, 0, 7); ctx.fillStyle = '#7a4727'; ctx.fill(); ctx.lineWidth = 4; ctx.strokeStyle = OUT; ctx.stroke();   // Kante
  const wg = ctx.createLinearGradient(0, cy - ry, 0, cy + ry);
  wg.addColorStop(0, '#b4763f'); wg.addColorStop(1, '#d19760');
  ctx.beginPath(); ctx.ellipse(0, cy, rx, ry, 0, 0, 7); ctx.fillStyle = wg; ctx.fill();
  ctx.save(); ctx.clip();
  ctx.lineWidth = 1.6;
  for (let k = 1; k <= 9; k++) {                                                              // Jahresringe
    ctx.strokeStyle = k % 2 ? 'rgba(90,50,20,.22)' : 'rgba(255,230,190,.2)';
    ctx.beginPath(); ctx.ellipse(18 * k - 80, cy + 4, rx * (k / 9.5), ry * (k / 9.5), 0, 0, 7); ctx.stroke();
  }
  drawProps();
  ctx.restore();
  ctx.beginPath(); ctx.ellipse(0, cy, rx, ry, 0, 0, 7); ctx.lineWidth = 4; ctx.strokeStyle = OUT; ctx.stroke();
  ctx.strokeStyle = 'rgba(255,255,255,.35)'; ctx.lineWidth = 3; ctx.beginPath(); ctx.ellipse(0, cy, rx - 12, ry - 8, 0, 0.25 * Math.PI, 0.75 * Math.PI); ctx.stroke();   // Glanz vorn
}
function drawProps() {
  const by = TABLE_CY + 30;
  ctx.save(); ctx.translate(30, 0);
  // Buch + Kaffeetasse links
  ctx.fillStyle = 'rgba(60,30,10,.22)'; ctx.beginPath(); ctx.ellipse(-250, by + 14, 52, 9, 0, 0, 7); ctx.fill();
  rrO(-290, by - 4, 80, 16, 3, '#5b8fb9', 2.5); rrO(-284, by - 18, 70, 14, 3, '#e8604a', 2.5);
  ctx.fillStyle = '#f6edd6'; ctx.fillRect(-284, by + 6, 68, 3);
  ellO(-150, by + 16, 34, 9, '#fffaf0', 0, 2.5);
  rrO(-168, by - 24, 34, 36, 8, '#fffaf0', 2.5); ctx.strokeStyle = OUT; ctx.lineWidth = 4; ctx.beginPath(); ctx.arc(-132, by - 8, 9, -1.3, 1.3); ctx.stroke();
  ctx.fillStyle = '#5b3a24'; ctx.beginPath(); ctx.ellipse(-151, by - 22, 15, 3.5, 0, 0, 7); ctx.fill();
  eyesAt(-151, by - 6, 6, 3, true);
  ctx.restore();
  ctx.save(); ctx.translate(-70, 0);
  // Vase mit Zweig rechts
  ctx.fillStyle = 'rgba(60,30,10,.22)'; ctx.beginPath(); ctx.ellipse(250, by + 18, 28, 6, 0, 0, 7); ctx.fill();
  ctx.strokeStyle = '#3f9d52'; ctx.lineWidth = 3; ctx.beginPath(); ctx.moveTo(250, by - 10); ctx.lineTo(236, by - 66); ctx.moveTo(250, by - 10); ctx.lineTo(262, by - 72); ctx.moveTo(250, by - 10); ctx.lineTo(250, by - 80); ctx.stroke();
  [[236, -66], [262, -72], [250, -80], [243, -52], [257, -54]].forEach(([x, y]) => ellO(x, by + y, 7, 11, '#58b368', 0.3, 2));
  polyO([[236, by - 12], [264, by - 12], [268, by + 20], [232, by + 20]], '#fffaf0', 2.5);
  eyesAt(250, by + 2, 6, 3, true);
  // Glas
  ctx.fillStyle = 'rgba(60,30,10,.22)'; ctx.beginPath(); ctx.ellipse(340, by + 14, 20, 5, 0, 0, 7); ctx.fill();
  ctx.lineWidth = 2.5; ctx.strokeStyle = OUT; ctx.lineJoin = 'round';
  ctx.fillStyle = 'rgba(200,232,250,.85)'; ctx.beginPath(); ctx.moveTo(324, by - 46); ctx.lineTo(356, by - 46); ctx.lineTo(351, by + 14); ctx.lineTo(329, by + 14); ctx.closePath(); ctx.fill(); ctx.stroke();
  ctx.fillStyle = 'rgba(70,160,230,.75)'; ctx.beginPath(); ctx.moveTo(326, by - 22); ctx.lineTo(354, by - 22); ctx.lineTo(351, by + 14); ctx.lineTo(329, by + 14); ctx.closePath(); ctx.fill();
  ctx.restore();
}
function path(b) {
  const v = b.vertices; ctx.beginPath(); ctx.moveTo(v[0].x, v[0].y);
  for (let i = 1; i < v.length; i++) ctx.lineTo(v[i].x, v[i].y);
  ctx.closePath();
}
function drawFace(b, spec, ghost) {
  const scared = !ghost && b.speed > 2.5;
  const dx = spec.eyeDX, dy = spec.eyeDY || 0, er = spec.eyeR;
  ctx.save(); ctx.translate(b.position.x, b.position.y); ctx.rotate(b.angle);
  ctx.fillStyle = '#fff';
  for (const sx of [-1, 1]) {
    ctx.beginPath(); ctx.arc(sx * dx, dy - 2, er * (scared ? 1.25 : 1), 0, 7); ctx.fill();
  }
  ctx.fillStyle = '#1a1a2e';
  const vy = scared ? 0 : Math.min(1.6, b.velocity.y * 0.3), vx = Math.max(-1.5, Math.min(1.5, b.velocity.x * 0.3));
  for (const sx of [-1, 1]) {
    ctx.beginPath(); ctx.arc(sx * dx + vx, dy - 2 + vy, er * (scared ? 0.35 : 0.55), 0, 7); ctx.fill();
  }
  if (spec.mouth) {
    ctx.strokeStyle = '#1a1a2e'; ctx.lineWidth = 2; ctx.beginPath();
    if (scared) { ctx.fillStyle = '#1a1a2e'; ctx.ellipse(0, dy + er * 2.2, 3.5, 5, 0, 0, 7); ctx.fill(); }
    else { ctx.arc(0, dy + er * 1.4, 4, 0.15 * Math.PI, 0.85 * Math.PI); ctx.stroke(); }
  }
  ctx.restore();
}
function rr(x, y, w, h, r) { ctx.beginPath(); ctx.roundRect(x, y, w, h, r); }
function drawArt(b, spec, outline, lw) {
  const w = spec.w, h = spec.h, r = spec.r, f = spec.fill;
  ctx.save(); ctx.translate(b.position.x, b.position.y); ctx.rotate(b.angle);
  ctx.lineWidth = lw; ctx.strokeStyle = outline; ctx.lineJoin = 'round'; ctx.fillStyle = f;
  const fillStroke = () => { ctx.fill(); ctx.stroke(); };
  switch (spec.art) {
    case 'book':
      rr(-w / 2, -h / 2, w, h, 3); fillStroke();
      ctx.fillStyle = '#f6edd6'; ctx.fillRect(-w / 2 + 8, h / 2 - h * 0.3, w - 12, h * 0.18);
      ctx.fillStyle = 'rgba(0,0,0,.22)'; ctx.fillRect(-w / 2 + 1, -h / 2 + 1, 7, h - 2);
      ctx.fillStyle = 'rgba(255,255,255,.55)'; ctx.fillRect(-w / 2 + 16, -h / 2 + 4, w * 0.3, 3);
      break;
    case 'mug':
      ctx.strokeStyle = shade(f.length === 7 ? f : '#cccccc', -60); ctx.lineWidth = 6;
      ctx.beginPath(); ctx.arc(w / 2 - 1, 0, 11, -1.3, 1.3); ctx.stroke();
      ctx.lineWidth = lw; ctx.strokeStyle = outline; ctx.fillStyle = f;
      rr(-w / 2, -h / 2, w, h, 6); fillStroke();
      ctx.fillStyle = '#5b3a24'; ctx.beginPath(); ctx.ellipse(0, -h / 2 + 4, w / 2 - 3, 4, 0, 0, 7); ctx.fill();
      ctx.fillStyle = 'rgba(255,255,255,.35)'; ctx.fillRect(-w / 2 + 4, -h / 2 + 10, 4, h - 20);
      break;
    case 'can':
      ctx.fillStyle = '#cfd4da'; rr(-w / 2, -h / 2, w, h, 5); fillStroke();
      ctx.fillStyle = f; ctx.fillRect(-w / 2 + 1, -h / 2 + 9, w - 2, h - 18);
      ctx.fillStyle = 'rgba(255,255,255,.85)'; ctx.fillRect(-w / 2 + 1, h / 2 - 22, w - 2, 6);
      ctx.fillStyle = 'rgba(255,255,255,.3)'; ctx.fillRect(-w / 2 + 5, -h / 2 + 9, 4, h - 18);
      break;
    case 'pizza':
      rr(-w / 2, -h / 2, w, h, 2); fillStroke();
      ctx.fillStyle = '#b0302a'; ctx.font = 'bold 9px sans-serif'; ctx.textBaseline = 'middle'; ctx.textAlign = 'left';
      ctx.fillText('PIZZA', -w / 2 + 6, 1); ctx.fillStyle = '#e6c58f'; ctx.fillRect(w / 2 - 22, -3, 16, 6);
      break;
    case 'shoebox':
      rr(-w / 2, -h / 2, w, h, 3); fillStroke();
      ctx.fillStyle = 'rgba(0,0,0,.22)'; ctx.fillRect(-w / 2 + 1, -h / 2 + 1, w - 2, 10);
      ctx.fillStyle = '#fff'; ctx.fillRect(w / 2 - 32, 8, 26, 14);
      break;
    case 'pillow':
      rr(-w / 2, -h / 2, w, h, 16); fillStroke();
      ctx.setLineDash([4, 4]); ctx.strokeStyle = 'rgba(0,0,0,.2)'; ctx.lineWidth = 1.5; rr(-w / 2 + 6, -h / 2 + 6, w - 12, h - 12, 12); ctx.stroke(); ctx.setLineDash([]);
      ctx.fillStyle = 'rgba(0,0,0,.25)';
      for (const [cx, cy] of [[-1, -1], [1, -1], [-1, 1], [1, 1]]) { ctx.beginPath(); ctx.arc(cx * (w / 2 - 5), cy * (h / 2 - 5), 2.5, 0, 7); ctx.fill(); }
      break;
    case 'remote':
      rr(-w / 2, -h / 2, w, h, 6); fillStroke();
      ctx.fillStyle = '#e74c3c'; ctx.beginPath(); ctx.arc(-w / 2 + 9, 0, 3.5, 0, 7); ctx.fill();
      ctx.fillStyle = '#95a5a6'; for (let i = 0; i < 4; i++) { ctx.beginPath(); ctx.arc(22 + i * 7, -3, 1.8, 0, 7); ctx.arc(22 + i * 7, 3.5, 1.8, 0, 7); ctx.fill(); }
      break;
    case 'bottle':
      ctx.beginPath(); ctx.moveTo(-w / 2, h / 2 - 3); ctx.lineTo(-w / 2, -h / 2 + 32); ctx.quadraticCurveTo(-w / 2, -h / 2 + 22, -6, -h / 2 + 16);
      ctx.lineTo(-6, -h / 2 + 3); ctx.lineTo(6, -h / 2 + 3); ctx.lineTo(6, -h / 2 + 16); ctx.quadraticCurveTo(w / 2, -h / 2 + 22, w / 2, -h / 2 + 32);
      ctx.lineTo(w / 2, h / 2 - 3); ctx.quadraticCurveTo(w / 2, h / 2, w / 2 - 4, h / 2); ctx.lineTo(-w / 2 + 4, h / 2); ctx.quadraticCurveTo(-w / 2, h / 2, -w / 2, h / 2 - 3);
      ctx.closePath(); fillStroke();
      ctx.fillStyle = '#f3ead2'; ctx.fillRect(-w / 2 + 1, 6, w - 2, 28);
      ctx.fillStyle = '#d4a017'; ctx.fillRect(-7, -h / 2, 14, 5);
      ctx.fillStyle = 'rgba(255,255,255,.35)'; ctx.fillRect(-w / 2 + 4, -h / 2 + 34, 3, 20);
      break;
    case 'cereal':
      rr(-w / 2, -h / 2, w, h, 3); fillStroke();
      ctx.fillStyle = '#ffd54a'; ctx.fillRect(-w / 2 + 1, -h / 2 + 1, w - 2, 12);
      ctx.fillStyle = '#fff'; ctx.beginPath(); ctx.arc(0, h / 2 - 20, 12, 0, Math.PI); ctx.fill();
      ctx.fillStyle = '#e8c46a'; for (const dx of [-6, 0, 6]) { ctx.beginPath(); ctx.arc(dx, h / 2 - 22, 3, 0, 7); ctx.fill(); }
      break;
    case 'phone': {
      rr(-w / 2, -h / 2, w, h, 7); fillStroke();
      const g = ctx.createLinearGradient(0, -h / 2, 0, h / 2); g.addColorStop(0, '#4aa8ff'); g.addColorStop(1, '#9b6bff');
      ctx.fillStyle = g; rr(-w / 2 + 3, -h / 2 + 7, w - 6, h - 14, 3); ctx.fill();
      ctx.fillStyle = '#111'; rr(-5, -h / 2 + 2, 10, 3, 1.5); ctx.fill();
      break; }
    case 'toast':
      rr(-w / 2, -h / 2, w, h, 12); fillStroke();
      ctx.fillStyle = '#f3d9a0'; rr(-w / 2 + 5, -h / 2 + 5, w - 10, h - 10, 8); ctx.fill();
      break;
    case 'cheese': {
      const t = [[r * 0.5, r * 0.866], [-r, 0], [r * 0.5, -r * 0.866]];
      ctx.beginPath(); ctx.moveTo(t[0][0], t[0][1]); ctx.lineTo(t[1][0], t[1][1]); ctx.lineTo(t[2][0], t[2][1]); ctx.closePath(); fillStroke();
      ctx.fillStyle = '#d99a1c'; for (const [hx, hy, hr] of [[-r * 0.5, -r * 0.1, 4], [0, r * 0.45, 3.5], [r * 0.15, -r * 0.5, 3], [-r * 0.55, r * 0.15, 2.5]]) { ctx.beginPath(); ctx.arc(hx, hy, hr, 0, 7); ctx.fill(); }
      break; }
    case 'roll':
      ctx.beginPath(); ctx.arc(0, 0, r, 0, 7); fillStroke();
      ctx.strokeStyle = 'rgba(0,0,0,.14)'; ctx.lineWidth = 1.5; ctx.beginPath(); ctx.arc(0, 0, r * 0.68, 0, 7); ctx.stroke();
      ctx.fillStyle = '#a67c52'; ctx.beginPath(); ctx.arc(0, 0, r * 0.3, 0, 7); ctx.fill();
      break;
    case 'tennis':
      ctx.beginPath(); ctx.arc(0, 0, r, 0, 7); fillStroke();
      ctx.strokeStyle = '#fff'; ctx.lineWidth = 2; ctx.beginPath(); ctx.arc(-r * 1.15, 0, r * 0.95, -0.85, 0.85); ctx.stroke();
      ctx.beginPath(); ctx.arc(r * 1.15, 0, r * 0.95, Math.PI - 0.85, Math.PI + 0.85); ctx.stroke();
      break;
    case 'cookie':
      ctx.beginPath(); ctx.arc(0, 0, r, 0, 7); fillStroke();
      ctx.fillStyle = '#4a2c17'; for (const [cx, cy] of [[-9, -9], [10, -6], [-11, 7], [7, 11], [0, -13], [13, 5]]) { ctx.beginPath(); ctx.arc(cx * r / 18, cy * r / 18, 2.2, 0, 7); ctx.fill(); }
      break;
  }
  ctx.restore();
}
function drawBlock(b, spec, color, ghost) {
  ctx.globalAlpha = ghost ? 0.88 : 1;
  if (spec.art) {
    const mp = G.mode === 'multi';
    drawArt(b, spec, mp ? color : '#2a1a10', mp ? 4 : 3);
    ctx.globalAlpha = 1; drawFace(b, spec, ghost); return;
  }
  if (spec.kind === 'circle') { ctx.beginPath(); ctx.arc(b.position.x, b.position.y, spec.r, 0, 7); }
  else path(b);
  ctx.fillStyle = color; ctx.fill();
  ctx.lineWidth = 3; ctx.strokeStyle = shade(color, -70); ctx.lineJoin = 'round'; ctx.stroke();
  ctx.globalAlpha = 1;
  drawFace(b, spec, ghost);
}
function updateTimerUI() {
  const wrap = $('timerWrap');
  const on = G.state === 'aim' && G.mode !== 'menu';
  wrap.classList.toggle('show', on);
  if (!on) return;
  const f = Math.max(0, G.aimT / AIM_TIME);
  const bar = $('timerBar'); bar.style.width = (f * 100).toFixed(1) + '%';
  bar.style.background = G.aimT <= 2 ? '#ff5d73' : G.aimT <= 3.5 ? '#ffb347' : '#5be37d';
  $('timerNum').textContent = Math.max(0, G.aimT).toFixed(1) + ' s';
}
function frame() {
  updateTimerUI();
  // Hintergrund (Bildschirmkoordinaten, mit DPR skaliert)
  ctx.save(); ctx.scale(DPR, DPR); drawBackground(); ctx.restore();
  ctx.save();
  ctx.scale(DPR, DPR);
  const sh = G.shake > 0 ? (Math.random() - .5) * G.shake : 0, sv = G.shake > 0 ? (Math.random() - .5) * G.shake : 0;
  ctx.translate(W / 2 + sh, -G.camTop * scale + sv);
  ctx.scale(scale, scale);

  drawTable();

  // Steine
  for (let i = 0; i < G.bodies.length; i++) {
    const b = G.bodies[i];
    const spec = i < G.placed.length ? G.placed[i].spec : (G.cur && G.cur.spec);
    if (spec) drawBlock(b, spec, b.color, false);
  }
  drawParts();
  // Schwebestein
  if (G.state === 'aim' && G.cur) {
    const c = G.cur, y = hoverY();
    const hxv = hoverX();
    Body.setPosition(c.preview, { x: hxv, y }); Body.setAngle(c.preview, c.angle);
    ctx.setLineDash([6, 8]); ctx.strokeStyle = 'rgba(60,30,10,0.45)'; ctx.lineWidth = 2;
    ctx.beginPath(); ctx.moveTo(hxv, y + 60); ctx.lineTo(hxv, towerTop()); ctx.stroke();
    ctx.setLineDash([]);
    drawBlock(c.preview, c.spec, c.color, true);
  }
  ctx.restore();
  // (Partikel werden in der Weltebene gezeichnet)
  // Höhenlinie des Rekords (Einzelspieler)
  if (G.mode === 'solo') {
    const best = loadBoard()[0];
    if (best) {
      const yy = (-best.height * 100 - G.camTop) * scale;
      if (yy > 0 && yy < H) {
        ctx.save(); ctx.scale(DPR, DPR); ctx.setLineDash([10, 8]); ctx.strokeStyle = '#c07a00'; ctx.lineWidth = 2;
        ctx.beginPath(); ctx.moveTo(0, yy); ctx.lineTo(W, yy); ctx.stroke();
        ctx.fillStyle = '#8a5200'; ctx.font = 'bold 12px sans-serif'; ctx.fillText(`Rekord ${best.name} · ${best.height} m`, 8, yy - 5); ctx.restore();
      }
    }
  }
}

/* ---------- Hauptschleife ---------- */
let last = performance.now(), acc = 0;
function update(dt) {                     // dt in Sekunden (fester Schritt)
  if (G.state === 'aim') {
    const sp = 380 * dt;
    if (keys['arrowleft'] || keys['a']) G.targetX -= sp;
    if (keys['arrowright'] || keys['d']) G.targetX += sp;
    G.targetX = Math.max(-260, Math.min(260, G.targetX));
    G.hx += (G.targetX - G.hx) * 0.35;
    G.swayT += dt;
    if (performance.now() >= G.lockUntil) {                       // Zug-Timer läuft erst, wenn der Stein bedienbar ist
      G.aimT -= dt;
      const s = Math.ceil(G.aimT);
      if (G.aimT <= 3 && s !== G.tickAt && s > 0) { G.tickAt = s; tone(880, 0.05, 'square', 0.04); }
      if (G.aimT <= 0) { toast('Zeit um!', 700, '#ff5d73'); drop(true); }
    }
  }
  Engine.update(engine, STEP);
  if (G.state === 'settle') updateSettle(dt);
  updateParts(dt);
  if (G.shake > 0) G.shake = Math.max(0, G.shake - 30 * dt);
  // Kamera
  const topY = towerTop();
  const target = Math.min(topY - 0.45 * viewH, -CAM_BASE * viewH);
  G.camTop += (target - G.camTop) * Math.min(1, dt * 3);
}
function loop(now) {
  acc += Math.min(100, now - last); last = now;
  while (acc >= STEP) { update(STEP / 1000); acc -= STEP; }
  frame();
  requestAnimationFrame(loop);
}
G.camTop = -CAM_BASE * viewH;
requestAnimationFrame(loop);

// Hinweis: Spielfeld hinter dem Menü zeigt leere Plattform
window.__stapel = { pick: pickSpec, genOffers, selectOffer, drop, update, resolveDrop, rotateCur, startSolo, startMulti, setup, STEP };
})();

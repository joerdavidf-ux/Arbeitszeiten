/* STAPELCHAOS – Einzelspieler-Bestenliste + lokaler Mehrspieler (2–4, abwechselnd am selben Gerät) */
(() => {
'use strict';
const { Engine, Bodies, Body, Composite } = Matter;

/* ---------- Konstanten ---------- */
const PLAYER_COLORS = ['#ff5d73', '#3fb8ff', '#ffd23f', '#5be37d'];
const PALETTE = ['#ff6b6b', '#ffa94d', '#ffd43b', '#69db7c', '#38d9a9', '#4dabf7', '#9775fa', '#f783ac'];
const PLATFORM = { w: 200, h: 24, y: 12 };      // Oberkante bei y = 0
const FALL_Y = 140;                             // alles darunter gilt als abgestürzt
const COLLAPSE_DIST = 35;                       // alter Stein bewegt sich so weit => Einsturz
const HOVER_GAP = 180;                          // Abstand Schwebestein <-> Turmspitze
const STEP = 1000 / 60;
const LS_BOARD = 'stapelchaos.board.v1';
const LS_NAME = 'stapelchaos.name.v1';

/* ---------- DOM ---------- */
const $ = (id) => document.getElementById(id);
const cv = $('cv'), ctx = cv.getContext('2d');
const screens = ['menu', 'soloSetup', 'multiSetup', 'board', 'result'];
function showScreen(id) { screens.forEach(s => $(s).classList.toggle('show', s === id)); $('topbtns').classList.toggle('show', id !== 'menu' && id !== 'soloSetup' && id !== 'multiSetup' && id !== 'board' && id !== 'result' && G.mode !== 'menu'); }

/* ---------- Physik ---------- */
const engine = Engine.create({ positionIterations: 10, velocityIterations: 8 });
engine.gravity.y = 0.65;
const world = engine.world;
const platform = Bodies.rectangle(0, PLATFORM.y, PLATFORM.w, PLATFORM.h, { isStatic: true, friction: 1, frictionStatic: 1.5 });
Composite.add(world, platform);

function makeBody(spec, x, y, angle) {
  const o = { friction: 0.9, frictionStatic: 1.3, restitution: 0.02, density: 0.002, slop: 0.02, angle: angle || 0 };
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
function pickSpec(n) {
  const pool = [['plank', 5], ['square', 4], ['tall', 3], ['small', 3]];
  if (n >= 3) pool.push(['tri', 2]);
  if (n >= 6) pool.push(['circle', 1.5]);
  if (n >= 10) pool.push(['tri', 1], ['circle', 1.5]);
  const total = pool.reduce((s, p) => s + p[1], 0);
  let r = Math.random() * total;
  for (const [k, w] of pool) { if ((r -= w) <= 0) return SPECS[k](); }
  return SPECS.plank();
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
  settleT: 0, calmT: 0, failT: 0, collapsing: false,
  lockUntil: 0,
  // Mehrspieler
  players: [], rounds: 3, round: 0, alive: [], turn: 0, snapAlive: [], streak: [], lastRoundStart: 0,
  // Einzelspieler
  name: '',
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
function loadBoard() { try { return JSON.parse(localStorage.getItem(LS_BOARD)) || []; } catch (e) { return []; } }
function saveScore(name, score, height) {
  const b = loadBoard();
  const entry = { name, score, height: +height.toFixed(1), date: Date.now() };
  b.push(entry);
  b.sort((a, c) => c.score - a.score || c.height - a.height || a.date - c.date);
  const top = b.slice(0, 20);
  try { localStorage.setItem(LS_BOARD, JSON.stringify(top)); } catch (e) {}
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
}
function resetTower() { G.placed = []; clearWorld(); G.camTop = -0.78 * viewH; }

/* ---------- Schwebestein ---------- */
function newHover(color) {
  const spec = pickSpec(stonesCount());
  G.cur = { spec, angle: 0, color, preview: makeBody(spec, 0, 0, 0) };
  G.state = 'aim';
  $('controls').classList.add('show');
  hint();
}
function hint() {
  $('hint').textContent = G.state === 'aim' ? 'Bewegen · Klick / Leertaste = fallen lassen · Q/E = drehen' : '';
}
function hoverY() { return towerTop() - HOVER_GAP; }
function rotateCur(deg) { if (G.cur && G.state === 'aim') G.cur.angle += deg * Math.PI / 180; }

function drop() {
  if (G.state !== 'aim' || performance.now() < G.lockUntil) return;
  const c = G.cur, b = makeBody(c.spec, G.hx, hoverY(), c.angle);
  b.color = c.color; Composite.add(world, b); G.bodies.push(b);
  G.state = 'settle'; G.settleT = 0; G.calmT = 0; G.failT = 0; G.collapsing = false;
  $('controls').classList.remove('show'); hint(); sfx.drop();
}

/* ---------- Auswertung nach dem Abwurf ---------- */
function updateSettle(dt) {
  G.settleT += dt;
  let fell = false, maxSp = 0;
  for (let i = 0; i < G.bodies.length; i++) {
    const b = G.bodies[i];
    if (b.position.y > FALL_Y) fell = true;
    if (i < G.placed.length) {
      const s = G.placed[i];
      if (Math.hypot(b.position.x - s.x, b.position.y - s.y) > COLLAPSE_DIST) G.collapsing = true;
    }
    maxSp = Math.max(maxSp, b.speed, Math.abs(b.angularSpeed) * 40);
  }
  if (fell || G.collapsing) {
    G.failT += dt;
    if (G.failT > 0.9) resolveDrop(false);
    return;
  }
  if (G.settleT > 0.5) {
    G.calmT = maxSp < 0.12 ? G.calmT + dt : 0;
    if (G.calmT > 0.5 || G.settleT > 9) resolveDrop(true);
  }
}

function resolveDrop(ok) {
  const cur = G.cur;
  if (ok) {
    const nb = G.bodies[G.bodies.length - 1];
    G.placed.push({ spec: cur.spec, x: 0, y: 0, a: 0, color: cur.color });
    G.placed.forEach((s, i) => { const b = G.bodies[i]; s.x = b.position.x; s.y = b.position.y; s.a = b.angle; });
    sfx.ok(); burst(nb.position.x, nb.bounds.max.y, cur.color, 12, 90);
    if (G.mode === 'solo') afterSoloSuccess(); else afterMultiSuccess();
  } else {
    G.shake = 14; sfx.fail();
    for (const b of G.bodies) if (b.position.y > 0 || G.collapsing) burst(b.position.x, Math.min(b.position.y, 100), b.color, 4, 160);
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
  G.lockUntil = performance.now() + 150;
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
  G.lockUntil = performance.now() + 700;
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
  setTimeout(() => { if (G.mode === 'multi' && G.state === 'pause') beginTurn(); }, 1100);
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

/* ---------- Menü-Navigation ---------- */
function toMenu() { G.mode = 'menu'; G.state = 'menu'; G.cur = null; resetTower(); $('hud').innerHTML = ''; $('roundInfo').style.display = 'none';
  $('controls').classList.remove('show'); $('hint').textContent = ''; showScreen('menu'); }
$('mSolo').onclick = () => { $('soloName').value = localStorage.getItem(LS_NAME) || ''; showScreen('soloSetup'); };
$('mMulti').onclick = () => { renderSetup(); showScreen('multiSetup'); };
$('mBoard').onclick = () => { $('boardBody').innerHTML = boardHTML(loadBoard()); showScreen('board'); };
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
cv.addEventListener('pointermove', e => { G.targetX = worldXFromClient(e.clientX); });
cv.addEventListener('pointerdown', e => {
  G.targetX = worldXFromClient(e.clientX);
  if (e.pointerType === 'mouse' && e.button === 0) drop();
  if (e.pointerType === 'mouse' && e.button === 2) rotateCur(15);
});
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
});
window.addEventListener('keyup', e => { keys[e.key.toLowerCase()] = false; });

/* ---------- Zeichnen ---------- */
function shade(hex, amt) {
  const n = parseInt(hex.slice(1), 16);
  const f = (v) => Math.max(0, Math.min(255, v + amt));
  return `rgb(${f(n >> 16)},${f((n >> 8) & 255)},${f(n & 255)})`;
}
function drawBackground() {
  const h = Math.max(0, -G.camTop) / 4000;               // 0 = Himmel, 1 = Weltall
  const t = Math.min(1, h);
  const mix = (a, b) => Math.round(a + (b - a) * t);
  const g = ctx.createLinearGradient(0, 0, 0, H);
  g.addColorStop(0, `rgb(${mix(60, 8)},${mix(110, 8)},${mix(200, 30)})`);
  g.addColorStop(1, `rgb(${mix(150, 40)},${mix(200, 30)},${mix(250, 90)})`);
  ctx.fillStyle = g; ctx.fillRect(0, 0, W, H);
  if (t > 0.15) {                                         // Sterne
    ctx.fillStyle = `rgba(255,255,255,${Math.min(1, (t - 0.15) * 1.5)})`;
    for (let i = 0; i < 70; i++) {
      const sx = (i * 977 % 1000) / 1000 * W, sy = ((i * 613 % 1000) / 1000 * H + (-G.camTop * 0.05)) % H;
      ctx.fillRect(sx, sy, 2, 2);
    }
  }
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
function drawBlock(b, spec, color, ghost) {
  ctx.globalAlpha = ghost ? 0.85 : 1;
  if (spec.kind === 'circle') { ctx.beginPath(); ctx.arc(b.position.x, b.position.y, spec.r, 0, 7); }
  else path(b);
  ctx.fillStyle = color; ctx.fill();
  ctx.lineWidth = 3; ctx.strokeStyle = shade(color, -70); ctx.lineJoin = 'round'; ctx.stroke();
  ctx.globalAlpha = 1;
  drawFace(b, spec, ghost);
}
function frame() {
  // Hintergrund
  drawBackground();
  ctx.save();
  ctx.scale(DPR, DPR);
  const sh = G.shake > 0 ? (Math.random() - .5) * G.shake : 0, sv = G.shake > 0 ? (Math.random() - .5) * G.shake : 0;
  ctx.translate(W / 2 + sh, -G.camTop * scale + sv);
  ctx.scale(scale, scale);

  // Plattform
  ctx.fillStyle = '#5d4037'; ctx.strokeStyle = '#2e1f1b'; ctx.lineWidth = 3;
  ctx.beginPath(); ctx.roundRect(-PLATFORM.w / 2, 0, PLATFORM.w, PLATFORM.h, 6); ctx.fill(); ctx.stroke();
  ctx.fillStyle = '#6fcf5a'; ctx.beginPath(); ctx.roundRect(-PLATFORM.w / 2, -4, PLATFORM.w, 10, 5); ctx.fill();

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
    Body.setPosition(c.preview, { x: G.hx, y }); Body.setAngle(c.preview, c.angle);
    ctx.setLineDash([6, 8]); ctx.strokeStyle = '#ffffff88'; ctx.lineWidth = 2;
    ctx.beginPath(); ctx.moveTo(G.hx, y + 60); ctx.lineTo(G.hx, towerTop()); ctx.stroke();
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
        ctx.save(); ctx.scale(DPR, DPR); ctx.setLineDash([10, 8]); ctx.strokeStyle = '#ffd23f'; ctx.lineWidth = 2;
        ctx.beginPath(); ctx.moveTo(0, yy); ctx.lineTo(W, yy); ctx.stroke();
        ctx.fillStyle = '#ffd23f'; ctx.font = 'bold 12px sans-serif'; ctx.fillText(`Rekord ${best.name} · ${best.height} m`, 8, yy - 5); ctx.restore();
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
  }
  Engine.update(engine, STEP);
  if (G.state === 'settle') updateSettle(dt);
  updateParts(dt);
  if (G.shake > 0) G.shake = Math.max(0, G.shake - 30 * dt);
  // Kamera
  const topY = towerTop();
  const target = Math.min(topY - 0.45 * viewH, -0.78 * viewH);
  G.camTop += (target - G.camTop) * Math.min(1, dt * 3);
}
function loop(now) {
  acc += Math.min(100, now - last); last = now;
  while (acc >= STEP) { update(STEP / 1000); acc -= STEP; }
  frame();
  requestAnimationFrame(loop);
}
G.camTop = -0.78 * viewH;
requestAnimationFrame(loop);

// Hinweis: Spielfeld hinter dem Menü zeigt leere Plattform
window.__stapel = { drop, update, resolveDrop, rotateCur, startSolo, startMulti, setup, STEP };
})();

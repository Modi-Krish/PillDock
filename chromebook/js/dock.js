// The dock. Icons swell in a wave around the pointer; the sums are the ones of PillDock for Windows: how far a point moves is the area under the wave.
import { settings, onChange } from './store.js';
import { $, clamp, el, button, still } from './parts.js';
import { apps, goTo, hostOf, isPinned, move, open, pin, tile, unpin, use, watch } from './sites.js';

const MORE = .55, REACH = 2.6, START = '<svg viewBox="0 0 48 48" aria-hidden="true"><defs><linearGradient id="s" x1="0" y1="0" x2="1" y2="1"><stop stop-color="#7fe0ff"/><stop offset="1" stop-color="#1f6fe8"/></linearGradient></defs><g fill="url(#s)"><rect x="6" y="6" width="17" height="17" rx="3.500"/><rect x="25" y="6" width="17" height="17" rx="3.500"/><rect x="6" y="25" width="17" height="17" rx="3.500"/><rect x="25" y="25" width="17" height="17" rx="3.500"/></g></svg>';
let nav, body, items = [], size = 46, gap = 14, rest = 0, amount = 0, want = 0, cursor = 0, hot = null, frame = 0, drag = null, onStart = () => {}, busy = () => false;
const pitch = () => size + gap, span = x => clamp((x - cursor) / (REACH * pitch()), -1, 1), swell = x => amount * Math.cos(Math.PI / 2 * span(x)) ** 2;
const push = x => { const s = span(x); return amount * MORE * REACH * pitch() * (s / 2 + Math.sin(Math.PI * s) / (2 * Math.PI)); };

// ---- where everything goes
function lay() {
  size = settings.size; const bars = items.filter(i => i.bar).length, icons = items.length - bars, room = innerWidth - 24; size = clamp((room - 26 - bars * 16) / icons - gap, 26, size); const height = size + 28;
  let x = 13; for (const i of items) { const w = i.bar ? 16 : pitch(); i.c = x + w / 2; x += w; } rest = x + 13; nav.style.width = rest + 'px'; nav.style.height = height + 'px'; nav.style.setProperty('--full', size * (1 + MORE) + 'px'); nav.style.setProperty('--k', 1 + MORE); nav.style.setProperty('--r', height / 2 + 'px'); bend(Math.round(rest), height); place();
}
function place() {
  const l = push(0), r = push(rest); body.style.left = l + 'px'; body.style.width = rest + r - l + 'px';
  for (const i of items) { const x = drag?.item === i ? drag.x : i.c + push(i.c); i.x = x; i.e.style.transform = i.bar ? `translateX(${x}px)` : `translateX(${x}px) scale(${(1 + MORE * swell(i.c)) / (1 + MORE)})`; }
}
function step() { const d = want - amount; if (Math.abs(d) < .004) { amount = want; frame = 0; place(); return; } amount += d * .22; place(); frame = requestAnimationFrame(step); }
function wave(on) { want = on && settings.magnify && !still ? 1 : 0; if (want === amount) place(); else frame ||= requestAnimationFrame(step); }

// The rim of real glass bends what is behind it. A picture tells the browser how far to move each point.
let bent = '';
function bend(w, h) {
  if (bent === w + 'x' + h) return; bent = w + 'x' + h; if (!CSS.supports('backdrop-filter', 'url(#bend)')) return; const r = h / 2, c = el('canvas', { width: w, height: h }), g = c.getContext('2d'), d = g.createImageData(w, h), band = 17;
  for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) { const cx = clamp(x, r, w - r), dx = x - cx, dy = y - r, len = Math.hypot(dx, dy) || 1, e = clamp((len - (r - band)) / band, 0, 1), k = e * e * (3 - 2 * e) * .5, o = (y * w + x) * 4; d.data[o] = 128 - dx / len * k * 255; d.data[o + 1] = 128 - dy / len * k * 255; d.data[o + 2] = 128; d.data[o + 3] = 255; }
  g.putImageData(d, 0, 0); $('#bendmap').setAttribute('href', c.toDataURL()); document.body.classList.add('bent');
}

// ---- what is in it. Icons stay the same elements, so nothing flickers when a tab changes.
async function fill() {
  if (drag) return; const all = await apps(), old = new Map(items.filter(i => i.app).map(i => [i.app.url, i])), pins = all.filter(isPinned), others = all.filter(a => !isPinned(a)).slice(0, Math.max(0, Math.floor((innerWidth - 90) / 50) - pins.length)), next = [items[0]];
  const add = a => { let i = old.get(a.url); if (!i || i.name !== a.name) { i?.e.remove(); i = { name: a.name, e: el('button', { class: 'app', type: 'button', 'aria-label': a.name }, tile(a)) }; nav.append(i.e); } i.app = a; old.delete(a.url); i.e.classList.toggle('open', !!a.tabs.length); i.e.classList.toggle('loud', !!a.sound); return i; };
  const bar = n => { const i = bars[n] ??= { bar: true, e: el('i') }; if (!i.e.isConnected) nav.append(i.e); return i; }, used = [];
  if (pins.length) used.push(bar(0)), next.push(bars[0], ...pins.map(add)); if (others.length) used.push(bar(1)), next.push(bars[1], ...others.map(add));
  for (const i of old.values()) i.e.remove(); for (const b of bars) if (b && !used.includes(b)) b.e.remove(); items = next; for (const i of items) nav.append(i.e); lay(); if (hot && !items.includes(hot)) { hot = null; ask(); }
}
const bars = [];

// ---- the card above an icon: the site's open tabs
let timer; const peek = () => $('#peek');
function ask() { clearTimeout(timer); if (hot && !drag) timer = setTimeout(show, peek().hidden ? 320 : 60); else timer = setTimeout(() => { if (!peek().matches(':hover')) peek().hidden = true; }, 160); }
function above(e, i) { e.hidden = false; const b = nav.getBoundingClientRect(), w = e.offsetWidth; e.style.left = clamp(b.left + i.x - w / 2, 10, innerWidth - w - 10) + 'px'; e.style.bottom = innerHeight - b.top + size * MORE * amount + 12 + 'px'; }
function show() {
  if (!hot || busy() || !$('#menu').hidden) return; const p = peek(), i = hot, tabs = i.app?.tabs ?? [];
  p.replaceChildren(el('b', { text: i.app?.name ?? 'Start' }), ...tabs.slice(0, 8).map(t => el('div', { class: 'row' }, el('button', { class: 'wide', type: 'button', onclick: () => { p.hidden = true; goTo(t); } }, el('span', { text: t.title || hostOf(t.url) })), button('Close tab', 'close', async e => { e.currentTarget.parentElement.remove(); await chrome.tabs.remove(t.id); })))); above(p, i);
}

// ---- right-click
function menu(i) {
  const m = $('#menu'), a = i.app; peek().hidden = true; const item = (text, does) => el('button', { type: 'button', role: 'menuitem', text, onclick: () => { m.hidden = true; does(); } });
  m.replaceChildren(item('Open in a new tab', () => open(a.url, 'tab')), item('Open in its own window', () => open(a.url, 'window')), a.pin ? item('Remove from the dock', () => unpin(a)) : item('Keep in the dock', () => pin(a)), ...(a.tabs.length ? [item(a.tabs.length > 1 ? `Close ${a.tabs.length} tabs` : 'Close tab', () => chrome.tabs.remove(a.tabs.map(t => t.id)))] : [])); above(m, i); m.firstElementChild.focus();
  m.onkeydown = e => { const all = [...m.children], n = all.indexOf(document.activeElement); if (e.key === 'ArrowDown') all[(n + 1) % all.length].focus(); else if (e.key === 'ArrowUp') all[(n + all.length - 1) % all.length].focus(); else if (e.key === 'Escape') { m.hidden = true; i.e.focus(); } else return; e.preventDefault(); e.stopPropagation(); };
}

const at = e => items.find(i => !i.bar && i.e.contains(e.target));
export function begin(start, isBusy) {
  onStart = start; busy = isBusy; nav = $('#dock'); body = nav.appendChild(el('div', { class: 'body glass' })); const first = el('button', { class: 'app start', type: 'button', 'aria-label': 'Start' }); first.innerHTML = START; nav.append(first); items = [{ e: first, name: 'Start' }]; lay(); // the drawing is a constant above
  const over = e => { cursor = e.clientX - nav.getBoundingClientRect().left; let best = null; for (const i of items) if (!i.bar && (!best || Math.abs(i.x - cursor) < Math.abs(best.x - cursor))) best = i; if (best !== hot) { hot = best; ask(); } wave(true); };
  nav.addEventListener('pointermove', e => { if (e.pointerType === 'touch') return; if (drag) pull(e); else over(e); }); nav.addEventListener('pointerleave', () => { if (drag) return; hot = null; ask(); wave(false); }); peek().addEventListener('pointerleave', () => { hot = null; ask(); });
  nav.addEventListener('focusin', e => { const i = at(e); if (i && e.target.matches(':focus-visible')) { cursor = i.c; hot = i; ask(); wave(true); } }); nav.addEventListener('focusout', () => { hot = null; ask(); wave(false); });
  nav.addEventListener('click', e => { const i = at(e); if (!i || drag?.moved) return; peek().hidden = true; clearTimeout(timer); if (!i.app) onStart(); else use(i.app, e.ctrlKey || e.metaKey ? 'tab' : undefined); }); nav.addEventListener('auxclick', e => { const i = at(e); if (e.button === 1 && i?.app) open(i.app.url, 'tab'); });
  nav.addEventListener('contextmenu', e => { const i = at(e); if (i?.app) { e.preventDefault(); e.stopPropagation(); menu(i); } });
  // Pinned icons can be dragged to another place.
  nav.addEventListener('pointerdown', e => { const i = at(e); if (e.button === 0 && i?.app?.pin) { drag = { item: i, from: e.clientX, x: i.x, start: i.x, moved: false, id: e.pointerId }; } });
  function pull(e) {
    const dx = e.clientX - drag.from; if (!drag.moved && Math.abs(dx) < 7) return; if (!drag.moved) { drag.moved = true; nav.setPointerCapture(drag.id); drag.item.e.classList.add('held'); peek().hidden = true; wave(false); } drag.x = drag.start + dx;
    const pins = items.filter(i => i.app?.pin), was = pins.indexOf(drag.item), to = pins.reduce((b, p, n) => Math.abs(p.c - drag.x) < Math.abs(pins[b].c - drag.x) ? n : b, was); if (to !== was) { const first = items.indexOf(pins[0]); items.splice(items.indexOf(drag.item), 1); items.splice(first + to, 0, drag.item); drag.to = to; nav.classList.add('sorting'); lay(); } else place();
  }
  const drop = async () => { if (!drag) return; const d = drag; if (!d.moved) { drag = null; return; } d.item.e.classList.remove('held'); if (d.to != null) await move(d.item.app, d.to); setTimeout(() => { drag = null; nav.classList.remove('sorting'); fill(); }, 30); }; nav.addEventListener('pointerup', drop); nav.addEventListener('pointercancel', drop);
  addEventListener('resize', () => fill()); onChange(keys => { if (keys.includes('pins')) fill(); else if (keys.includes('size')) lay(); hiding(); }); watch(fill);
  document.addEventListener('pointerdown', e => { if (!$('#menu').contains(e.target)) $('#menu').hidden = true; });
  document.addEventListener('pointermove', e => { near = e.clientY > innerHeight - (nav.classList.contains('away') ? 8 : nav.offsetHeight + 30); hiding(); }); document.addEventListener('pointerleave', () => { near = false; hiding(); }); hiding(); return fill();
}
let near = false, later; function hiding() { clearTimeout(later); const away = settings.hide && !near && !busy() && peek().hidden && $('#menu').hidden && !nav.contains(document.activeElement); if (!away) nav.classList.remove('away'); else later = setTimeout(() => nav.classList.add('away'), 450); }

// Websites as apps: which are pinned, which are open, and what they look like.
import { settings, save } from './store.js';
import { el } from './parts.js';

export const parse = url => { try { const u = new URL(url); return /^https?:$/.test(u.protocol) ? u : null; } catch { return null; } };
export const hostOf = url => parse(url)?.host.replace(/^www\./, '') ?? null;
export function nameOf(host) { const p = host.replace(/:\d+$/, '').split('.'); if (/^[\d.]+$/.test(p.join('.')) || p.length === 1) return host; const w = p.length > 2 && p[0].length > 2 ? p[0] : p.at(-2); return w[0].toUpperCase() + w.slice(1); }

// What somebody typed, as an address. "example.com" is one, "how are you" is not.
export function address(text) {
  const t = text.trim(); if (!t || /\s/.test(t)) return null;
  if (/^https?:\/\//i.test(t)) return parse(t)?.href ?? null;
  return /^(localhost|[\p{L}\d-]+(\.[\p{L}\d-]+)*\.\p{L}{2,}|\d{1,3}(\.\d{1,3}){3})(:\d+)?([/?#].*)?$/iu.test(t) ? parse((/^(localhost|\d+\.)/.test(t) ? 'http://' : 'https://') + t)?.href ?? null : null;
}

// A tab belongs to the pin with the longest matching address.
function pinFor(url) {
  const u = parse(url); if (!u) return null; let best = null, length = -1;
  for (const p of settings.pins) { const q = parse(p.url); if (!q || hostOf(p.url) !== hostOf(url)) continue; const path = q.pathname.replace(/\/$/, ''); if ((u.pathname + '/').startsWith(path + '/') && path.length > length) { best = p; length = path.length; } }
  return best;
}

// Pinned sites first, in the user's order, then whatever else is open.
export async function apps() {
  const all = (await chrome.tabs.query({})).filter(t => parse(t.url || t.pendingUrl)), pins = settings.pins.map(p => ({ ...p, pin: p, tabs: [] })), others = new Map();
  for (const t of all) {
    const url = t.url || t.pendingUrl, p = pinFor(url); if (p) { pins.find(x => x.pin === p).tabs.push(t); continue; }
    const host = hostOf(url); if (!others.has(host)) others.set(host, { name: nameOf(host), url: parse(url).origin + '/', tabs: [] }); others.get(host).tabs.push(t);
  }
  const list = [...pins, ...others.values()]; for (const a of list) { a.tabs.sort((x, y) => (y.lastAccessed ?? 0) - (x.lastAccessed ?? 0)); a.sound = a.tabs.some(t => t.audible); } return list;
}
export function watch(changed) {
  let t; const soon = () => { clearTimeout(t); t = setTimeout(changed, 120); };
  chrome.tabs.onCreated.addListener(soon); chrome.tabs.onRemoved.addListener(soon); chrome.tabs.onActivated.addListener(soon); chrome.tabs.onUpdated.addListener((id, c) => { if (c.url || c.title || c.favIconUrl || 'audible' in c || 'mutedInfo' in c) soon(); });
}

export async function goTo(tab) { await chrome.tabs.update(tab.id, { active: true }); await chrome.windows.update(tab.windowId, { focused: true }); }
export function open(url, how = 'here') {
  if (how === 'here') return location.protocol === 'chrome-extension:' && !document.body.classList.contains('popup') ? chrome.tabs.update({ url }) : chrome.tabs.create({ url });
  if (how === 'window') return chrome.windows.create({ url, type: 'popup', width: Math.round(screen.availWidth * .72), height: Math.round(screen.availHeight * .82) });
  return chrome.tabs.create({ url });
}
// Like a click on a dock icon: to the site if it is open, to its next tab if it was just there, otherwise open it.
export function use(app, how) { if (how) return open(app.url, how); return app.tabs?.length ? goTo(app.tabs[0]) : open(app.url); }

export const isPinned = app => !!app.pin;
export const pin = app => save({ pins: [...settings.pins, { name: app.name, url: app.url }] });
export const unpin = app => save({ pins: settings.pins.filter(p => p !== app.pin && p.url !== app.url) });
export function move(app, to) { const pins = settings.pins.filter(p => p.url !== app.url), p = settings.pins.find(p => p.url === app.url); if (p) { pins.splice(to, 0, p); return save({ pins }); } }

// ---- icons. The browser keeps the little picture of every site that was visited; for the others there is a tile with a letter.
const kept = new Map(); let blank;
const raw = async url => { const r = await fetch(chrome.runtime.getURL('/_favicon/') + '?' + new URLSearchParams({ pageUrl: url, size: 64 })); return r.ok ? r.blob() : null; };
const print = async blob => blob ? Array.from(new Uint8Array(await crypto.subtle.digest('SHA-1', await blob.arrayBuffer()))).join() : '';
async function look(url) {
  blank ??= raw('https://nobody.invalid/').then(print); const blob = await raw(url).catch(() => null); if (!blob || await print(blob) === await blank) return null;
  const b = await createImageBitmap(blob), c = new OffscreenCanvas(16, 16), g = c.getContext('2d', { willReadFrequently: true }); g.drawImage(b, 0, 0, 16, 16); const d = g.getImageData(0, 0, 16, 16).data; let sum = [0, 0, 0], weight = 0;
  for (let i = 0; i < d.length; i += 4) { const hi = Math.max(d[i], d[i + 1], d[i + 2]), lo = Math.min(d[i], d[i + 1], d[i + 2]), w = (hi - lo) / 255 * d[i + 3] / 255; weight += w; for (let k = 0; k < 3; k++) sum[k] += d[i + k] * w; }
  return { src: URL.createObjectURL(blob), tint: weight > 4 ? sum.map(v => Math.round(v / weight)) : null };
}
export function picture(url) { const key = hostOf(url) + (parse(url)?.pathname.split('/')[1] ?? ''); if (!kept.has(key)) kept.set(key, look(url)); return kept.get(key); }
const hue = s => { let h = 0; for (const c of s) h = (h * 31 + c.charCodeAt(0)) % 360; return h; };
export function tile(app) {
  const host = hostOf(app.url) ?? app.url, t = el('span', { class: 'tile', style: `--h:${hue(host)}` }, el('b', { text: [...app.name][0]?.toUpperCase() ?? '?' }));
  picture(app.tabs?.[0]?.url ?? app.url).then(p => { if (!p) return; t.classList.add('real'); if (p.tint) t.style.setProperty('--tint', p.tint.join(' ')); t.replaceChildren(el('img', { src: p.src, alt: '', draggable: 'false' })); }).catch(() => {});
  return t;
}

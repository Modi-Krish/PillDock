// What is playing in any tab. The browser always tells which tab makes a sound. The song, the picture and the controls come from the page itself, so they
// need the user's permission first; without it there is still the tab's title and a way to mute it.
import { el, button, minutes, symbol } from './parts.js';
import { goTo, hostOf, tile } from './sites.js';

const SITES = { origins: ['https://*/*', 'http://*/*'] };
export const allowed = () => chrome.permissions.contains(SITES), ask = () => chrome.permissions.request(SITES), giveBack = () => chrome.permissions.remove(SITES);
export const now = { tab: null, playing: false, title: '', artist: '', art: null, at: 0, length: 0, can: false };
const heard = new Set(); export const onMusic = f => heard.add(f); const tell = () => { for (const f of heard) f(); };

// These two run inside the page that plays.
function read() {
  const all = [...document.querySelectorAll('video, audio')].filter(m => m.currentSrc || m.srcObject), m = all.find(m => !m.paused && !m.muted) ?? all.find(m => m.currentTime > 0) ?? all[0], d = navigator.mediaSession?.metadata; if (!m && !d) return null;
  const art = [...(d?.artwork ?? [])].sort((a, b) => parseInt(b.sizes) - parseInt(a.sizes))[0]?.src;
  return { title: d?.title || '', artist: d?.artist || '', art: art && /^https?:/.test(art) ? art : null, playing: !!m && !m.paused, at: m?.currentTime ?? 0, length: Number.isFinite(m?.duration) ? m.duration : 0, can: !!m };
}
function act(what, value) {
  const all = [...document.querySelectorAll('video, audio')].filter(m => m.currentSrc || m.srcObject), m = all.find(m => !m.paused && !m.muted) ?? all.find(m => m.currentTime > 0) ?? all[0]; if (!m) return;
  if (what === 'toggle') m.paused ? m.play() : m.pause(); else if (what === 'by') m.currentTime = Math.min(m.duration || 1e9, Math.max(0, m.currentTime + value)); else if (what === 'to') m.currentTime = value;
}
const inside = async (func, args = []) => { const r = await chrome.scripting.executeScript({ target: { tabId: now.tab.id, allFrames: true }, func, args }); return r.map(x => x.result).filter(Boolean); };

let timer, close = false;
export async function refresh() {
  clearTimeout(timer); const loud = await chrome.tabs.query({ audible: true }); let t = loud.find(t => t.id === now.tab?.id) ?? loud.sort((a, b) => (b.lastAccessed ?? 0) - (a.lastAccessed ?? 0))[0];
  if (!t && now.tab) t = await chrome.tabs.get(now.tab.id).catch(() => null); // paused: it stays until its tab goes
  if (t && now.tab && t.id === now.tab.id && hostOf(t.url) !== hostOf(now.tab.url) && !t.audible) t = null; // that tab went somewhere else
  if (!t) { if (now.tab) { now.tab = null; now.playing = false; tell(); } return; }
  now.tab = t; Object.assign(now, { title: t.title || hostOf(t.url) || '', artist: hostOf(t.url) || '', art: null, playing: !!t.audible, at: 0, length: 0, can: false });
  if (await allowed()) try { const r = (await inside(read)).sort((a, b) => b.playing - a.playing || b.length - a.length)[0]; if (r) Object.assign(now, r, { title: r.title || now.title, artist: r.artist || now.artist }); } catch { /* the browser's own pages and its store let nobody in */ }
  tell(); if (!document.hidden) timer = setTimeout(refresh, close ? 1000 : 5000);
}
export function begin() { chrome.tabs.onUpdated.addListener((id, c) => { if ('audible' in c || 'mutedInfo' in c || id === now.tab?.id && c.title) refresh(); }); chrome.tabs.onRemoved.addListener(id => { if (id === now.tab?.id) refresh(); }); document.addEventListener('visibilitychange', () => { if (!document.hidden) refresh(); }); refresh(); }

export function musicPage(holder) {
  close = true; refresh(); const art = el('div', { class: 'art' }), title = el('b'), artist = el('small'), seek = el('input', { type: 'range', min: 0, max: 1000, value: 0, 'aria-label': 'Position' }), from = el('span'), to = el('span'), times = el('div', { class: 'times' }, from, to);
  const does = (what, value) => async () => { await inside(act, [what, value ?? null]).catch(() => {}); setTimeout(refresh, 150); };
  const play = button('Play', 'play', does('toggle'), 'round big'), keys = el('div', { class: 'keys' }, button('Back 10 seconds', 'less', does('by', -10)), play, button('Forward 10 seconds', 'more', does('by', 10)));
  const mute = button('Mute', 'sound', async () => { await chrome.tabs.update(now.tab.id, { muted: !now.tab.mutedInfo?.muted }); }), foot = el('div', { class: 'foot' }, mute, el('button', { class: 'text', type: 'button', text: 'Go to the tab', onclick: () => goTo(now.tab) }));
  const more = el('div', { class: 'ask' }, el('p', { text: 'To show the song and its controls, PillDock has to look into the page that plays it. Chrome asks you to allow that for all websites. PillDock only looks at pages that make a sound, and keeps nothing.' }), el('button', { class: 'text strong', type: 'button', text: 'Allow music controls', onclick: async () => { if (await ask()) refresh(); } }));
  let dragging = false; seek.addEventListener('pointerdown', () => { dragging = true; }); seek.addEventListener('change', () => { dragging = false; does('to', seek.value / 1000 * now.length)(); }); seek.addEventListener('input', () => seek.style.setProperty('--v', seek.value / 1000));
  holder.replaceChildren(el('div', { class: 'song' }, art, el('div', { class: 'names' }, title, artist)), seek, times, keys, more, foot); let shown = null;
  async function draw() {
    if (!now.tab) { holder.replaceChildren(el('p', { class: 'say', text: 'Nothing is playing.' })); return; }
    title.textContent = now.title; artist.textContent = now.artist; const pic = now.art ?? now.tab.url; if (pic !== shown) { shown = pic; art.replaceChildren(now.art ? el('img', { src: now.art, alt: '', referrerpolicy: 'no-referrer' }) : tile({ name: now.title || '?', url: now.tab.url, tabs: [now.tab] })); holder.style.setProperty('--art', now.art ? `url("${CSS.escape ? now.art.replace(/["\\\n]/g, encodeURIComponent) : ''}")` : 'none'); }
    const ok = await allowed(), long = now.length > 0; more.hidden = ok; keys.hidden = !now.can; seek.hidden = times.hidden = !(now.can && long); if (!dragging && long) { seek.value = now.at / now.length * 1000; seek.style.setProperty('--v', now.at / now.length); } from.textContent = minutes(now.at); to.textContent = minutes(now.length);
    play.replaceChildren(symbol(now.playing ? 'pause' : 'play')); play.setAttribute('aria-label', now.playing ? 'Pause' : 'Play'); play.title = now.playing ? 'Pause' : 'Play'; const muted = now.tab.mutedInfo?.muted; mute.replaceChildren(symbol(muted ? 'mute' : 'sound')); mute.setAttribute('aria-label', muted ? 'Unmute' : 'Mute'); mute.title = muted ? 'Unmute' : 'Mute';
  }
  heard.add(draw); draw(); return () => { heard.delete(draw); close = false; };
}

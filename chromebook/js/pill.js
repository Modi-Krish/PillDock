// The pill at the top, and the pages that open below it: what is playing, the state of the Chromebook, the calendar with notes, and the settings.
import { settings, save, reset, onChange } from './store.js';
import { $, el, button, symbol, time, dayKey, everyMinute } from './parts.js';
import * as music from './music.js';
import { keep } from './sky.js';

const sheet = () => $('#sheet'); let shown = null, leave = null, opener = null;
export const isOpen = () => !!shown;
export function close() { if (!shown) return; leave?.(); leave = null; shown = null; sheet().hidden = true; sheet().className = 'glass sheet'; for (const b of document.querySelectorAll('#pill [aria-expanded=true]')) b.setAttribute('aria-expanded', 'false'); if (sheet().contains(document.activeElement)) opener?.focus(); }
export function show(name, build, from) { if (shown === name) { close(); return; } close(); shown = name; opener = from; const s = sheet(); s.replaceChildren(); s.classList.add(name); s.hidden = false; leave = build(s) ?? null; from?.setAttribute('aria-expanded', 'true'); s.animate([{ opacity: 0, transform: name === 'startsheet' ? 'translate(-50%, 14px) scale(.97)' : 'translate(-50%, -14px) scale(.97)' }, { opacity: 1, transform: 'translate(-50%, 0) scale(1)' }], { duration: 260, easing: 'cubic-bezier(.16,1,.3,1)' }); }

// ---- the state of the machine
let battery = null; const percent = () => battery ? Math.round(battery.level * 100) : null, span = s => s >= 3600 ? `${Math.floor(s / 3600)} h ${Math.round(s % 3600 / 60)} min` : `${Math.max(1, Math.round(s / 60))} min`;
function batteryIcon() { const p = percent(); return el('span', { class: 'batt' + (battery.charging ? ' charging' : p <= 15 ? ' low' : ''), 'aria-hidden': 'true' }, el('i', { style: `width:${Math.max(6, p)}%` })); }
const batteryText = () => battery.charging ? battery.level === 1 ? 'Full' : Number.isFinite(battery.chargingTime) && battery.chargingTime > 0 ? `Charging, full in ${span(battery.chargingTime)}` : 'Charging' : Number.isFinite(battery.dischargingTime) ? `${span(battery.dischargingTime)} left` : 'On battery';
const online = () => navigator.onLine, network = () => !online() ? 'Offline' : navigator.connection?.type === 'wifi' ? 'Wi-Fi' : navigator.connection?.type === 'ethernet' ? 'Ethernet' : navigator.connection?.type === 'cellular' ? 'Mobile data' : 'Online';

const LINKS = [['Wi-Fi', 'wifi', 'networks?type=WiFi'], ['Bluetooth', 'bluetooth', 'bluetoothDevices'], ['Display', 'screen', 'display'], ['Sound', 'sound', 'audio'], ['Accessibility', 'person', 'osAccessibility'], ['All settings', 'gear', '']];
function quickPage(s) {
  const facts = el('div', { class: 'facts' }), tiles = el('div', { class: 'tiles' });
  const draw = () => facts.replaceChildren(...[battery && el('div', { class: 'fact' }, batteryIcon(), el('div', {}, el('b', { text: percent() + '%' }), el('small', { text: batteryText() }))), el('div', { class: 'fact' }, symbol(online() ? 'wifi' : 'off'), el('div', {}, el('b', { text: network() }), el('small', { text: online() ? navigator.connection?.downlink ? `About ${navigator.connection.downlink} Mbit/s` : 'Connected' : 'No internet right now' })))].filter(Boolean));
  draw(); s.append(facts, tiles, el('div', { class: 'foot' }, el('button', { class: 'text', type: 'button', text: 'PillDock settings', onclick: e => show('settings', settingsPage, opener) })));
  // Only ChromeOS has these pages.
  chrome.runtime.getPlatformInfo().then(p => { if (p.os === 'cros') tiles.append(...LINKS.map(([name, icon, page]) => el('button', { type: 'button', onclick: () => { chrome.tabs.create({ url: 'chrome://os-settings/' + page }); close(); } }, symbol(icon), el('span', { text: name })))); });
  states.add(draw); return () => states.delete(draw);
}
const states = new Set(), stateChanged = () => { for (const f of states) f(); };

// ---- the calendar
function calendarPage(s) {
  const now = new Date(); let month = new Date(now.getFullYear(), now.getMonth(), 1), picked = dayKey(now); const loc = new Intl.Locale(navigator.language), first = ((loc.getWeekInfo?.() ?? loc.weekInfo)?.firstDay ?? 7) % 7;
  const title = el('h2'), week = el('div', { class: 'week', 'aria-hidden': 'true' }), days = el('div', { class: 'days' }), label = el('label', { for: 'note' }), note = el('textarea', { id: 'note', rows: 3, maxlength: 2000 });
  for (let i = 0; i < 7; i++) week.append(el('span', { text: new Date(2023, 0, 1 + first + i).toLocaleDateString([], { weekday: 'narrow' }) })); // 1 January 2023 was a Sunday
  const turn = by => { month = new Date(month.getFullYear(), month.getMonth() + by, 1); draw(); }; let wait; const write = () => { clearTimeout(wait); const text = note.value.trim(), notes = { ...settings.notes }; if ((notes[picked] ?? '') === text) return; if (text) notes[picked] = text; else delete notes[picked]; save({ notes }); };
  function pick(key) { write(); picked = key; draw(); note.focus(); }
  function draw() {
    title.textContent = month.toLocaleDateString([], { month: 'long', year: 'numeric' }); const lead = (month.getDay() - first + 7) % 7, count = new Date(month.getFullYear(), month.getMonth() + 1, 0).getDate(), today = dayKey(new Date());
    days.replaceChildren(...Array.from({ length: lead }, () => el('span')), ...Array.from({ length: count }, (_, i) => { const d = new Date(month.getFullYear(), month.getMonth(), i + 1), key = dayKey(d); return el('button', { type: 'button', class: [key === today && 'today', key === picked && 'picked', settings.notes[key] && 'noted'].filter(Boolean).join(' '), 'aria-label': d.toLocaleDateString([], { dateStyle: 'full' }) + (settings.notes[key] ? ', has a note' : ''), 'aria-pressed': key === picked, text: i + 1, onclick: () => pick(key) }); }));
    const [y, m, d] = picked.split('-').map(Number); label.textContent = 'Note for ' + new Date(y, m - 1, d).toLocaleDateString([], { weekday: 'long', day: 'numeric', month: 'long' }); if (note.dataset.of !== picked) { note.dataset.of = picked; note.value = settings.notes[picked] ?? ''; note.placeholder = 'Write something to remember'; }
  }
  note.addEventListener('input', () => { clearTimeout(wait); wait = setTimeout(write, 500); }); note.addEventListener('blur', write); const changed = keys => { if (keys.includes('notes') && s.contains(days)) draw(); }; onChange(changed);
  s.append(el('header', {}, title, button('Last month', 'back', () => turn(-1)), button('Next month', 'next', () => turn(1))), week, days, label, note); draw(); return write;
}

// ---- the settings
function settingsPage(s) {
  const row = (text, more, control) => el('label', { class: 'set' }, el('span', {}, el('b', { text }), more && el('small', { text: more })), control);
  const flip = (on, change, name) => { const i = el('input', { type: 'checkbox', role: 'switch', class: 'switch' }); i.checked = on; i.addEventListener('change', async () => { const r = await change(i.checked); if (typeof r === 'boolean') i.checked = r; }); return i; };
  const slide = (key, min, max) => { const i = el('input', { type: 'range', min, max, value: settings[key] }), paint = () => i.style.setProperty('--v', (i.value - min) / (max - min)); paint(); i.addEventListener('input', () => { paint(); settings[key] = +i.value; apply(); if (key === 'size') dispatchEvent(new Event('resize')); }); i.addEventListener('change', () => save({ [key]: +i.value })); return i; };
  const pick = (key, choices, then) => el('span', { class: 'pick', role: 'radiogroup' }, choices.map(([v, name]) => { const i = el('input', { type: 'radio', name: key, value: v }); i.checked = settings[key] === v; i.addEventListener('change', () => (then?.(v) ?? save({ [key]: v }))); return el('label', {}, i, el('span', { text: name })); }));
  const file = el('input', { type: 'file', accept: 'image/*', hidden: true, onchange: async () => { const f = file.files[0]; if (!f) return; try { await keep(f); await save({ sky: settings.sky === 'own' ? 'day' : 'own' }); await save({ sky: 'own' }); trouble.textContent = ''; } catch { trouble.textContent = 'That picture could not be opened.'; } draw(); } }), trouble = el('p', { class: 'say', role: 'status' });
  async function draw() {
    const [songs, marks] = await Promise.all([music.allowed(), chrome.permissions.contains({ permissions: ['bookmarks'] })]);
    s.replaceChildren(el('header', {}, el('h2', { text: 'PillDock settings' }), button('Close', 'close', close)),
      el('div', { class: 'set' }, el('span', {}, el('b', { text: 'Theme' }), el('small', { text: 'Automatic follows the background' })), pick('theme', [['auto', 'Automatic'], ['light', 'Light'], ['dark', 'Dark']])),
      el('div', { class: 'set' }, el('span', {}, el('b', { text: 'Background' }), el('small', { text: 'The sky goes with the time of day' })), pick('sky', [['day', 'Sky'], ['own', 'My picture']], v => v === 'own' ? (file.click(), draw(), true) : save({ sky: v }))), file, trouble,
      row('Transparency', null, slide('clear', 0, 100)), row('Icon size', null, slide('size', 32, 64)), row('Magnify on hover', 'Icons swell under the pointer', flip(settings.magnify, v => { save({ magnify: v }); })), row('Hide the dock', 'It comes back when the pointer is at the bottom edge', flip(settings.hide, v => { save({ hide: v }); })),
      row('Music controls', 'Needs access to the pages that play', flip(songs, v => v ? music.ask() : music.giveBack().then(r => !r))), row('Search my bookmarks', 'Needs access to your bookmarks', flip(marks, v => v ? chrome.permissions.request({ permissions: ['bookmarks'] }) : chrome.permissions.remove({ permissions: ['bookmarks'] }).then(r => !r))),
      el('div', { class: 'foot' }, el('button', { class: 'text', type: 'button', text: 'Reset the look', onclick: async () => { await reset(); draw(); } }), el('small', { text: 'Version ' + chrome.runtime.getManifest().version })));
  }
  draw();
}
export const openSettings = () => show('settings', settingsPage, $('#pill .state'));
export function apply() { document.documentElement.style.setProperty('--clear', settings.clear / 100); }

// ---- the pill itself
export async function begin() {
  const pill = $('#pill'), part = (cls, label, name, page) => { const b = el('button', { class: 'part ' + cls, type: 'button', 'aria-label': label, 'aria-expanded': 'false', onclick: () => show(name, page, b) }); return b; };
  const song = part('song', 'What is playing', 'music', music.musicPage), state = part('state', 'Battery and network', 'quick', quickPage), date = part('date', 'Calendar', 'calendar', calendarPage); pill.append(song, state, date);
  const waves = el('span', { class: 'bars', 'aria-hidden': 'true' }, el('b'), el('b'), el('b')), name = el('span'); song.append(waves, name); song.hidden = true;
  music.onMusic(() => { const n = music.now; song.hidden = !n.tab; name.textContent = n.title; pill.classList.toggle('playing', n.playing); if (!n.tab && shown === 'music') close(); }); music.begin();
  const drawState = () => state.replaceChildren(...[symbol(online() ? 'wifi' : 'off'), battery && batteryIcon(), battery && el('span', { text: percent() + '%' })].filter(Boolean)); states.add(drawState); drawState();
  addEventListener('online', stateChanged); addEventListener('offline', stateChanged); navigator.connection?.addEventListener('change', stateChanged);
  navigator.getBattery?.().then(b => { if (b.charging && b.level === 1 && b.chargingTime === 0 && b.dischargingTime === Infinity && !/CrOS/.test(navigator.userAgent)) return; battery = b; for (const e of ['levelchange', 'chargingchange', 'chargingtimechange', 'dischargingtimechange']) b.addEventListener(e, stateChanged); stateChanged(); }).catch(() => {}); // a PC without a battery says "full and charging"
  const tick = () => { const d = new Date(); date.replaceChildren(el('span', { text: d.toLocaleDateString([], { weekday: 'short', day: 'numeric', month: 'short' }) }), el('b', { text: time(d) })); $('#clock').textContent = time(d).replace(/\s?[AP]M$/i, ''); $('#clock').dateTime = d.toISOString(); $('#day').textContent = d.toLocaleDateString([], { weekday: 'long', day: 'numeric', month: 'long' }); }; everyMinute(tick);
  document.addEventListener('pointerdown', e => { if (shown && !sheet().contains(e.target) && !pill.contains(e.target) && !$('#dock').contains(e.target)) close(); }); apply(); onChange(apply);
}

// Small helpers for building the page.
export const $ = (s, e = document) => e.querySelector(s), $$ = (s, e = document) => [...e.querySelectorAll(s)];
export const clamp = (v, a, b) => Math.min(b, Math.max(a, v));
export const still = matchMedia('(prefers-reduced-motion: reduce)').matches;

export function el(tag, props = {}, ...kids) {
  const e = document.createElement(tag);
  for (const [k, v] of Object.entries(props)) {
    if (v == null || v === false) continue;
    if (k === 'text') e.textContent = v; else if (k === 'style') e.style.cssText = v; else if (k.startsWith('on')) e.addEventListener(k.slice(2), v); else e.setAttribute(k, v === true ? '' : v);
  }
  e.append(...kids.flat().filter(k => k != null)); return e;
}

const line = (d, more = '') => `<path d="${d}" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"/>${more}`;
const SYMBOLS = {
  search: line('M10.500 4a6.500 6.500 0 1 1 0 13 6.500 6.500 0 0 1 0-13ZM15.300 15.300 20 20'), close: line('M6.500 6.500l11 11m0-11-11 11'), back: line('M14.500 5.500 8 12l6.500 6.500'), next: line('M9.500 5.500 16 12l-6.500 6.500'),
  wifi: line('M3 9.500a13.500 13.500 0 0 1 18 0M6 13a9 9 0 0 1 12 0M9 16.400a4.600 4.600 0 0 1 6 0', '<circle cx="12" cy="19.400" r="1.500" fill="currentColor"/>'), off: line('M3 9.500a13.500 13.500 0 0 1 18 0M6 13a9 9 0 0 1 12 0M4 4l16 16'),
  gear: line('M4 7h9m5 0h2M4 17h2m5 0h9M15.500 4.500a2.500 2.500 0 1 1 0 5 2.500 2.500 0 0 1 0-5ZM8.500 14.500a2.500 2.500 0 1 1 0 5 2.500 2.500 0 0 1 0-5Z'), plus: line('M12 5v14M5 12h14'), web: line('M12 3.500a8.500 8.500 0 1 1 0 17 8.500 8.500 0 0 1 0-17ZM3.700 12h16.600M12 3.500c5 5.500 5 11.500 0 17-5-5.500-5-11.500 0-17Z'),
  tab: line('M4 8.500A2.500 2.500 0 0 1 6.500 6h11A2.500 2.500 0 0 1 20 8.500v7a2.500 2.500 0 0 1-2.500 2.500h-11A2.500 2.500 0 0 1 4 15.500ZM4 10.500h16'), star: line('m12 4 2.400 5.100 5.600.700-4.100 3.800 1.100 5.500L12 16.400l-5 2.700 1.100-5.500L4 9.800l5.600-.700Z'), sum: line('M5 9h14M5 15h14'),
  play: '<path d="M8 5.200v13.600a.8.8 0 0 0 1.200.7l10.600-6.800a.8.8 0 0 0 0-1.400L9.200 4.500a.8.8 0 0 0-1.200.7Z" fill="currentColor"/>', pause: '<rect x="6.500" y="5" width="4" height="14" rx="1.400" fill="currentColor"/><rect x="13.500" y="5" width="4" height="14" rx="1.400" fill="currentColor"/>',
  sound: line('M5 9.500h3l4-3.500v12l-4-3.500H5ZM15.500 9a4 4 0 0 1 0 6M18 6.500a7.500 7.500 0 0 1 0 11'), mute: line('M5 9.500h3l4-3.500v12l-4-3.500H5ZM16 10l4 4m0-4-4 4'), less: line('M11 7 6 12l5 5M18 7l-5 5 5 5'), more: line('m6 7 5 5-5 5m7-10 5 5-5 5'),
  bluetooth: line('m7 7.500 10 9-5 4.500V3l5 4.500-10 9'), screen: line('M4 6.500A1.500 1.500 0 0 1 5.500 5h13A1.500 1.500 0 0 1 20 6.500v8a1.500 1.500 0 0 1-1.500 1.500h-13A1.500 1.500 0 0 1 4 14.500ZM9 19.500h6'), person: line('M12 4a2 2 0 1 1 0 4 2 2 0 0 1 0-4ZM5 9.500l5 1.300v3.700L8 20m11-10.500-5 1.300v3.700l2 5.500'),
  bolt: '<path d="M13 3 6 13.500h4.500L10 21l7.500-11H13Z" fill="currentColor"/>',
};
export function symbol(name) { const s = document.createElementNS('http://www.w3.org/2000/svg', 'svg'); s.setAttribute('viewBox', '0 0 24 24'); s.setAttribute('aria-hidden', 'true'); s.innerHTML = SYMBOLS[name]; return s; } // only from the list above
export const button = (label, icon, onclick, cls = 'round') => el('button', { class: cls, 'aria-label': label, title: label, type: 'button', onclick }, symbol(icon));

export const time = d => d.toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' });
export const minutes = s => `${Math.floor(s / 60)}:${String(Math.floor(s % 60)).padStart(2, '0')}`;
export const dayKey = d => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;

// Calls at the start of every minute, and right away when the tab is looked at again.
export function everyMinute(f) {
  let t; const go = () => { clearTimeout(t); f(); if (!document.hidden) t = setTimeout(go, 60050 - Date.now() % 60000); };
  document.addEventListener('visibilitychange', () => document.hidden ? clearTimeout(t) : go()); go();
}

// The page behind the Start button: all pinned sites, what is open, and a place to add a website. Also shown in the toolbar button's window.
import { settings, save, onChange } from './store.js';
import { el, button, symbol } from './parts.js';
import { address, apps, goTo, hostOf, nameOf, open, tile, use, watch } from './sites.js';

export function startPage(holder, done = () => {}) {
  const grid = el('div', { class: 'grid' }), tabs = el('div', { class: 'rows' }), name = el('input', { type: 'text', 'aria-label': 'Name', placeholder: 'Name (optional)', maxlength: 40 }), url = el('input', { type: 'text', 'aria-label': 'Address', placeholder: 'Address, for example wikipedia.org', spellcheck: 'false' }), say = el('p', { class: 'say', role: 'status' });
  const form = el('form', { class: 'add', hidden: true, onsubmit: async e => {
    e.preventDefault(); const a = address(url.value); if (!a) { say.textContent = 'That is not an address. Try something like wikipedia.org.'; return; } if (settings.pins.some(p => p.url === a)) { say.textContent = 'It is already in your dock.'; return; }
    await save({ pins: [...settings.pins, { name: name.value.trim() || nameOf(hostOf(a)), url: a }] }); url.value = name.value = say.textContent = ''; form.hidden = true;
  } }, url, name, el('button', { class: 'text', type: 'submit', text: 'Add to the dock' }), say);
  holder.replaceChildren(el('header', {}, el('h2', { text: 'Pinned' }), button('Add a website', 'plus', () => { form.hidden = !form.hidden; if (!form.hidden) url.focus(); })), form, grid, el('header', {}, el('h2', { text: 'Open now' })), tabs);
  async function draw() {
    const all = await apps(), pins = all.filter(a => a.pin), open = all.flatMap(a => a.tabs).sort((x, y) => (y.lastAccessed ?? 0) - (x.lastAccessed ?? 0)).slice(0, 12);
    grid.replaceChildren(...pins.map(a => el('button', { class: 'app', type: 'button', onclick: e => { use(a, e.ctrlKey || e.metaKey ? 'tab' : undefined); done(); } }, tile(a), el('span', { text: a.name })))); if (!pins.length) grid.append(el('p', { class: 'say', text: 'Nothing is pinned yet. Press + to add a website.' }));
    tabs.replaceChildren(...open.map(t => el('div', { class: 'row' }, el('button', { class: 'wide', type: 'button', onclick: () => { goTo(t); done(); } }, tile({ name: t.title || '?', url: t.url, tabs: [t] }), el('span', { text: t.title || hostOf(t.url) })), button('Close tab', 'close', () => chrome.tabs.remove(t.id))))); if (!open.length) tabs.append(el('p', { class: 'say', text: 'No websites are open.' }));
  }
  draw(); return draw;
}

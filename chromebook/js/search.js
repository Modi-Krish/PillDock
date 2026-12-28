// One field for everything: pinned sites, open tabs, bookmarks if allowed, sums, addresses, and the browser's own search engine.
import { settings } from './store.js';
import { el, symbol } from './parts.js';
import { apps, address, goTo, hostOf, open, tile } from './sites.js';

// ---- sums, worked out by hand: an extension may not run text as code
export function sum(text) {
  const s = text.replace(/\s+/g, '').replace(/×/g, '*').replace(/÷/g, '/').replace(/,(?=\d{3}(\D|$))/g, ''); if (!/^[-+*/^%().\d]+$/.test(s) || !/\d.*[-+*/^%]|[-+*/^%(].*\d/.test(s) || /^-?[\d.]+$/.test(s)) return null;
  let i = 0; const eat = c => s[i] === c && ++i;
  const atom = () => { if (eat('-')) return -power(); if (eat('+')) return power(); let v; if (eat('(')) { v = plus(); if (!eat(')')) throw 0; } else { const m = /^(\d+\.?\d*|\.\d+)/.exec(s.slice(i)); if (!m) throw 0; i += m[0].length; v = +m[0]; } while (s[i] === '%' && !/[\d(.]/.test(s[i + 1] ?? '')) { i++; v /= 100; } return v; };
  const power = () => { const v = atom(); return eat('^') ? v ** power() : v; };
  const times = () => { let v = power(); for (;;) if (eat('*')) v *= power(); else if (eat('/')) v /= power(); else if (eat('%')) v %= power(); else return v; };
  const plus = () => { let v = times(); for (;;) if (eat('+')) v += times(); else if (eat('-')) v -= times(); else return v; };
  try { const v = plus(); return i === s.length && Number.isFinite(v) ? String(+v.toPrecision(12)) : null; } catch { return null; }
}

// Every word has to be somewhere; a hit at the start of a word counts more.
export function rate(words, ...fields) {
  let total = 0; for (const w of words) { let best = 0; fields.forEach((f, n) => { const at = (f ?? '').toLowerCase().indexOf(w); if (at < 0) return; best = Math.max(best, (at === 0 ? 4 : /[\s./_-]/.test(f[at - 1]) ? 3 : 1) - n * .4); }); if (!best) return 0; total += best; } return total;
}

export async function results(text) {
  const q = text.trim(), words = q.toLowerCase().split(/\s+/).filter(Boolean), list = []; if (!q) return list;
  const s = sum(q); if (s !== null) list.push({ icon: 'sum', name: s, more: 'Copy the result', run: () => navigator.clipboard.writeText(s), stays: true });
  const a = address(q); if (a) list.push({ icon: 'web', name: hostOf(a) + (new URL(a).pathname.length > 1 ? new URL(a).pathname : ''), more: 'Open this address', run: how => open(a, how) });
  const all = await apps(), found = [];
  for (const p of all) { const r = rate(words, p.name, hostOf(p.url)); if (r && p.pin) found.push({ r: r + 2, app: p, name: p.name, more: p.tabs.length ? 'Open now' : hostOf(p.url), run: how => how || !p.tabs.length ? open(p.url, how) : goTo(p.tabs[0]) }); }
  for (const p of all) for (const t of p.tabs) { const r = rate(words, t.title, hostOf(t.url)); if (r) found.push({ r, app: { name: t.title || p.name, url: t.url, tabs: [t] }, name: t.title || p.name, more: 'Switch to this tab', run: () => goTo(t) }); }
  if (await chrome.permissions.contains({ permissions: ['bookmarks'] })) for (const b of await chrome.bookmarks.search(q)) if (hostOf(b.url)) found.push({ r: rate(words, b.title, b.url) - .5 || .1, app: { name: b.title || hostOf(b.url), url: b.url }, name: b.title || hostOf(b.url), more: 'Bookmark', run: how => open(b.url, how) });
  found.sort((x, y) => y.r - x.r); const seen = new Set(); for (const f of found) { const key = f.more + f.name + f.app.url; if (!seen.has(key) && list.length < 7) { seen.add(key); list.push(f); } }
  const web = { icon: 'search', name: q, more: 'Search the web', run: how => chrome.search.query({ text: q, disposition: how || document.body.classList.contains('popup') ? 'NEW_TAB' : 'CURRENT_TAB' }) };
  // Something that was clearly meant (an address, a sum, the start of a pinned site's name) comes first, otherwise the web does.
  list.splice(list.length && (list[0].icon || list[0].r >= 5) ? list.length : 0, 0, web); return list;
}

export function searchField(holder, { onText } = {}) {
  let shown = [], hot = 0, turn = 0;
  const input = el('input', { type: 'text', role: 'combobox', 'aria-label': 'Search', 'aria-expanded': 'false', 'aria-controls': 'hits', placeholder: 'Search or type an address', autocomplete: 'off', spellcheck: 'false' }), hits = el('div', { id: 'hits', role: 'listbox' });
  const field = el('div', { class: 'glass field' }, el('label', { class: 'entry' }, symbol('search'), input), hits); holder.append(field);
  const mark = n => { hot = n; [...hits.children].forEach((c, i) => c.setAttribute('aria-selected', i === hot)); input.setAttribute('aria-activedescendant', shown.length ? 'hit' + hot : ''); };
  async function look() {
    const mine = ++turn, list = await results(input.value); if (mine !== turn) return; shown = list; field.classList.toggle('open', !!list.length); input.setAttribute('aria-expanded', !!list.length); onText?.(input.value);
    hits.replaceChildren(...list.map((r, i) => el('div', { class: 'hit', role: 'option', id: 'hit' + i, onclick: e => go(i, e), onpointermove: () => hot !== i && mark(i) }, r.icon ? el('span', { class: 'sign' }, symbol(r.icon)) : tile(r.app), el('b', { text: r.name }), el('small', { text: r.more })))); mark(0);
  }
  async function go(i, e = {}) { const r = shown[i]; if (!r) return; await r.run(e.ctrlKey || e.metaKey || e.button === 1 ? 'tab' : undefined); if (r.stays) { hits.children[i].querySelector('small').textContent = 'Copied'; return; } clear(); if (document.body.classList.contains('popup')) close(); }
  const clear = () => { input.value = ''; look(); };
  input.addEventListener('input', look);
  input.addEventListener('keydown', e => {
    if (e.isComposing) return; if (e.key === 'ArrowDown' || e.key === 'ArrowUp') { e.preventDefault(); if (shown.length) mark((hot + (e.key === 'ArrowDown' ? 1 : shown.length - 1)) % shown.length); }
    else if (e.key === 'Enter') { e.preventDefault(); const text = input.value; (shown.length ? Promise.resolve() : look()).then(() => text.trim() && go(hot, e)); } else if (e.key === 'Escape' && input.value) { e.stopPropagation(); e.preventDefault(); clear(); }
  });
  return { input, clear, type(c) { input.focus(); input.value += c; look(); } };
}

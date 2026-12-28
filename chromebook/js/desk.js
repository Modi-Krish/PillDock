// The new tab page.
import { load } from './store.js';
import { $ } from './parts.js';
import * as sky from './sky.js';
import * as pill from './pill.js';
import * as dock from './dock.js';
import { searchField } from './search.js';
import { startPage } from './start.js';
import { watch } from './sites.js';
import { onChange } from './store.js';

await load(); await sky.begin(); await pill.begin(); const field = searchField($('#find'), { onText: t => document.body.classList.toggle('finding', !!t.trim()) });
let drawStart = null; const start = () => pill.show('startsheet', s => { drawStart = startPage(s, pill.close); return () => { drawStart = null; }; }, $('#dock .start'));
watch(() => drawStart?.()); onChange(k => { if (k.includes('pins')) drawStart?.(); }); await dock.begin(start, pill.isOpen); document.body.classList.add('ready');

// Typing anywhere searches; Esc closes what is open.
document.addEventListener('keydown', e => {
  if (e.key === 'Escape') { if (pill.isOpen()) pill.close(); else $('#menu').hidden = true; return; }
  if (e.ctrlKey || e.altKey || e.metaKey || e.isComposing || e.key.length !== 1 || e.key === ' ' || /^(INPUT|TEXTAREA)$/.test(document.activeElement?.tagName) || pill.isOpen()) return; e.preventDefault(); field.type(e.key);
});
document.addEventListener('contextmenu', e => { if (e.target.closest('#middle, #sky') || e.target === document.body || e.target === document.documentElement) { e.preventDefault(); if (!pill.isOpen()) pill.openSettings(); } });

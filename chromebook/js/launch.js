// The small window of the toolbar button (or Alt+Shift+P), for when no new tab is in front.
import { load, onChange, settings } from './store.js';
import { $ } from './parts.js';
import { searchField } from './search.js';
import { startPage } from './start.js';
import { watch } from './sites.js';

await load();
const light = settings.theme === 'light' || settings.theme === 'auto' && !matchMedia('(prefers-color-scheme: dark)').matches; document.body.classList.toggle('light', light); document.body.classList.toggle('dark', !light);
const start = $('#start'), field = searchField($('#find'), { onText: t => { start.hidden = !!t.trim(); } }), draw = startPage(start, () => close());
watch(draw); onChange(k => k.includes('pins') && draw()); field.input.focus();

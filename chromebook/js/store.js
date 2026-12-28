// Everything PillDock remembers stays in this browser (chrome.storage.local). Nothing is sent anywhere.
export const DEFAULTS = {
  theme: 'auto', sky: 'day', clear: 74, size: 46, magnify: true, hide: false,
  pins: [
    { name: 'Gmail', url: 'https://mail.google.com/' }, { name: 'Drive', url: 'https://drive.google.com/' }, { name: 'Docs', url: 'https://docs.google.com/document/' },
    { name: 'Calendar', url: 'https://calendar.google.com/' }, { name: 'Photos', url: 'https://photos.google.com/' }, { name: 'YouTube', url: 'https://www.youtube.com/' },
  ],
  notes: {},
};
export const settings = structuredClone(DEFAULTS);
const heard = new Set();
export const onChange = f => heard.add(f);

export async function load() { Object.assign(settings, await chrome.storage.local.get(DEFAULTS)); }
export async function save(change) { Object.assign(settings, change); tell(Object.keys(change)); await chrome.storage.local.set(change); }
export async function reset() { const { pins, notes, ...looks } = structuredClone(DEFAULTS); await save(looks); } // pins and notes are the user's own work
function tell(keys) { for (const f of heard) f(keys); }

// Another tab changed something.
chrome.storage.onChanged.addListener((changes, area) => {
  if (area !== 'local') return;
  const fresh = Object.keys(changes).filter(k => k in DEFAULTS && JSON.stringify(settings[k]) !== JSON.stringify(changes[k].newValue ?? DEFAULTS[k]));
  for (const k of fresh) settings[k] = changes[k].newValue ?? structuredClone(DEFAULTS[k]);
  if (fresh.length) tell(fresh);
});

// The user's own background, already made as small as the screen allows. Kept apart, because it is large.
export const picture = { get: async () => (await chrome.storage.local.get('picture')).picture, set: p => chrome.storage.local.set({ picture: p }) };

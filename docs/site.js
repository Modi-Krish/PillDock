// PillDock website. No libraries, nothing loaded from anywhere else.
(() => {
  'use strict';
  const $ = (s, e = document) => e.querySelector(s), $$ = (s, e = document) => [...e.querySelectorAll(s)], body = document.body;
  const still = matchMedia('(prefers-reduced-motion: reduce)').matches, touch = matchMedia('(hover: none)').matches;
  const clamp = (v, a, b) => Math.min(b, Math.max(a, v)), mix = (a, b, t) => a + (b - a) * t, mix3 = (a, b, t) => a.map((v, i) => mix(v, b[i], t));
  const hex = h => [1, 3, 5].map(i => parseInt(h.substr(i, 2), 16) / 255);

  // The right file for the computer that looks at this page, as far as the browser tells.
  const files = href => $$('[data-download]').forEach(a => { a.href = href; });
  if (/CrOS/.test(navigator.userAgent)) { files('https://github.com/Modi-Krish/PillDock/blob/main/chromebook/README.md'); $('[data-label]').textContent = 'Get it for Chromebook'; }
  else navigator.userAgentData?.getHighEntropyValues?.(['architecture', 'platform']).then(d => { if (d.platform === 'Windows' && d.architecture === 'arm') files('https://github.com/Modi-Krish/PillDock/releases/latest/download/PillDock-arm64.exe'); }).catch(() => {});

  if (touch) $('.nudge').textContent = 'Tap the dock to look around';

  // ---- the day. Each moment has a sky (top, middle, horizon) and three ribbon colours.
  const DAY = [
    [372, '#171a45', '#8a3f6e', '#ffab73', '#5b4fd0', '#ff7d6b', '#ffc98a'],
    [560, '#5ea9ee', '#a9d4f7', '#ffe3c4', '#3f8df0', '#ffffff', '#ffc2a3'],
    [750, '#4a9df2', '#9bd0fb', '#e9f6ff', '#2f7fe6', '#ffffff', '#8fe3d2'],
    [960, '#4b86cf', '#d8b79f', '#ffc07a', '#3a6fc4', '#ffd9a0', '#ff8f66'],
    [1070, '#232a5e', '#b0486a', '#ff8a4c', '#5a3f9e', '#ff6f52', '#ffc36b'],
    [1180, '#12163c', '#4b2a66', '#b84a63', '#3646b8', '#a43c86', '#ff8a66'],
    [1290, '#080c22', '#11244a', '#1c4a66', '#1f5fae', '#18a08a', '#5ad1c0'],
    [1365, '#05070f', '#0b1a30', '#123a44', '#174b96', '#1aa585', '#8ff0c9'],
  ].map(d => [d[0], ...d.slice(1).map(hex)]);
  function sky(m) { let i = 0; while (i < DAY.length - 2 && m > DAY[i + 1][0]) i++; const a = DAY[i], b = DAY[i + 1], t = clamp((m - a[0]) / (b[0] - a[0]), 0, 1); return a.slice(1).map((c, k) => mix3(c, b[k + 1], t)); }

  const stops = $$('section[data-time]').map(e => ({ e, t: +e.dataset.time })); let minute = 372, light = null, shown = '';
  function measure() { for (const s of stops) { const r = s.e.getBoundingClientRect(); s.y = r.top + scrollY + Math.min(r.height, innerHeight) / 2; s.top = r.top + scrollY; s.end = r.bottom + scrollY; } }
  function when() {
    const y = scrollY + innerHeight / 2; let i = 0; while (i < stops.length - 2 && y > stops[i + 1].y) i++;
    const a = stops[i], b = stops[i + 1]; return mix(a.t, b.t, clamp((y - a.y) / (b.y - a.y), 0, 1));
  }
  function setTime() {
    minute = when(); const leave = clamp(scrollY / (innerHeight * .7), 0, 1); calm = 1 - .56 * leave; daylight = clamp((minute - 420) / 90, 0, 1) * clamp((1010 - minute) / 60, 0, 1); body.classList.toggle('away', leave > .3); const h = Math.floor(minute / 60), m = Math.floor(minute % 60), s = `${h}:${String(m).padStart(2, '0')}`; if (s !== shown) $('#clock').textContent = shown = s;
    const day = minute > 470 && minute < 985; if (day !== light) { light = day; body.classList.toggle('light', day); body.classList.toggle('dark', !day); }
  }

  // ---- the sky itself: silky ribbons drawn on the graphics card, at a modest resolution
  const canvas = $('#sky'), gl = !/nogl/.test(location.hash) && canvas.getContext('webgl', { antialias: false, alpha: false, powerPreference: 'low-power' }); let draw = () => {}, mx = .5, my = .5, sx = .5, sy = .5, calm = 1, daylight = 0;
  if (gl) {
    const vs = 'attribute vec2 p;void main(){gl_Position=vec4(p,0.,1.);}', fs = `precision highp float;uniform vec2 r,m;uniform float t,calm,day;uniform vec3 c0,c1,c2,a0,a1,a2;
      float h(float n){return fract(sin(n*127.1)*43758.5453);}
      void main(){vec2 p=gl_FragCoord.xy/r;float x=p.x*r.x/r.y;vec3 c=mix(c2,c1,smoothstep(0.,.52,p.y));c=mix(c,c0,smoothstep(.4,1.,p.y));
      for(int i=0;i<8;i++){float f=float(i),s=h(f+1.);float y=.08+.115*f+.15*sin(x*(.62+s*.4)+t*(.045+.035*s)+f*.62)+.045*sin(x*1.9-t*.08+f*1.9)+(m.y-.5)*.05*(f-3.5)/3.5;
        float slope=.15*(.62+s*.4)*cos(x*(.62+s*.4)+t*(.045+.035*s)+f*.62)+.0855*cos(x*1.9-t*.08+f*1.9);
        float w=(.03+.062*(.5+.5*sin(x*.8+f*2.3+t*.06+(m.x-.5)*.8)))*sqrt(1.+slope*slope);float d=(p.y-y)/w;
        float inside=smoothstep(1.,.93,abs(d));float fold=.5+.5*d;vec3 k=mix(a0,a1,h(f*3.7));k=mix(k,a2,.5+.5*sin(x*1.05+f*1.31+t*.04));
        float gleam=exp(-pow((d-.52-.2*slope)*4.2,2.));k=k*(mix(.42,.8,day)+mix(.62,.26,day)*fold)+gleam*mix(.42,.3,day)*(k*.6+.4);
        float shade=smoothstep(-2.3,-.9,d)*(1.-smoothstep(-.9,-.6,d));c*=1.-shade*mix(.16,.05,day)*calm;
        c=mix(c,k,inside*(.5+.34*s)*calm);}
      c+=(h(dot(gl_FragCoord.xy,vec2(.129,.782)))-.5)/140.;gl_FragColor=vec4(c,1.);}`;
    const make = (k, s) => { const o = gl.createShader(k); gl.shaderSource(o, s); gl.compileShader(o); if (!gl.getShaderParameter(o, gl.COMPILE_STATUS)) console.warn(gl.getShaderInfoLog(o)); return o; };
    const p = gl.createProgram(); gl.attachShader(p, make(gl.VERTEX_SHADER, vs)); gl.attachShader(p, make(gl.FRAGMENT_SHADER, fs)); gl.linkProgram(p); gl.useProgram(p); gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer()); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), gl.STATIC_DRAW); gl.enableVertexAttribArray(0); gl.bindAttribLocation(p, 0, 'p'); gl.vertexAttribPointer(gl.getAttribLocation(p, 'p'), 2, gl.FLOAT, false, 0, 0);
    const u = Object.fromEntries(['r', 'm', 't', 'calm', 'day', 'c0', 'c1', 'c2', 'a0', 'a1', 'a2'].map(n => [n, gl.getUniformLocation(p, n)]));
    const size = () => { const k = Math.min(devicePixelRatio || 1, 1.5) * .72; canvas.width = Math.round(innerWidth * k); canvas.height = Math.round(innerHeight * k); gl.viewport(0, 0, canvas.width, canvas.height); }; size(); addEventListener('resize', size);
    draw = now => { sx += (mx - sx) * .04; sy += (my - sy) * .04; const c = sky(minute); gl.uniform2f(u.r, canvas.width, canvas.height); gl.uniform2f(u.m, sx, 1 - sy); gl.uniform1f(u.t, still ? 40 : 40 + now / 1000); gl.uniform1f(u.calm, calm); gl.uniform1f(u.day, daylight); ['c0', 'c1', 'c2', 'a0', 'a1', 'a2'].forEach((n, i) => gl.uniform3fv(u[n], c[i])); gl.drawArrays(gl.TRIANGLES, 0, 3); };
  } else draw = () => { const c = sky(minute).slice(0, 3).map(v => `rgb(${v.map(x => Math.round(x * 255))})`); canvas.style.background = `linear-gradient(${c})`; };

  // ---- the dock. Same curve as the app: how far a point moves is the area under the wave between it and the pointer.
  const ICONS = [
    ['Top', '#top', 'images/start-light.png', '<g fill="url(#gA)"><rect x="6" y="6" width="17" height="17" rx="3.500"/><rect x="25" y="6" width="17" height="17" rx="3.500"/><rect x="6" y="25" width="17" height="17" rx="3.500"/><rect x="25" y="25" width="17" height="17" rx="3.500"/></g>'],
    null,
    ['The dock', '#dock', 'images/windows-light.png', '<rect x="4" y="4" width="40" height="40" rx="11" fill="url(#gE)"/><rect x="9" y="27" width="30" height="10" rx="5" fill="#26345e"/><circle cx="16" cy="32" r="2.400" fill="#7cd3ff"/><circle cx="24" cy="32" r="2.400" fill="#ffd08a"/><circle cx="32" cy="32" r="2.400" fill="#ff8f8f"/><rect x="12" y="11" width="24" height="11" rx="3" fill="#b9c6de"/>'],
    ['Quick settings', '#pill-demo', 'images/quick-light.png', '<rect x="4" y="4" width="40" height="40" rx="11" fill="url(#gD)"/><rect x="11" y="13" width="26" height="8" rx="4" fill="#fff" opacity=".5"/><circle cx="31" cy="17" r="5.500" fill="#fff"/><rect x="11" y="27" width="26" height="8" rx="4" fill="#fff" opacity=".5"/><circle cx="18" cy="31" r="5.500" fill="#fff"/>'],
    ['Music', '#music', 'images/player.png', '<rect x="4" y="4" width="40" height="40" rx="11" fill="url(#gC)"/><path d="M19 32.500V16.200l14-3v16.100" fill="none" stroke="#fff" stroke-width="2.800" stroke-linejoin="round"/><circle cx="15.600" cy="32.700" r="3.900" fill="#fff"/><circle cx="29.600" cy="29.500" r="3.900" fill="#fff"/>'],
    ['Start and phone', '#start', 'images/start-dark.png', '<rect x="4" y="4" width="40" height="40" rx="11" fill="url(#gF)"/><rect x="11" y="11" width="15" height="4.500" rx="2.200" fill="#fff" opacity=".8"/><g fill="#8fd6ff"><rect x="11" y="20" width="6" height="6" rx="1.800"/><rect x="20" y="20" width="6" height="6" rx="1.800"/><rect x="11" y="30" width="6" height="6" rx="1.800"/><rect x="20" y="30" width="6" height="6" rx="1.800"/></g><rect x="30.500" y="11" width="8" height="25" rx="2.600" fill="none" stroke="#fff" stroke-width="1.700"/>'],
    ['Files', '#files', 'images/files-dark.png', '<path d="M5 13.500A4.500 4.500 0 0 1 9.500 9h8.300c1.300 0 2.500.6 3.300 1.600l2.300 2.900h15.100A4.500 4.500 0 0 1 43 18v3H5Z" fill="#e0a02c"/><rect x="5" y="16.500" width="38" height="23.500" rx="4.500" fill="#ffd062"/><rect x="11" y="31.500" width="14" height="3" rx="1.500" fill="#fff" opacity=".75"/>'],
    ['Memory', '#light', null, '<rect x="4" y="4" width="40" height="40" rx="11" fill="url(#gE)"/><path d="M24 11.500c5 6.500 8.500 10.300 8.500 15.300a8.500 8.500 0 0 1-17 0c0-5 3.500-8.800 8.500-15.300Z" fill="url(#gA)"/><path d="M20.500 27a3.700 3.700 0 0 0 3.300 3.900" stroke="#fff" stroke-width="1.900" fill="none" stroke-linecap="round"/>'],
    null,
    ['Download', '#install', null, '<rect x="4" y="4" width="40" height="40" rx="11" fill="url(#gB)"/><path d="M24 12.500v15m0 0 6-6m-6 6-6-6M14.500 34.500h19" fill="none" stroke="#fff" stroke-width="3" stroke-linecap="round" stroke-linejoin="round"/>'],
  ];
  const nav = $('#nav'), glass = nav.appendChild(document.createElement('div')); glass.className = 'body glass'; const items = [];
  for (const d of ICONS) {
    if (!d) { const e = nav.appendChild(document.createElement('i')); items.push({ e, bar: true, w: 18 }); continue; }
    const a = nav.appendChild(document.createElement('a')); a.href = d[1]; a.setAttribute('aria-label', d[0]); a.innerHTML = `<svg viewBox="0 0 48 48">${d[3]}</svg>`; items.push({ e: a, name: d[0], to: d[1], pic: d[2], w: 0 });
  }
  let icon = 46, rest = 0, height = 74, amount = 0, want = 0, cursor = 0, hot = null; const MORE = .62, REACH = 2.6;
  function lay() { const small = innerWidth <= 560; icon = small ? 38 : 46; height = small ? 62 : 74; let x = small ? 9 : 13; for (const i of items) { const w = i.bar ? (small ? 10 : 18) : icon + (small ? 5 : 14); i.c = x + w / 2; x += w; } rest = x + (small ? 9 : 13); nav.style.width = rest + 'px'; nav.style.setProperty('--rest', rest + 'px'); nav.style.setProperty('--full', icon * (1 + MORE) + 'px'); nav.style.setProperty('--k', 1 + MORE); bend(); place(); }
  const span = x => clamp((x - cursor) / (REACH * (icon + 14)), -1, 1), swell = x => amount * Math.cos(Math.PI / 2 * span(x)) ** 2, push = x => { const s = span(x); return amount * MORE * REACH * (icon + 14) * (s / 2 + Math.sin(Math.PI * s) / (2 * Math.PI)); };
  function place() {
    const l = push(0), r = push(rest); glass.style.left = l + 'px'; glass.style.width = rest + r - l + 'px';
    for (const i of items) { const x = i.c + push(i.c); i.x = x; i.e.style.transform = i.bar ? `translateX(${x}px)` : `translateX(${x}px) scale(${(1 + MORE * swell(i.c)) / (1 + MORE)})`; }
  }
  const box = () => nav.getBoundingClientRect();
  function over(x) { cursor = x - box().left; want = 1; let best = null; for (const i of items) if (!i.bar && (!best || Math.abs(i.c - cursor) < Math.abs(best.c - cursor))) best = i; if (best !== hot) { hot = best; ask(); } if (amount > .98) place(); }
  if (!touch) { nav.addEventListener('pointermove', e => over(e.clientX)); nav.addEventListener('pointerleave', () => { want = 0; hot = null; ask(); }); }
  nav.addEventListener('focusin', e => { const i = items.find(i => i.e === e.target); if (i && e.target.matches(':focus-visible')) { cursor = i.c; want = 1; hot = i; ask(); } }); nav.addEventListener('focusout', () => { want = 0; hot = null; ask(); });

  // small pictures above an icon, after a short rest on it
  const peek = $('#peek'); let timer; function ask() { clearTimeout(timer); if (!hot) { timer = setTimeout(() => peek.classList.remove('on'), 90); return; } timer = setTimeout(show, peek.classList.contains('on') ? 60 : 260); }
  function show() { if (!hot) return; const b = box(); $('b', peek).textContent = hot.name; const p = $('img', peek); p.style.display = hot.pic ? '' : 'none'; peek.style.width = hot.pic ? '' : 'auto'; if (hot.pic) p.src = hot.pic; $('b', peek).style.marginBottom = hot.pic ? '' : '0'; const w = peek.offsetWidth, h = peek.offsetHeight; peek.style.left = clamp(b.left + hot.x - w / 2, 10, innerWidth - w - 10) + 'px'; peek.style.top = b.top - h - icon * MORE - 6 + 'px'; peek.classList.add('on'); }

  // The rim of real glass bends what is behind it. Browsers that can, do.
  const bends = /Chrome\//.test(navigator.userAgent) && !touch && CSS.supports('backdrop-filter', 'url(#bend)'); function bend() {
    if (!bends) return; const w = Math.round(rest), h = height, r = h / 2, c = document.createElement('canvas'); c.width = w; c.height = h; const g = c.getContext('2d'), d = g.createImageData(w, h), band = 17;
    for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) { const cx = clamp(x, r, w - r), dx = x - cx, dy = y - r, len = Math.hypot(dx, dy) || 1, e = clamp((len - (r - band)) / band, 0, 1), k = e * e * (3 - 2 * e) * .5, o = (y * w + x) * 4; d.data[o] = 128 - dx / len * k * 255; d.data[o + 1] = 128 - dy / len * k * 255; d.data[o + 2] = 128; d.data[o + 3] = 255; }
    g.putImageData(d, 0, 0); $('#bendmap').setAttribute('href', c.toDataURL()); body.classList.add('bent');
  }

  // ---- songs made by the page itself, so the wave has something real to follow
  const SONGS = [
    { title: 'Evening Lights on the Water', artist: 'PillDock', len: 96, tint: '#ff7d5c', sky: ['#2b1055', '#b5305f', '#ff7a45', '#160a24'], sun: '#ffe9b8', chords: [[50, 57, 62, 66], [47, 54, 59, 62], [43, 50, 55, 59], [45, 52, 57, 61]], beat: .5 },
    { title: 'Glass Morning', artist: 'PillDock', len: 84, tint: '#5cc8ff', sky: ['#0b3a6b', '#3f9bd8', '#bfe9ff', '#0b2540'], sun: '#ffffff', chords: [[48, 55, 60, 64], [53, 57, 60, 65], [45, 52, 57, 60], [43, 50, 55, 59]], beat: .42 },
    { title: 'Night Train, Window Seat', artist: 'PillDock', len: 108, tint: '#6fe3b4', sky: ['#04101c', '#0d3b46', '#1f8f78', '#02070d'], sun: '#d9fff0', chords: [[45, 52, 57, 60], [41, 48, 53, 57], [48, 55, 60, 64], [43, 50, 55, 58]], beat: .36 },
  ];
  let at = 0, song = SONGS[0], playing = false, pos = 0, audio, out, meter, bins, next = 0, step = 0, hills = 0, phase = 0, last = 0; const card = $('#card'), clock = s => `${Math.floor(s / 60)}:${String(Math.floor(s % 60)).padStart(2, '0')}`;
  function cover(c, s, seed) {
    const g = c.getContext('2d'), w = c.width, h = c.height, l = g.createLinearGradient(0, 0, 0, h); [[0, 0], [.45, 1], [.72, 2], [.735, 3], [1, 3]].forEach(([o, i]) => l.addColorStop(o, s.sky[i])); g.fillStyle = l; g.fillRect(0, 0, w, h);
    const hy = h * .73, r = h * .15, gl = g.createRadialGradient(w / 2, hy - r * .8, 0, w / 2, hy - r * .8, h * .42); gl.addColorStop(0, s.sun + 'cc'); gl.addColorStop(1, s.sun + '00'); g.fillStyle = gl; g.fillRect(0, 0, w, hy); g.save(); g.beginPath(); g.rect(0, 0, w, hy); g.clip(); g.fillStyle = s.sun; g.beginPath(); g.arc(w / 2, hy - r * .55, r, 0, 7); g.fill(); g.restore();
    let n = seed; const rnd = () => (n = (n * 16807) % 2147483647) / 2147483647; g.fillStyle = s.sun; for (let i = 0; i < 26; i++) { g.globalAlpha = .5 - i * .017; const ww = r * (.4 + rnd() * 2.2 * (1 + i / 20)); g.fillRect(w / 2 - ww / 2 + (rnd() - .5) * r * .7, hy + 6 + i * h * .0085, ww, Math.max(1, h * .0042)); } g.globalAlpha = .7; for (let i = 0; i < 34; i++) g.fillRect(rnd() * w, rnd() * h * .4, 1.500, 1.500); g.globalAlpha = 1;
  }
  let phMuted = false;
  function pick(i) {
    at = (i + SONGS.length) % SONGS.length; song = SONGS[at]; pos = 0; step = 0; card.style.setProperty('--tint', song.tint); $('#pill').style.setProperty('--tint', song.tint); $('#title').textContent = `${song.title}  \u2022  ${song.artist}`; $('#len').textContent = clock(song.len); const c = $('#cover'); c.width = 1000; c.height = 640; cover(c, song, 11 + at * 7); const t = $('#pillsong canvas'); cover(t, song, 11 + at * 7); $('#pillsong span').textContent = song.title; $('#phsong').textContent = song.title; $('#phby').textContent = song.artist; if (audio) next = audio.currentTime + .06;
  }
  function start() {
    audio = new (window.AudioContext || window.webkitAudioContext)(); out = audio.createGain(); out.gain.value = 0; const soft = audio.createBiquadFilter(); soft.type = 'lowpass'; soft.frequency.value = 2600; const echo = audio.createDelay(1), back = audio.createGain(); echo.delayTime.value = .34; back.gain.value = .32; meter = audio.createAnalyser(); meter.fftSize = 512; bins = new Uint8Array(512); const all = audio.createGain(); soft.connect(all); soft.connect(echo); echo.connect(back); back.connect(echo); back.connect(all); all.connect(meter); all.connect(out); out.connect(audio.destination); // measured before the volume, like in the app
    start.to = soft; loud();
  }
  const loud = () => { if (audio) out.gain.setTargetAtTime(playing && !phMuted ? .5 * ($('#loud').value / 100) ** 1.6 : 0, audio.currentTime, .06); };
  function note(midi, when, long, vol, kind) { const o = audio.createOscillator(), g = audio.createGain(); o.type = kind; o.frequency.value = 440 * 2 ** ((midi - 69) / 12); g.gain.setValueAtTime(0, when); g.gain.linearRampToValueAtTime(vol, when + (long > 1 ? .5 : .012)); g.gain.exponentialRampToValueAtTime(.0006, when + long); o.connect(g); g.connect(start.to); o.start(when); o.stop(when + long + .05); }
  function compose() { while (next < audio.currentTime + .25) { const bar = Math.floor(step / 8), ch = song.chords[bar % 4], k = step % 8; if (k === 0) { ch.forEach((n, i) => note(n, next, song.beat * 8.6, .1 - i * .012, i ? 'triangle' : 'sine')); note(ch[0] - 12, next, song.beat * 7, .2, 'sine'); } const order = [0, 2, 1, 3, 2, 3, 1, 2]; if (!(bar % 8 === 7 && k > 4)) note(ch[order[k]] + 24, next, .9, k % 4 === 0 ? .12 : .075, 'triangle'); if (k % 4 === 2) note(ch[(bar + k) % 4] + 36, next, .5, .03, 'sine'); next += song.beat; step++; } }
  function toggle(on = !playing) { if (on && !audio) start(); playing = on; if (audio) { audio.resume(); next = Math.max(next, audio.currentTime + .06); } loud(); const h = on ? '#i-pause' : '#i-play', l = on ? 'Pause' : 'Play'; $('#playicon').setAttribute('href', h); $('#phplayicon').setAttribute('href', h); $('[data-m=play]').setAttribute('aria-label', l); $('[data-pm=play]').setAttribute('aria-label', l); pillSong(); }
  $$('[data-m]').forEach(b => b.addEventListener('click', () => { const m = b.dataset.m; if (m === 'play') toggle(); else { pick(at + (m === 'next' ? 1 : -1)); if (!playing) toggle(true); } }));
  $('#seek').addEventListener('input', e => { pos = e.target.value / 1000 * song.len; }); $('#loud').addEventListener('input', e => { phMuted = false; phVolUI(); loud(); });
  const wave = $('#wave'), wg = wave.getContext('2d'); function level() { if (!playing || !meter) return 0; meter.getByteTimeDomainData(bins); let m = 0; for (const b of bins) m = Math.max(m, Math.abs(b - 128)); return m / 128; }
  function line(dt) {
    const l = level(), to = Math.min(1, Math.pow(l, .55) * 1.35); hills += (to - hills) * Math.min(1, dt * (to > hills ? 14 : 4)); phase += dt * 1.7; const k = Math.min(2, devicePixelRatio || 1), W = wave.clientWidth, H = wave.clientHeight; if (wave.width !== Math.round(W * k)) { wave.width = Math.round(W * k); wave.height = Math.round(H * k); }
    wg.setTransform(k, 0, 0, k, 0, 0); wg.clearRect(0, 0, W, H); const y = 40, r = 11, x = r + (W - 2 * r) * clamp(pos / song.len, 0, 1); wg.lineCap = 'round'; wg.lineWidth = 6; if (x + r + 8 < W - 3) { wg.strokeStyle = 'rgba(255,255,255,.34)'; wg.beginPath(); wg.moveTo(x + r + 8, y); wg.lineTo(W - 3, y); wg.stroke(); }
    if (hills > .004 && x > 24) for (const [n, sp, sh, hi, col] of [[1.9, .9, 0, 24, 'rgba(255,255,255,.34)'], [1.35, -.7, 2.1, 18, song.tint + 'a8']]) { wg.fillStyle = col; wg.beginPath(); wg.moveTo(0, y); for (let i = 1; i < 60; i++) { const t = i / 60; wg.lineTo(x * t, y - hi * hills * Math.sin(Math.PI * t) ** .8 * (.5 + .5 * Math.sin(n * 2 * Math.PI * t + phase * sp + sh))); } wg.lineTo(x, y); wg.fill(); }
    wg.strokeStyle = song.tint; wg.beginPath(); wg.moveTo(3, y); wg.lineTo(Math.max(4, x), y); wg.stroke(); const g = wg.createRadialGradient(x, y, 0, x, y, r * 2); g.addColorStop(0, song.tint + 'aa'); g.addColorStop(1, song.tint + '00'); wg.fillStyle = g; wg.beginPath(); wg.arc(x, y, r * 2, 0, 7); wg.fill(); wg.fillStyle = '#fff'; wg.beginPath(); wg.arc(x, y, r, 0, 7); wg.fill(); wg.fillStyle = song.tint; wg.beginPath(); wg.arc(x, y, r - 3, 0, 7); wg.fill();
    $$('#pill .bars b').forEach((b, i) => b.style.transform = `scaleY(${clamp(.2 + hills * (.45 + .55 * Math.abs(Math.sin(phase * (3.1 + i * 1.3) + i * 2))) * (i % 3 ? 1 : .78), .2, 1)})`);
  }
  let near = false; const pillSong = () => { const on = playing || near; $('#pill').classList.toggle('playing', on); $('#pillsong').tabIndex = on ? 0 : -1; }; $('#pillsong').addEventListener('click', () => $('#music').scrollIntoView());

  // ---- the Windows taskbar, plain or in glass. The same proportions and the same wave as the dock.
  const desk = $('#desk'), tb = $('#tb'), apps = [0, 5, 6, 4, 3].map((n, i) => {
    const a = desk.appendChild(document.createElement('div')); a.className = 'app'; a.innerHTML = '<svg viewBox="0 0 48 48">' + ICONS[n][3] + '</svg>';
    const dot = i > 1 ? desk.appendChild(document.createElement('i')) : null; if (dot) dot.className = i === 3 ? 'dot front' : 'dot'; return { a, dot };
  });
  const tune = { high: 60, size: 36, wide: 0 }, bar = { lit: false, moving: true, amount: 0, want: 0, x: 0 }; let real, goal;
  function aim() {
    const W = desk.clientWidth, n = apps.length; bar.moving = true; if (!bar.lit) { goal = { w: W, h: 48, size: 24, pitch: 44, pad: 0, under: 0, r: 0 }; real ??= { ...goal }; return; }
    let size = Math.min(tune.size, tune.high - 14), gap = Math.max(8, size * .3), pad = (tune.high - size) / 2 + 2 - gap / 2; const room = W - 24, need = 2 * pad + n * (size + gap), k = Math.min(1, room / need); size *= k; pad *= k;
    const w = Math.max(need * k, room * .8 * tune.wide / 100); goal = { w, h: tune.high, size, pitch: (w - 2 * pad) / n, pad, under: 12, r: tune.high / 2 }; real ??= { ...goal };
  }
  function stepBar(dt) {
    const e = still ? 1 : 1 - Math.exp(-dt * 9); let left = 0; for (const k in goal) { real[k] += (goal[k] - real[k]) * e; left = Math.max(left, Math.abs(goal[k] - real[k])); }
    bar.amount += (bar.want - bar.amount) * (still ? 1 : 1 - Math.exp(-dt * (bar.want ? 17 : 11)));
    if (left < .05 && Math.abs(bar.want - bar.amount) < .002) { Object.assign(real, goal); bar.amount = bar.want; bar.moving = false; }
    const W = desk.clientWidth, R = REACH * Math.min(real.pitch, real.size * 1.3), near = x => clamp((x - bar.x) / R, -1, 1), rise = x => bar.amount * Math.cos(Math.PI / 2 * near(x)) ** 2, shift = x => { const s = near(x); return bar.amount * MORE * R * (s / 2 + Math.sin(Math.PI * s) / (2 * Math.PI)); };
    const a = (W - real.w) / 2, b = a + real.w, l = Math.max(0, a + shift(a)), r = Math.min(W, b + shift(b)); Object.assign(tb.style, { left: l + 'px', width: r - l + 'px', height: real.h + 'px', bottom: real.under + 'px', borderRadius: real.r + 'px' });
    apps.forEach(({ a, dot }, i) => {
      const c = W / 2 + (i - (apps.length - 1) / 2) * real.pitch, x = c + shift(c), y = real.under + (real.h - real.size) / 2; a.style.transform = 'translate(' + x + 'px, ' + -y + 'px) scale(' + real.size * (1 + MORE * rise(c)) / 120 + ')';
      if (dot) dot.style.transform = 'translate(' + x + 'px, ' + -(real.under + (real.h - real.size) / 4 - 1.5) + 'px)';
    });
  }
  function wear(lit) { bar.lit = lit; tb.classList.toggle('flat', !lit); desk.classList.toggle('lit', lit); $$('[data-look]').forEach(b => b.setAttribute('aria-pressed', (b.dataset.look === 'glass') === lit)); if (!lit) bar.want = 0; aim(); }
  let chosen = false; $$('[data-look]').forEach(b => b.addEventListener('click', () => { chosen = true; wear(b.dataset.look === 'glass'); })); $$('[data-tune]').forEach(e => e.addEventListener('input', () => { chosen = true; tune[e.dataset.tune] = +e.value; wear(true); }));
  if (!touch) {
    desk.addEventListener('pointermove', e => { const d = desk.getBoundingClientRect(), up = d.bottom - e.clientY; bar.x = e.clientX - d.left; bar.want = bar.lit && up < real.under + real.h + 8 && Math.abs(bar.x - d.width / 2) < real.w / 2 + 12 ? 1 : 0; bar.moving = true; });
    desk.addEventListener('pointerleave', () => { bar.want = 0; bar.moving = true; });
  }
  // It starts out plain and turns to glass once you are looking at it.
  new IntersectionObserver((es, o) => es.forEach(e => { if (e.isIntersecting) { o.disconnect(); setTimeout(() => { if (!chosen) wear(true); }, still ? 0 : 1100); } }), { threshold: .8 }).observe(desk); aim(); stepBar(1);

  // ---- quick settings to play with
  const icon2 = n => `<svg><use href="#i-${n}"/></svg>`, sub = $('#sub'), home = $('.home'); const state = { wifi: true, bt: true }, nets = [['Home Wi-Fi', 'Connected', 1], ['Home 5G', 'Saved'], ['Studio Upstairs', 'Protected', 0, 'pw'], ['Coffee Corner', 'Open, not protected']], devs = [['Travel Buds', 'Connected', 1, 'ear'], ['Desk Mouse', 'Connects by itself when it is on', 0, 'mouse'], ['Kitchen Speaker', 'Audio, not paired yet', 0, 'spk', 'pair']];
  const range = e => e.style.setProperty('--v', (e.value - e.min) / (e.max - e.min)); $$('input[type=range]').forEach(e => { range(e); e.addEventListener('input', () => range(e)); }); $('#bright').addEventListener('input', e => { $('#dim').style.opacity = (100 - e.target.value) / 100 * .82; });
  function tiles() { for (const k of ['wifi', 'bt']) { $(`[data-flip=${k}]`).setAttribute('aria-pressed', state[k]); $(`#p${k}`).classList.toggle('off', !state[k]); } $('#wname').textContent = state.wifi ? nets.find(n => n[2])?.[0] || 'Not connected' : 'Off'; $('#bname').textContent = state.bt ? devs.find(n => n[2])?.[0] || 'On' : 'Off'; }
  $$('[data-flip]').forEach(b => b.addEventListener('click', () => { state[b.dataset.flip] = !state[b.dataset.flip]; tiles(); }));
  $$('[data-page]').forEach(b => b.addEventListener('click', () => page(b.dataset.page)));
  function come(e, from) { e.style.setProperty('--from', from); e.classList.remove('in'); void e.offsetWidth; e.classList.add('in'); }
  function page(kind) {
    home.hidden = true; sub.hidden = false; come(sub, '34px'); const wifi = kind === 'wifi', list = wifi ? nets : devs; state[kind] = true; tiles();
    sub.innerHTML = `<header><button aria-label="Back">${icon2('back')}</button>${wifi ? 'Wi-Fi' : 'Bluetooth'}</header>` + list.map((n, i) => `<div class="row ${n[2] ? 'on' : ''}" data-i="${i}"><button>${icon2(wifi ? 'wifi' : n[3])}<span><b>${n[0]}</b><small>${n[1]}</small></span>${n[2] ? icon2('ok') : wifi && n[1] !== 'Open, not protected' ? icon2('lock') : !wifi && n[4] ? icon2('plus') : ''}</button><div class="more-in"><div></div></div></div>`).join('');
    $('header button', sub).addEventListener('click', () => { sub.hidden = true; home.hidden = false; come(home, '-34px'); });
    $$('.row', sub).forEach(r => $('button', r).addEventListener('click', () => {
      const n = list[r.dataset.i], open = r.classList.contains('open'), inside = $('.more-in > div', r), small = $('small', r); $$('.row', sub).forEach(o => o.classList.remove('open')); if (open || n[2] || n[3] === 'mouse') return;
      const join = text => { r.classList.remove('open'); small.textContent = text; setTimeout(() => { const old = list.find(o => o[2]); if (wifi && old) { old[2] = 0; old[1] = 'Saved'; } n[2] = 1; n[1] = 'Connected'; n[4] = 0; page(kind); }, still ? 200 : 1100); };
      if (n[3] === 'pw') { inside.innerHTML = `<form><input type="text" placeholder="Any password will do" aria-label="Made-up password" autocomplete="off"><button class="do">Connect</button></form>`; r.classList.add('open'); const i = $('input', r); setTimeout(() => i.focus({ preventScroll: true }), 60); $('form', r).addEventListener('submit', e => { e.preventDefault(); join('Connecting\u2026'); }); }
      else if (n[4]) { inside.innerHTML = `<div class="say"><span class="code">482 913</span><button class="do">Yes, pair</button></div>`; small.textContent = 'Same code on the speaker?'; r.classList.add('open'); $('.do', r).addEventListener('click', () => join('Pairing\u2026')); }
      else join('Connecting\u2026');
    }));
  }

  // ---- the shape of both bars: pills that float, or hills that grow out of the edge
  const slope = $('#slope'); let own = false; function wearShape(k) {
    body.classList.toggle('hill', k > 0); slope.disabled = !k; if (k) { body.style.setProperty('--slope', k); slope.value = k * 100; range(slope); }
    const near = k ? (k < 1.05 ? '.73' : k < 1.9 ? '1.45' : '2.4') : '0'; $$('[data-shape]').forEach(b => b.setAttribute('aria-pressed', b.dataset.shape === near));
  }
  $$('[data-shape]').forEach(b => b.addEventListener('click', () => { own = true; wearShape(+b.dataset.shape); })); slope.addEventListener('input', () => { own = true; wearShape(slope.value / 100); }); slope.disabled = true;
  // It shows by itself what is meant, once you are looking at it.
  new IntersectionObserver((es, o) => es.forEach(e => { if (e.isIntersecting) { o.disconnect(); setTimeout(() => { if (!own) wearShape(1.45); }, still ? 0 : 900); } }), { threshold: 1 }).observe($('.shapes'));

  // ---- a row of pills. The numbers are made up, and the time is the one of this page.
  const pills = $('#pills'), only = (e, on, off) => new IntersectionObserver(es => es.forEach(x => x.isIntersecting ? on() : off())).observe(e); $('#rowapps').innerHTML = [0, 6, 4, 3].map(n => `<svg viewBox="0 0 48 48">${ICONS[n][3]}</svg>`).join('');
  let load = Array.from({ length: 27 }, (_, i) => .22 + .16 * Math.sin(i * .9) + .12 * Math.sin(i * 2.3)), mem = 64, rest2 = 1494, holds = false, ticking;
  function numbers() {
    load.push(clamp(load[load.length - 1] * .62 + Math.random() * .46, .04, .92)); load.shift(); $('#cpuline').setAttribute('d', 'M' + load.map((v, i) => (i * 2).toFixed(1) + ' ' + (17 - v * 16).toFixed(1)).join(' ')); $('#cpupart').textContent = Math.round(load[26] * 100) + '%';
    mem = clamp(mem + Math.round((Math.random() - .5) * 3), 58, 71); $('#mempart').textContent = mem + '%'; $('#memsize').textContent = (mem * .1594).toFixed(1) + ' GB'; $('#memring').setAttribute('stroke-dasharray', mem + ' 100'); if (!holds && rest2 > 0) rest2--; $('#timeleft').textContent = clock(rest2); $('#timering').setAttribute('stroke-dasharray', (rest2 / 15).toFixed(1) + ' 100');
  }
  only(pills, () => { clearInterval(ticking); ticking = setInterval(numbers, 1000); }, () => clearInterval(ticking)); numbers();
  $$('#which button').forEach(b => b.addEventListener('click', () => { const on = b.getAttribute('aria-pressed') !== 'true'; b.setAttribute('aria-pressed', on); $(`[data-pill=${b.dataset.has}]`).classList.toggle('out', !on); }));
  const see = s => $(s).scrollIntoView({ behavior: still ? 'auto' : 'smooth', block: 'center' }); let copied;
  $$('[data-pill]').forEach(b => b.addEventListener('click', () => {
    const k = b.dataset.pill; if (k === 'time') see('#today'); else if (k === 'timer') { holds = !holds; b.style.opacity = holds ? .6 : ''; }
    else if (k === 'code') { clearTimeout(copied); $('#codeword').textContent = 'Copied'; $('#codeicon').setAttribute('href', '#i-ok'); copied = setTimeout(() => { $('#codeword').textContent = '482 913'; $('#codeicon').setAttribute('href', '#i-copy'); }, 1800); } else see('#carebox');
  }));

  // Your day: things to tick off, and notes that find their place by the time in them.
  const agenda = $('#agenda'), day2 = [['Standup', 555], ['Design review', 990], ['Dinner with Ola', 1155]]; let hour = 0; const said = m => `${Math.floor(m / 60)}:${String(m % 60).padStart(2, '0')}`;
  function days(fresh) {
    agenda.replaceChildren(...day2.slice().sort((a, b) => (a[1] ?? -1) - (b[1] ?? -1)).map(n => {
      const d = document.createElement('div'), s = document.createElement('span'), x = document.createElement('button'); if (n[1] != null) { const t = document.createElement('b'); t.textContent = said(n[1]); d.append(t); d.classList.toggle('past', n[1] < hour); }
      s.textContent = n[0]; x.textContent = '\u00d7'; x.setAttribute('aria-label', 'Remove ' + n[0]); x.addEventListener('click', () => { day2.splice(day2.indexOf(n), 1); days(); }); d.append(s, x); if (n === fresh) d.classList.add('new'); return d;
    }));
  }
  const week = $('#week'), nowDay = new Date(); for (let i = 0; i < 7; i++) { const d = new Date(nowDay); d.setDate(d.getDate() - d.getDay() + i); const s = week.appendChild(document.createElement('span')); if (i === nowDay.getDay()) s.className = 'now'; s.innerHTML = `<small>${d.toLocaleDateString('en', { weekday: 'short' })}</small>${d.getDate()}`; }
  $$('#todo button').forEach(b => b.addEventListener('click', () => b.setAttribute('aria-pressed', b.getAttribute('aria-pressed') !== 'true')));
  $('#jot').addEventListener('submit', e => {
    e.preventDefault(); const i = $('#jot input'), text = i.value.trim(); if (!text) { i.focus({ preventScroll: true }); return; } const m = text.match(/(^|[^\d:])([01]?\d|2[0-3]):([0-5]\d)(?![\d:])/), words = m ? (text.slice(0, m.index).replace(/\s+at\s*$/i, ' ') + m[1] + text.slice(m.index + m[0].length)).replace(/\s+/g, ' ').replace(/^at\s+|\s+at$/i, '').trim() : text;
    const n = [words || text, m ? +m[2] * 60 + +m[3] : null]; day2.push(n); if (day2.length > 6) day2.shift(); i.value = ''; days(n);
  });
  function hours() { const t = $('#clock').textContent, [h, m] = t.split(':').map(Number); $('#rowclock').textContent = $('#bigclock').textContent = t; $('#hello').textContent = h < 12 ? 'Good morning' : h < 17 ? 'Good afternoon' : 'Good evening'; const was = hour; hour = h * 60 + m; if (day2.some(n => n[1] != null && n[1] < hour !== n[1] < was)) days(); }
  new MutationObserver(hours).observe($('#clock'), { childList: true, characterData: true, subtree: true }); days(); hours();

  // ---- the same window over something dark and over something light
  $$('[data-wall]').forEach(b => b.addEventListener('click', () => { $('#walls').classList.toggle('light', b.dataset.wall === 'light'); $$('[data-wall]').forEach(o => o.setAttribute('aria-pressed', o === b)); }));

  // ---- PC care: what is chosen goes, and all but the caches can come back
  const heaps = $$('#heaps button'), carefoot = $('#carefoot'), tidy = $('#cleanup'); let score = 74, cleaned = false; const sum = l => l.reduce((a, b) => a + +b.dataset.gb, 0), gb = v => v.toFixed(1) + ' GB', marked = () => heaps.filter(b => b.getAttribute('aria-pressed') === 'true'), cache = b => 'cache' in b.dataset;
  function rate(to) { const from = score, t0 = performance.now(); score = to; $('#scorering').setAttribute('stroke-dasharray', to + ' 100'); $('#verdict').textContent = to >= 90 ? 'In great shape' : to >= 75 ? 'In good shape' : 'Could do with some care'; if (still) { $('#score').textContent = to; return; } (function go(n) { const t = clamp((n - t0) / 900, 0, 1); $('#score').textContent = Math.round(from + (to - from) * (1 - (1 - t) ** 3)); if (t < 1) requestAnimationFrame(go); })(t0); }
  function weigh() { const v = sum(marked()); $('#why').textContent = v ? gb(v) + ' can be cleaned up' : 'Nothing is chosen'; tidy.disabled = !v; }
  heaps.forEach(b => b.addEventListener('click', () => { b.setAttribute('aria-pressed', b.getAttribute('aria-pressed') !== 'true'); weigh(); }));
  tidy.addEventListener('click', () => {
    const l = marked(), kept = sum(l.filter(b => !cache(b)));
    if (cleaned) { cleaned = false; heaps.forEach(b => b.disabled = false); tidy.textContent = 'Clean up'; carefoot.textContent = kept ? 'Everything that was kept is back' : 'Nothing is touched before you say so'; rate(74); weigh(); return; }
    cleaned = true; heaps.forEach(b => b.disabled = true); $('#why').textContent = gb(sum(l)) + ' are free again'; carefoot.textContent = kept ? gb(kept) + ' are kept for 30 days' : 'Programs make caches again'; tidy.textContent = kept ? 'Put it back' : 'Once more'; rate(Math.round(74 + sum(l) / 6.7 * 21));
  });

  // ---- Android phone remote to try
  const phtell = $('#phtell'), phcarry = $('#phcarry'), phring = $('#phring'), phstat = $('#phstat'), phdot = $('#phdot'), phhint = $('#phhint'), phlock = $('#phlock'), phstrip = $('#phstrip'), phsurface = $('#phsurface'), phcur = $('#phcur'), phrip = $('#phrip'), phscur = $('#phscur');
  let phLink = 'wifi', phLocked = false, phView = 'pad', phKeys = false, phTellT, phCarryT, phCarryEndT, phMods = [];
  function phSay(text) { clearTimeout(phTellT); phtell.textContent = text; phtell.hidden = true; void phtell.offsetWidth; phtell.hidden = false; phTellT = setTimeout(() => phtell.hidden = true, 2100); }
  function phStatus() {
    phdot.classList.toggle('warn', phLocked); phlock.setAttribute('aria-pressed', phLocked); phlock.setAttribute('aria-label', phLocked ? 'Unlock the PC' : 'Lock the PC');
    phstat.textContent = phLocked ? 'Locked' : phLink === 'bt' ? 'Bluetooth' : 'Connected';
    phhint.textContent = phLocked ? 'Unlock the PC there first. Files and music still work.' : 'Tap to click, two fingers to scroll';
  }
  function phShow(view) {
    phView = view; for (const k of ['pad', 'screen', 'settings']) $('#v-' + k).hidden = k !== view;
    $('[data-pdock=screen]').setAttribute('aria-pressed', view === 'screen'); $('[data-pdock=settings]').setAttribute('aria-pressed', view === 'settings');
  }
  $$('[data-link]').forEach(b => b.addEventListener('click', () => { phLink = b.dataset.link; $$('[data-link]').forEach(o => o.setAttribute('aria-pressed', o === b)); if (phLink === 'bt' && phView === 'screen') { phShow('pad'); phSay('The screen needs a Wi-Fi that both are in'); } phStatus(); }));
  phlock.addEventListener('click', () => { phLocked = !phLocked; phStatus(); phSay(phLocked ? 'Locked Home PC' : 'Unlocked Home PC'); });
  $('#phmore').addEventListener('click', () => phSay(phLink === 'bt' ? 'Screens need Wi-Fi' : 'Showing this phone on Home PC'));
  $$('[data-pview]').forEach(b => b.addEventListener('click', () => phShow(b.dataset.pview)));
  $$('[data-pm]').forEach(b => b.addEventListener('click', () => { const m = b.dataset.pm; if (m === 'play') toggle(); else { pick(at + (m === 'next' ? 1 : -1)); if (!playing) toggle(true); } }));
  const phVolUI = () => { const v = $('#loud').value; $('#phvol').value = phMuted ? 0 : v; range($('#phvol')); $('#phmute').setAttribute('aria-pressed', phMuted); $('#phvolicon').setAttribute('href', phMuted ? '#i-mute' : '#i-vol'); $('#phmute').setAttribute('aria-label', phMuted ? 'Unmute' : 'Mute'); };
  $('#phvol').addEventListener('input', e => { phMuted = false; $('#loud').value = e.target.value; range($('#loud')); phVolUI(); loud(); });
  $('#phmute').addEventListener('click', () => { phMuted = !phMuted; phVolUI(); loud(); });
  $$('[data-pdock]').forEach(b => b.addEventListener('click', () => {
    const k = b.dataset.pdock;
    if (k === 'keys') { phKeys = !phKeys; phstrip.hidden = !phKeys; b.setAttribute('aria-pressed', phKeys); }
    else if (k === 'screen') { if (phLink === 'bt') { phSay('The screen needs a Wi-Fi that both are in'); return; } phShow(phView === 'screen' ? 'pad' : 'screen'); }
    else if (k === 'settings') phShow(phView === 'settings' ? 'pad' : 'settings');
    else if (k === 'copy') phSay('Copied on the PC');
    else if (k === 'send') {
      clearInterval(phCarryT); clearTimeout(phCarryEndT); phtell.hidden = true; phcarry.hidden = false; let pct = 10; $('#phcarrytext').textContent = 'Sending photo.jpg'; phring.setAttribute('stroke-dasharray', pct + ' 100');
      phCarryT = setInterval(() => { pct += 22; phring.setAttribute('stroke-dasharray', Math.min(100, pct) + ' 100'); if (pct >= 100) { clearInterval(phCarryT); phCarryEndT = setTimeout(() => { phcarry.hidden = true; phSay('Sent: photo.jpg'); }, 220); } }, 160);
    }
  }));
  function moveDot(el, dot, e) { const r = el.getBoundingClientRect(); dot.style.left = clamp(e.clientX - r.left, 8, r.width - 8) + 'px'; dot.style.top = clamp(e.clientY - r.top, 8, r.height - 8) + 'px'; dot.classList.add('on'); }
  phsurface.addEventListener('pointermove', e => { if (!phLocked) moveDot(phsurface, phcur, e); });
  phsurface.addEventListener('pointerleave', () => phcur.classList.remove('on'));
  phsurface.addEventListener('pointerdown', e => { if (phLocked) { phSay('Unlock the PC there first'); return; } moveDot(phsurface, phcur, e); phrip.style.left = phcur.style.left; phrip.style.top = phcur.style.top; phrip.classList.remove('pop'); void phrip.offsetWidth; phrip.classList.add('pop'); });
  $$('[data-click]').forEach(b => b.addEventListener('click', () => phSay(phLocked ? 'Unlock the PC there first' : b.dataset.click + ' click')));
  $('#phscreen').addEventListener('pointermove', e => { if (!phLocked) moveDot($('#phscreen'), phscur, e); });
  $('#phscreen').addEventListener('click', e => { if (e.target.closest('button')) return; if (phLocked) { phSay('Unlock the PC there first'); return; } moveDot($('#phscreen'), phscur, e); phSay('Clicked on Home PC'); });
  $$('[data-mod]').forEach(b => b.addEventListener('click', () => { const m = b.dataset.mod, i = phMods.indexOf(m); if (i < 0) phMods.push(m); else phMods.splice(i, 1); b.setAttribute('aria-pressed', i < 0); }));
  $$('[data-key]').forEach(b => b.addEventListener('click', () => { const combo = [...phMods, b.dataset.key].join('+'); phMods = []; $$('[data-mod]').forEach(o => o.setAttribute('aria-pressed', 'false')); phSay('Sent ' + combo); }));
  $$('[data-hpage]').forEach(b => b.addEventListener('click', () => { const p = b.dataset.hpage; $$('[data-hpage]').forEach(o => o.setAttribute('aria-pressed', o === b)); $('#hrows-pc').hidden = p !== 'pc'; $('#hrows-pill').hidden = p !== 'pill'; }));
  $$('[data-htog]').forEach(b => b.addEventListener('click', () => { const on = b.getAttribute('aria-pressed') !== 'true'; b.setAttribute('aria-pressed', on); if (b.dataset.htog === 'dnd') hush(on, ''); phSay((b.querySelector('b').textContent) + (on ? ' on' : ' off')); }));

  // ---- notifications to try, and an hour of quiet
  const NEWS = [['Messages', 'Maya', 'Are we still on for lunch?', 'Yes please', 'Later'], ['Bank', 'Your code', '482 913 is your code. It is valid for 5 minutes.', 'Copy 482 913', 'Dismiss'], ['Calendar', 'Design review', 'Starts in 10 minutes', 'Snooze', 'Dismiss'], ['Phone', 'Sam is calling', 'Mobile', 'Answer', 'Decline']]; const notes = $('#notes'), toast = $('#toast'); let told = 0, leave, quiet = false, bell;
  const card2 = n => `<div class="note"><i>${n[0][0]}</i><div><small>${n[0]}</small><b>${n[1]}</b><span>${n[2]}</span></div></div>`, keep = n => { notes.insertAdjacentHTML('afterbegin', card2(n)); while (notes.children.length > 3) notes.lastElementChild.remove(); };
  keep(['Store', '3 apps were updated', 'Yesterday']); keep(['Photos', 'Your memories are ready', 'Take a look back at last weekend.']);
  function ding() { try { bell ??= new (window.AudioContext || window.webkitAudioContext)(); bell.resume(); for (const [at, f] of [[0, 880], [.13, 1318.5]]) { const o = bell.createOscillator(), g = bell.createGain(), t = bell.currentTime + at; o.frequency.value = f; g.gain.setValueAtTime(0, t); g.gain.linearRampToValueAtTime(.16, t + .006); g.gain.exponentialRampToValueAtTime(.0005, t + .9); o.connect(g); g.connect(bell.destination); o.start(t); o.stop(t + 1); } } catch { } }
  function gone() { clearTimeout(leave); toast.classList.remove('on'); }
  $('#send').addEventListener('click', () => { const n = NEWS[told++ % NEWS.length]; if (quiet) { keep(n); return; } toast.innerHTML = card2(n) + `<div class="acts"><button>${n[3]}</button><button>${n[4]}</button></div>`; $$('button', toast).forEach(b => b.addEventListener('click', gone)); void toast.offsetWidth; toast.classList.add('on'); ding(); clearTimeout(leave); leave = setTimeout(() => { gone(); keep(n); }, 6000); });
  toast.addEventListener('pointerenter', () => clearTimeout(leave)); toast.addEventListener('pointerleave', () => { leave = setTimeout(gone, 1200); });
  function hush(on, words) { quiet = on; $('#moon').setAttribute('aria-pressed', on); $('#pbell').setAttribute('href', on ? '#i-moon' : '#i-bell'); $('#chips').hidden = true; $('#left').hidden = !on; $('#left').textContent = 'Do not disturb is on' + words; const dt = $('[data-htog=dnd]'); if (dt) dt.setAttribute('aria-pressed', on); if (on) gone(); }
  $('#moon').addEventListener('click', () => { if (quiet) hush(false, ''); else $('#chips').hidden = !$('#chips').hidden; });
  $$('[data-min]').forEach(b => b.addEventListener('click', () => { const m = +b.dataset.min; hush(true, m > 0 ? `, ${m < 60 ? m + ' min' : m / 60 + ' h'} left` : m < 0 ? ', until 8:00' : ''); }));

  // ---- pictures that stand up as you reach them, and things that rise
  const tilts = $$('.tilt img').map(e => ({ e, soft: !!e.closest('.shot') })); function stand() { if (still) return; for (const { e, soft } of tilts) { const r = e.parentElement.getBoundingClientRect(), t = clamp((innerHeight - r.top) / (innerHeight * .78), 0, 1), k = 1 - (1 - (1 - t) ** 3); e.style.transform = k < .001 ? 'none' : `perspective(1600px) rotateX(${(soft ? 14 : 34) * k}deg) scale(${1 - .1 * k})`; } }
  const seen = new IntersectionObserver(es => es.forEach(e => { if (e.isIntersecting) { e.target.classList.add('on'); seen.unobserve(e.target); if (e.target.classList.contains('bars2')) count(e.target); } }), { threshold: .22 }); $$('.words > *, section > h2, section > .lead, .desk, .tune, .how, .pills, .picks, .under, .traits li, .steps li, .faq details, .final .cta, .panel, .card, .handset').forEach(e => { if (e.closest('.hero')) return; e.classList.add('rise'); const k = [...e.parentElement.children].indexOf(e); e.style.setProperty('--d', Math.min(k, 4) * .08 + 's'); seen.observe(e); });

  // ---- memory, with the numbers that were really measured (see the note on the page)
  function versus(el, unit, us, them, label) { el.innerHTML = [['us', ...us], ['them', ...them]].map(([c, v, t]) => `<div class="${c}"><b><em style="font-style:normal" data-to="${v}">${still ? v : 0}</em><small>${unit}</small></b><span>${t}</span><i style="--w:${v / Math.max(us[0], them[0]) * 100}"></i></div>`).join(''); el.setAttribute('aria-label', label); seen.observe(el); }
  const MEM = window.PILLDOCK_MEMORY || { us: 0, them: 0 }; if (MEM.them) { versus($('#mem'), 'MB', [MEM.us, 'PillDock at rest, its helper included'], [MEM.them, 'The Windows parts it stands in for'], `PillDock uses ${MEM.us} MB at rest, the Windows parts it stands in for ${MEM.them} MB`); $('[data-method]').textContent = MEM.how; }
  versus($('#speed'), 'ms', [57, 'Until the dock can be seen, in PillDock 1.11'], [244, 'The same in PillDock 1.10'], 'The dock can be seen after 57 milliseconds in PillDock 1.11 and after 244 in PillDock 1.10');
  function count(box) { if (still) return; $$('[data-to]', box).forEach(e => { const to = +e.dataset.to, t0 = performance.now(); (function go(n) { const t = clamp((n - t0) / 1500, 0, 1); e.textContent = Math.round(to * (1 - (1 - t) ** 4)); if (t < 1) requestAnimationFrame(go); })(t0); }); }

  // ---- one beat for everything
  let dirty = true; addEventListener('scroll', () => dirty = true, { passive: true }); addEventListener('resize', () => { measure(); lay(); aim(); dirty = true; }); addEventListener('load', () => { measure(); dirty = true; }); addEventListener('pointermove', e => { mx = e.clientX / innerWidth; my = e.clientY / innerHeight; }, { passive: true });
  function here() { let cur = stops[0]; for (const s of stops) if (scrollY + innerHeight * .5 >= s.top) cur = s; for (const i of items) if (!i.bar) i.e.classList.toggle('here', i.to === '#' + (cur.e.dataset.nav || cur.e.id)); const n = cur.e.id === 'music'; if (n !== near) { near = n; pillSong(); } }
  function beat(now) {
    const dt = Math.min(.05, (now - last) / 1000); last = now; if (document.hidden) { requestAnimationFrame(beat); return; }
    if (dirty) { dirty = false; if (!stops[0].y || Math.abs(document.documentElement.scrollHeight - beat.h) > 2) { measure(); beat.h = document.documentElement.scrollHeight; } setTime(); here(); stand(); }
    if (Math.abs(want - amount) > .001) { amount += (want - amount) * (1 - Math.exp(-dt * (want ? 17 : 11))); if (Math.abs(want - amount) <= .001) amount = want; place(); }
    if (bar.moving) stepBar(dt);
    if (playing) { compose(); pos += dt; if (pos >= song.len) pick(at + 1); const s = $('#seek'); if (document.activeElement !== s || !s.matches(':active')) s.value = pos / song.len * 1000; }
    if (playing || hills > 0 || near) { if (!playing && hills < .004) hills = 0; line(dt); const c = clock(pos); if ($('#now').textContent !== c) $('#now').textContent = c; }
    draw(now); requestAnimationFrame(beat);
  }
  pick(0); tiles(); lay(); measure(); setTime(); requestAnimationFrame(n => { last = n; beat(n); }); setTimeout(() => body.classList.add('ready'), 80);
})();

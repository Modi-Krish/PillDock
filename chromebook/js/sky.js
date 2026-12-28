// The background: a sky that goes with the time of day, or the user's own picture. It is drawn once a minute and stands still in between, so it costs no battery.
import { settings, picture, onChange } from './store.js';
import { $, clamp, everyMinute } from './parts.js';

const hex = h => [1, 3, 5].map(i => parseInt(h.substr(i, 2), 16) / 255), mix = (a, b, t) => a + (b - a) * t;
// Minute of the day, then three colours for the sky (top, middle, horizon) and three for the ribbons.
const DAY = [
  [0, '#05070f', '#0b1a30', '#123a44', '#174b96', '#1aa585', '#8ff0c9'], [300, '#080c22', '#1d2150', '#5a3a66', '#3646b8', '#a43c86', '#ff8a66'], [390, '#171a45', '#8a3f6e', '#ffab73', '#5b4fd0', '#ff7d6b', '#ffc98a'],
  [540, '#5ea9ee', '#a9d4f7', '#ffe3c4', '#3f8df0', '#ffffff', '#ffc2a3'], [750, '#4a9df2', '#9bd0fb', '#e9f6ff', '#2f7fe6', '#ffffff', '#8fe3d2'], [960, '#4b86cf', '#d8b79f', '#ffc07a', '#3a6fc4', '#ffd9a0', '#ff8f66'],
  [1080, '#232a5e', '#b0486a', '#ff8a4c', '#5a3f9e', '#ff6f52', '#ffc36b'], [1180, '#12163c', '#4b2a66', '#b84a63', '#3646b8', '#a43c86', '#ff8a66'], [1290, '#080c22', '#11244a', '#1c4a66', '#1f5fae', '#18a08a', '#5ad1c0'], [1440, '#05070f', '#0b1a30', '#123a44', '#174b96', '#1aa585', '#8ff0c9'],
].map(d => [d[0], ...d.slice(1).map(hex)]);
function colours(m) { let i = 0; while (i < DAY.length - 2 && m > DAY[i + 1][0]) i++; const a = DAY[i], b = DAY[i + 1], t = clamp((m - a[0]) / (b[0] - a[0]), 0, 1); return a.slice(1).map((c, k) => c.map((v, j) => mix(v, b[k + 1][j], t))); }

const VERTEX = 'attribute vec2 p;void main(){gl_Position=vec4(p,0.,1.);}', FRAGMENT = `precision highp float;uniform vec2 r;uniform float t,day;uniform vec3 c0,c1,c2,a0,a1,a2;
float h(float n){return fract(sin(n*127.1)*43758.5453);}
void main(){vec2 p=gl_FragCoord.xy/r;float x=p.x*r.x/r.y;vec3 c=mix(c2,c1,smoothstep(0.,.52,p.y));c=mix(c,c0,smoothstep(.4,1.,p.y));
for(int i=0;i<8;i++){float f=float(i),s=h(f+1.);float y=.08+.115*f+.15*sin(x*(.62+s*.4)+t*(.045+.035*s)+f*.62)+.045*sin(x*1.9-t*.08+f*1.9);
float slope=.15*(.62+s*.4)*cos(x*(.62+s*.4)+t*(.045+.035*s)+f*.62)+.0855*cos(x*1.9-t*.08+f*1.9);
float w=(.03+.062*(.5+.5*sin(x*.8+f*2.3+t*.06)))*sqrt(1.+slope*slope);float d=(p.y-y)/w;
float inside=smoothstep(1.,.93,abs(d));float fold=.5+.5*d;vec3 k=mix(a0,a1,h(f*3.7));k=mix(k,a2,.5+.5*sin(x*1.05+f*1.31+t*.04));
float gleam=exp(-pow((d-.52-.2*slope)*4.2,2.));k=k*(mix(.42,.8,day)+mix(.62,.26,day)*fold)+gleam*mix(.42,.3,day)*(k*.6+.4);
float shade=smoothstep(-2.3,-.9,d)*(1.-smoothstep(-.9,-.6,d));c*=1.-shade*mix(.16,.05,day)*.8;c=mix(c,k,inside*(.5+.34*s)*.8);}
c+=(h(dot(gl_FragCoord.xy,vec2(.129,.782)))-.5)/140.;gl_FragColor=vec4(c,1.);}`;

let gl, spots, bright = null, own = false;
function prepare(canvas) {
  gl = canvas.getContext('webgl', { antialias: false, alpha: false, powerPreference: 'low-power', preserveDrawingBuffer: true }); if (!gl) return;
  const p = gl.createProgram(); for (const [kind, code] of [[gl.VERTEX_SHADER, VERTEX], [gl.FRAGMENT_SHADER, FRAGMENT]]) { const s = gl.createShader(kind); gl.shaderSource(s, code); gl.compileShader(s); gl.attachShader(p, s); }
  gl.bindAttribLocation(p, 0, 'p'); gl.linkProgram(p); if (!gl.getProgramParameter(p, gl.LINK_STATUS)) { gl = null; return; }
  gl.useProgram(p); gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer()); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), gl.STATIC_DRAW); gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 2, gl.FLOAT, false, 0, 0);
  spots = Object.fromEntries(['r', 't', 'day', 'c0', 'c1', 'c2', 'a0', 'a1', 'a2'].map(n => [n, gl.getUniformLocation(p, n)]));
}
function draw(canvas) {
  const now = new Date(), m = now.getHours() * 60 + now.getMinutes(), c = colours(m), daylight = clamp((m - 440) / 90, 0, 1) * clamp((1010 - m) / 60, 0, 1), k = Math.min(devicePixelRatio || 1, 1.5) * .8;
  const css = c.slice(0, 3).map(v => `rgb(${v.map(x => Math.round(x * 255))})`); document.documentElement.style.background = `linear-gradient(${css})`; if (!own) tone(m > 480 && m < 985);
  if (!gl || own) return; canvas.width = Math.round(innerWidth * k); canvas.height = Math.round(innerHeight * k); gl.viewport(0, 0, canvas.width, canvas.height);
  gl.uniform2f(spots.r, canvas.width, canvas.height); gl.uniform1f(spots.t, 40 + m * 2.2); gl.uniform1f(spots.day, daylight); ['c0', 'c1', 'c2', 'a0', 'a1', 'a2'].forEach((n, i) => gl.uniform3fv(spots[n], c[i])); gl.drawArrays(gl.TRIANGLES, 0, 3);
}
function tone(light) { bright = light; const l = settings.theme === 'auto' ? bright : settings.theme === 'light'; document.body.classList.toggle('light', l); document.body.classList.toggle('dark', !l); }

export async function begin() {
  const canvas = $('#sky'); prepare(canvas);
  canvas.addEventListener('webglcontextlost', e => e.preventDefault()); canvas.addEventListener('webglcontextrestored', () => { prepare(canvas); draw(canvas); });
  async function choose() {
    const mine = settings.sky === 'own' ? await picture.get() : null; own = !!mine; canvas.hidden = own; document.body.style.background = own ? `center / cover no-repeat url(${mine.data})` : ''; if (own) tone(mine.light); draw(canvas);
  }
  await choose(); everyMinute(() => draw(canvas)); addEventListener('resize', () => draw(canvas)); onChange(keys => { if (keys.includes('sky')) choose(); if (keys.includes('theme')) tone(bright); });
}

// Makes a chosen picture as large as the screen needs and no larger, and notes whether it is a light one.
export async function keep(file) {
  const b = await createImageBitmap(file), k = Math.min(1, Math.max(screen.width * devicePixelRatio / b.width, screen.height * devicePixelRatio / b.height)), c = document.createElement('canvas'); c.width = Math.round(b.width * k); c.height = Math.round(b.height * k);
  const g = c.getContext('2d'); g.imageSmoothingQuality = 'high'; g.drawImage(b, 0, 0, c.width, c.height); const s = document.createElement('canvas'); s.width = s.height = 16; const h = s.getContext('2d'); h.drawImage(c, 0, 0, 16, 16);
  const d = h.getImageData(0, 0, 16, 16).data; let sum = 0; for (let i = 0; i < d.length; i += 4) sum += .3 * d[i] + .59 * d[i + 1] + .11 * d[i + 2]; let q = .86, data; do { data = c.toDataURL('image/jpeg', q); q -= .14; } while (data.length > 6e6 && q > .3);
  await picture.set({ data, light: sum / 256 > 150 });
}

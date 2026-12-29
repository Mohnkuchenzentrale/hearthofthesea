// Gegenstück zu godot/Host.cs: Bild, Schrift, Ton, Eingabe und Speicher im Browser.
// Das Spiel rechnet in 1280 x 720 Punkten, wie groß das Bild wirklich ist, weiß nur diese Datei.
const WIDE = 1280, HIGH = 720;
const canvas = document.getElementById('spiel');
const gl = canvas.getContext('webgl2', { alpha: false, antialias: false, depth: false, stencil: false, powerPreference: 'high-performance', desynchronized: false });
const query = new URLSearchParams(location.search);
let heap = () => new Uint8Array(0), exports = null;
export const ready = !!gl;
export function bind(runtime, game) { heap = () => runtime.localHeapViewU8(); exports = game; }

// ---- Programme -----------------------------------------------------------------------------

const VERTEX = `#version 300 es
precision highp float;
layout(location = 0) in vec2 a_pos; layout(location = 1) in vec4 a_color; layout(location = 2) in vec2 a_uv;
uniform vec4 u_place; uniform float TIME;
out vec4 v_color; out vec2 v_uv;
#define COLOR a_color
//VARY
void main() {
  v_color = a_color; v_uv = a_uv;
  //VERTEX
  vec2 p = a_pos * u_place.zw + u_place.xy;
  gl_Position = vec4(p.x / ${WIDE / 2}.0 - 1.0, 1.0 - p.y / ${HIGH / 2}.0, 0.0, 1.0);
}`;
const FRAGMENT = `#version 300 es
precision highp float; precision highp int;
in vec4 v_color; in vec2 v_uv;
uniform sampler2D TEXTURE; uniform float TIME;
out vec4 o_color;
#define UV v_uv
//HEAD
void main() {
  vec4 COLOR = v_color * textureLod(TEXTURE, v_uv, 0.0);
  //BODY
  o_color = COLOR;
}`;
const PLAIN = { head: '', vertex: '', vary: '', body: '', defaults: [] };

/** Godots Shadersprache ist fast GLSL. Hier wird nur umsortiert. */
function translate(code) {
  code = code.replace(/shader_type\s+canvas_item;/, '').replace(/(uniform[^;:=]*?)\s*:\s*[^;]*;/g, '$1;');
  const defaults = [...code.matchAll(/uniform\s+(\w+)\s+(\w+)\s*=\s*([^;]+);/g)].map(m => [m[2], m[1], m[3]]);
  code = code.replace(/(uniform\s+\w+\s+\w+)\s*=\s*[^;]+;/g, '$1;');
  const cut = name => {
    const at = code.search(new RegExp(`void\\s+${name}\\s*\\(\\)\\s*\\{`));
    if (at < 0) return '';
    let i = code.indexOf('{', at), from = i + 1;
    for (let deep = 0; ; i++) { if (code[i] === '{') deep++; else if (code[i] === '}' && --deep === 0) break; }
    const body = code.slice(from, i);
    code = code.slice(0, at) + code.slice(i + 1);
    return body;
  };
  const vertex = cut('vertex'), body = cut('fragment');
  const varying = [...code.matchAll(/varying\s+([^;]+);/g)].map(m => m[1]);
  return { head: code.replace(/varying\s+/g, 'in '), vary: varying.map(v => `out ${v};`).join('\n'), vertex, body, defaults };
}

function link(part) {
  const make = (kind, code) => { const s = gl.createShader(kind); gl.shaderSource(s, code); gl.compileShader(s); return s; };
  const v = make(gl.VERTEX_SHADER, VERTEX.replace('//VARY', part.vary).replace('//VERTEX', part.vertex));
  const f = make(gl.FRAGMENT_SHADER, FRAGMENT.replace('//HEAD', () => part.head).replace('//BODY', () => part.body));
  const p = gl.createProgram();
  gl.attachShader(p, v); gl.attachShader(p, f); gl.linkProgram(p);
  const at = new Map(), where = name => { if (!at.has(name)) at.set(name, gl.getUniformLocation(p, name)); return at.get(name); };
  // Übersetzt wird nebenher. Erst wer das Programm benutzt, wartet darauf.
  let done = false;
  const use = () => {
    gl.useProgram(p);
    if (done) return;
    done = true;
    if (!gl.getProgramParameter(p, gl.LINK_STATUS)) throw new Error('Shader: ' + (gl.getShaderInfoLog(v) || '') + (gl.getShaderInfoLog(f) || '') + gl.getProgramInfoLog(p));
    for (const [name, type, value] of part.defaults) if (type === 'float') gl.uniform1f(where(name), parseFloat(value));
  };
  return { p, where, use, textures: new Map() };
}

const programs = new Map();
export function program(id, code) {
  programs.set(id, link(translate(code)));
}

export function uniform(id, name, kind, at, count) {
  const p = programs.get(id), v = new Float32Array(heap().buffer, at, kind > 0 && kind < 5 ? kind * count : 1);
  if (kind === 5) { p.textures.set(name, v[0]); return; }
  p.use();
  const to = p.where(name);
  if (kind === 0) gl.uniform1i(to, v[0]); else if (kind === 1) gl.uniform1f(to, v[0]); else if (kind === 2) gl.uniform2fv(to, v); else if (kind === 3) gl.uniform3fv(to, v); else gl.uniform4fv(to, v);
}

// ---- Bilder --------------------------------------------------------------------------------

const textures = new Map();
function makeTexture(filter) {
  const t = gl.createTexture();
  gl.bindTexture(gl.TEXTURE_2D, t);
  for (const [k, v] of [[gl.TEXTURE_MIN_FILTER, filter], [gl.TEXTURE_MAG_FILTER, filter], [gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE], [gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE]]) gl.texParameteri(gl.TEXTURE_2D, k, v);
  return t;
}
export function texture(id, wide, high, numbers, at) {
  let t = textures.get(id);
  gl.activeTexture(gl.TEXTURE0);
  if (t) gl.bindTexture(gl.TEXTURE_2D, t.t); else textures.set(id, t = { t: makeTexture(numbers ? gl.NEAREST : gl.LINEAR) });
  const data = numbers ? new Float32Array(heap().buffer, at, wide * high * 4) : new Uint8Array(heap().buffer, at, wide * high * 4);
  if (t.wide === wide && t.high === high) gl.texSubImage2D(gl.TEXTURE_2D, 0, 0, 0, wide, high, gl.RGBA, numbers ? gl.FLOAT : gl.UNSIGNED_BYTE, data);
  else gl.texImage2D(gl.TEXTURE_2D, 0, numbers ? gl.RGBA32F : gl.RGBA8, wide, high, 0, gl.RGBA, numbers ? gl.FLOAT : gl.UNSIGNED_BYTE, data);
  (t.wide = wide, t.high = high);
}

// ---- Schrift -------------------------------------------------------------------------------
// Jedes Wort wird einmal in ein großes Bild geschrieben und danach nur noch von dort kopiert.

const INK = 2048, pen = document.createElement('canvas').getContext('2d', { willReadFrequently: true });
const face = size => `600 ${size}px Schrift, "Open Sans", sans-serif`;
let ink, words = new Map(), lines = new Map(), shelf = { x: 0, y: 0, high: 0 }, inkFull = false;
function freshInk() {
  if (!ink) ink = makeTexture(gl.LINEAR); else gl.bindTexture(gl.TEXTURE_2D, ink);
  gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA8, INK, INK, 0, gl.RGBA, gl.UNSIGNED_BYTE, null);
  words.clear(); lines.clear(); shelf = { x: 0, y: 0, high: 0 }; inkFull = false;
}
export function measure(s, size) { pen.font = face(size); return pen.measureText(s).width; }

function word(s, size) {
  const key = size + '|' + s;
  let w = words.get(key);
  if (w) return w;
  pen.font = face(size);
  const up = Math.ceil(size * 1.1) + 2, wide = Math.ceil(pen.measureText(s).width) + 6, high = up + Math.ceil(size * 0.35) + 2;
  if (shelf.x + wide > INK) shelf = { x: 0, y: shelf.y + shelf.high, high: 0 };
  if (shelf.y + high > INK) { inkFull = true; return null; }
  pen.canvas.width = Math.max(pen.canvas.width, wide); pen.canvas.height = Math.max(pen.canvas.height, high);
  pen.clearRect(0, 0, pen.canvas.width, pen.canvas.height);
  pen.font = face(size); pen.fillStyle = '#fff'; pen.textBaseline = 'alphabetic';
  pen.fillText(s, 3, up);
  const data = pen.getImageData(0, 0, wide, high);
  // Nur die Deckkraft zählt, sonst entstehen graue Ränder.
  for (let i = 0; i < data.data.length; i += 4) data.data[i] = data.data[i + 1] = data.data[i + 2] = 255;
  gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, ink);
  gl.texSubImage2D(gl.TEXTURE_2D, 0, shelf.x, shelf.y, gl.RGBA, gl.UNSIGNED_BYTE, data);
  words.set(key, w = { x: shelf.x, y: shelf.y, wide, high, up });
  shelf.x += wide; shelf.high = Math.max(shelf.high, high);
  return w;
}

function line(s, size) {
  const key = size + '|' + s;
  let l = lines.get(key);
  if (l) return l;
  if (lines.size > 3000) lines.clear();
  l = [];
  pen.font = face(size);
  for (let at = 0; at < s.length;) {
    if (s[at] === ' ') { at++; continue; }
    let end = s.indexOf(' ', at); if (end < 0) end = s.length;
    pen.font = face(size);
    const x = pen.measureText(s.slice(0, at)).width, w = word(s.slice(at, end), size);
    if (!w) return l;
    l.push({ x, w });
    at = end;
  }
  lines.set(key, l);
  return l;
}

let letters = new Float32Array(8 * 4 * 2000), textBuffer, textIndex, textArray, textRoom = 0;
/** Schreibt aufeinanderfolgende Texte in einem Auftrag. */
function drawTexts(list, from, to, px, py, sx, sy, at) {
  const k = canvas.height / HIGH;
  let n = 0;
  for (let i = from; i < to; i++) {
    const t = list[i], size = Math.max(4, Math.round(t.size * sy * k * 4) / 4), l = line(t.s, size);
    const x0 = (t.x * sx + px) * k, y0 = Math.round((t.y * sy + py) * k);
    for (const { x, w } of l) {
      if ((n + 1) * 32 > letters.length) { const more = new Float32Array(letters.length * 2); more.set(letters); letters = more; }
      const a = Math.round(x0 + x) - 3, b = y0 - w.up;
      for (let c = 0; c < 4; c++) {
        const right = c === 1 || c === 2, low = c > 1, o = n * 32 + c * 8;
        letters[o] = (a + (right ? w.wide : 0)) / k; letters[o + 1] = (b + (low ? w.high : 0)) / k;
        letters[o + 2] = t.r; letters[o + 3] = t.g; letters[o + 4] = t.b; letters[o + 5] = t.a;
        letters[o + 6] = (w.x + (right ? w.wide : 0)) / INK; letters[o + 7] = (w.y + (low ? w.high : 0)) / INK;
      }
      n++;
    }
  }
  if (!n) return;
  gl.bindVertexArray(textArray);
  gl.bindBuffer(gl.ARRAY_BUFFER, textBuffer);
  gl.bufferData(gl.ARRAY_BUFFER, letters.subarray(0, n * 32), gl.STREAM_DRAW);
  if (n > textRoom) {
    textRoom = Math.max(n, 512, textRoom * 2);
    const index = new Uint32Array(textRoom * 6);
    for (let i = 0; i < textRoom; i++) index.set([i * 4, i * 4 + 1, i * 4 + 2, i * 4, i * 4 + 2, i * 4 + 3], i * 6);
    gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, index, gl.STATIC_DRAW);
  }
  gl.uniform4f(at, 0, 0, 1, 1);
  gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, ink);
  gl.drawElements(gl.TRIANGLES, n * 6, gl.UNSIGNED_INT, 0);
}

// ---- Ebenen --------------------------------------------------------------------------------

const items = new Map();
const item = id => { let i = items.get(id); if (!i) items.set(id, i = { list: [], meshes: [], used: 0 }); return i; };
export function clear(id) { const i = item(id); i.list.length = 0; i.used = 0; }

function newMesh() {
  const m = { array: gl.createVertexArray(), data: gl.createBuffer(), index: gl.createBuffer(), room: 0, indexRoom: 0 };
  gl.bindVertexArray(m.array);
  gl.bindBuffer(gl.ARRAY_BUFFER, m.data); gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, m.index);
  for (let i = 0; i < 3; i++) gl.enableVertexAttribArray(i);
  return m;
}
export function mesh(id, index, ni, points, colors, spots, np, tex) {
  const i = item(id), m = i.meshes[i.used] ??= newMesh();
  i.used++;
  const h = heap();
  gl.bindVertexArray(m.array);
  gl.bindBuffer(gl.ARRAY_BUFFER, m.data);
  // Die drei Felder liegen hintereinander. Der Speicher wird jedes Mal frisch verlangt, dann muss die Grafikkarte nicht warten.
  if (np > m.room) {
    m.room = Math.max(np, m.room * 2, 256);
    gl.vertexAttribPointer(0, 2, gl.FLOAT, false, 0, 0);
    gl.vertexAttribPointer(1, 4, gl.FLOAT, false, 0, m.room * 8);
    gl.vertexAttribPointer(2, 2, gl.FLOAT, false, 0, m.room * 24);
  }
  gl.bufferData(gl.ARRAY_BUFFER, m.room * 32, gl.STREAM_DRAW);
  gl.bufferSubData(gl.ARRAY_BUFFER, 0, h, points, np * 8);
  gl.bufferSubData(gl.ARRAY_BUFFER, m.room * 8, h, colors, np * 16);
  gl.bufferSubData(gl.ARRAY_BUFFER, m.room * 24, h, spots, np * 8);
  gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, h, gl.STREAM_DRAW, index, ni * 4);
  i.list.push({ m, n: ni, tex });
}
export function text(id, s, x, y, size, r, g, b, a) { item(id).list.push({ s, x, y, size, r, g, b, a }); }

let plain, blank;
function setup() {
  plain = link({ ...PLAIN });
  gl.enable(gl.BLEND); gl.blendFuncSeparate(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA, gl.ONE, gl.ONE_MINUS_SRC_ALPHA);
  blank = makeTexture(gl.NEAREST);
  gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA8, 1, 1, 0, gl.RGBA, gl.UNSIGNED_BYTE, new Uint8Array([255, 255, 255, 255]));
  textArray = gl.createVertexArray(); textBuffer = gl.createBuffer(); textIndex = gl.createBuffer();
  gl.bindVertexArray(textArray); gl.bindBuffer(gl.ARRAY_BUFFER, textBuffer); gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, textIndex);
  [[0, 2, 0], [1, 4, 8], [2, 2, 24]].forEach(([i, n, at]) => { gl.enableVertexAttribArray(i); gl.vertexAttribPointer(i, n, gl.FLOAT, false, 32, at); });
  freshInk();
}

let drawn = 0;
export function frame(at, count, clock) {
  resize();
  if (inkFull) freshInk();
  drawn = 0;
  gl.viewport(0, 0, canvas.width, canvas.height);
  gl.clearColor(0.01, 0.03, 0.05, 1); gl.clear(gl.COLOR_BUFFER_BIT);
  const layers = new Float32Array(heap().buffer, at, count * 8).slice();
  for (let i = 0; i < count; i++) {
    const [id, px, py, sx, sy, material] = layers.subarray(i * 8), own = items.get(id);
    if (!own) continue;
    const p = programs.get(material) ?? plain, place = p.where('u_place');
    p.use();
    gl.uniform1f(p.where('TIME'), clock % 3600);
    gl.uniform1i(p.where('TEXTURE'), 0);
    let unit = 1;
    for (const [name, tex] of p.textures) { gl.activeTexture(gl.TEXTURE0 + unit); gl.bindTexture(gl.TEXTURE_2D, textures.get(tex).t); gl.uniform1i(p.where(name), unit++); }
    // Ohne eigenes Zahlenbild darf der Platz nicht leer bleiben.
    if (unit === 1) { gl.activeTexture(gl.TEXTURE1); gl.bindTexture(gl.TEXTURE_2D, blank); if (p.where('flesh')) gl.uniform1i(p.where('flesh'), 1); }
    for (let k = 0; k < own.list.length;) {
      const c = own.list[k];
      drawn++;
      if (c.s !== undefined) {
        let end = k; while (end < own.list.length && own.list[end].s !== undefined) end++;
        drawTexts(own.list, k, end, px, py, sx, sy, place);
        k = end;
        continue;
      }
      gl.uniform4f(place, px, py, sx, sy);
      gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, textures.get(c.tex)?.t ?? blank);
      gl.bindVertexArray(c.m.array);
      gl.drawElements(gl.TRIANGLES, c.n, gl.UNSIGNED_INT, 0);
      k++;
    }
  }
  fresh = true;
  for (const name of wanted.splice(0)) snap(name);
}

// ---- Größe ---------------------------------------------------------------------------------

/** Anteil der vollen Auflösung. Sinkt von selbst, wenn die Grafikkarte nicht nachkommt. */
let sharp = 1;
function resize() {
  const fit = Math.min(innerWidth / WIDE, innerHeight / HIGH), w = Math.round(WIDE * fit), h = Math.round(HIGH * fit);
  if (canvas.clientWidth !== w || canvas.clientHeight !== h) { canvas.style.width = w + 'px'; canvas.style.height = h + 'px'; }
  const real = Math.min(devicePixelRatio || 1, 2560 / w), k = real * sharp, bw = Math.max(320, Math.round(w * k)), bh = Math.max(180, Math.round(h * k));
  if (canvas.width !== bw || canvas.height !== bh) { canvas.width = bw; canvas.height = bh; freshInk(); }
}

const pace = { frames: 0, time: 0, work: 0 };
/** Dauern Bilder lange, obwohl das Spiel selbst schnell fertig ist, liegt es an der Bildgröße. */
function adapt(gap, work) {
  if (gap > 250) return;
  pace.frames++; pace.time += gap; pace.work += work;
  if (pace.time < 1500) return;
  const mean = pace.time / pace.frames, busy = pace.work / pace.frames;
  if (mean > 20 && busy < mean * 0.6 && sharp > 0.5 && !query.has('fest')) { sharp = Math.max(0.5, sharp * 0.82); log(`Auflösung jetzt ${Math.round(sharp * 100)} %, ein Bild dauerte ${mean.toFixed(1)} ms`); }
  pace.frames = pace.time = pace.work = 0;
}

// ---- Ton -----------------------------------------------------------------------------------

const audio = new AudioContext({ latencyHint: 'interactive' });
const sounds = new Map(), buses = [], effects = [];
const loud = db => Math.pow(10, db / 20);
function makeBus() { const b = { in: audio.createGain(), out: audio.createGain(), last: null }; b.in.connect(b.out); b.last = b.in; return b; }
buses.push(makeBus()); buses[0].out.connect(audio.destination);

export function bus(id, to) { while (buses.length <= id) buses.push(makeBus()); buses[id].out.disconnect(); buses[id].out.connect(buses[to].in); }
export function volume(id, db) { buses[id].out.gain.setTargetAtTime(loud(db), audio.currentTime, 0.015); }

/** Derselbe Hall wie in Godot: Der Nachklang eines einzelnen Knackses reicht dem Browser als Vorlage. */
function echo(room, damp, high, wait) {
  const rate = audio.sampleRate, feedback = 0.7 + room * 0.28, seconds = Math.min(5, Math.log(0.001) / Math.log(feedback) * 0.031 + 0.2), n = Math.ceil(rate * seconds);
  const out = audio.createBuffer(2, n, rate);
  const combs = [0.025306122448979593, 0.026938775510204082, 0.028956916099773241, 0.03074829931972789, 0.032244897959183672, 0.03380952380952381, 0.035306122448979592, 0.036666666666666667];
  const passes = [0.0051020408163265302, 0.007732426303854875, 0.01, 0.012607709750566893];
  for (let side = 0; side < 2; side++) {
    const spread = side ? 0.000521 : 0, input = new Float32Array(n), y = out.getChannelData(side);
    input[Math.max(10, Math.round(wait / 1000 * rate))] = 1;
    const hp = Math.exp(-2 * Math.PI * high * 6000 / rate), a = (1 + hp) / 2;
    for (let i = 0, x1 = 0, y1 = 0; i < n; i++) { const x = input[i], v = x * a - x1 * a + y1 * hp; x1 = x; y1 = v; input[i] = v; }
    const half = (damp / 2 + 0.5) ** 2, d = Math.exp(-2 * Math.PI * half * 10000 / rate);
    for (const t of combs) {
      const b = new Float32Array(Math.round((t + spread) * rate));
      for (let i = 0, p = 0, h = 0; i < n; i++) { let v = b[p] * feedback; v = h = v * (1 - d) + h * d; b[p] = input[i] + v; y[i] += v; if (++p === b.length) p = 0; }
    }
    for (const t of passes) {
      const b = new Float32Array(Math.round((t + spread) * rate));
      for (let i = 0, p = 0; i < n; i++) { const v = b[p]; b[p] = 0.7 * v + y[i]; y[i] = v - 0.7 * b[p]; if (++p === b.length) p = 0; }
    }
  }
  return out;
}

export function effect(id, kind, v) {
  const b = buses[id], end = audio.createGain();
  let tune = null;
  const gain = db => { const g = audio.createGain(); g.gain.value = db; return g; };
  if (kind === 'reverb') {
    const dry = gain(v[3]), wet = gain(v[2] * 0.6), room = audio.createConvolver();
    room.normalize = false; room.buffer = echo(v[0], v[1], v[4], v[5]);
    b.last.connect(dry).connect(end); b.last.connect(room).connect(wet).connect(end);
  } else if (kind === 'lowpass') {
    const f = audio.createBiquadFilter(); f.type = 'lowpass'; f.frequency.value = v[0]; f.Q.value = 20 * Math.log10(v[1]);
    b.last.connect(f).connect(end); tune = f.frequency;
  } else if (kind === 'eq') {
    const mid = [32, 100, 320, 1000, 3200, 10000], log2 = Math.log2;
    mid.forEach((f, i) => {
      const next = i < 5 ? log2(mid[i + 1]) - log2(f) : 0, prev = i > 0 ? log2(f) - log2(mid[i - 1]) : 0, octaves = i === 0 ? next : i === 5 ? prev : (next + prev) / 2;
      const p = audio.createBiquadFilter(); p.type = 'bandpass'; p.frequency.value = f; p.Q.value = 1 / (2 ** (octaves / 2) - 2 ** (-octaves / 2));
      b.last.connect(p).connect(gain(loud(v[i]))).connect(end);
    });
  } else if (kind === 'compressor' || kind === 'limiter') {
    const c = audio.createDynamicsCompressor(), [over, ratio, attack, release, more] = kind === 'limiter' ? [v[0], 20, 0.001, 0.1, 0] : v;
    c.threshold.value = over; c.ratio.value = ratio; c.knee.value = 0; c.attack.value = attack; c.release.value = release;
    // Der Browser hebt von selbst an, das wird hier wieder abgezogen.
    const own = 0.6 * (-over) * (1 - 1 / ratio);
    b.last.connect(c).connect(gain(loud(more - own))).connect(end);
  } else {
    // Mitschnitt für die Testläufe
    const t = audio.createScriptProcessor(4096, 2, 2);
    t.onaudioprocess = e => { reel.push([e.inputBuffer.getChannelData(0).slice(), e.inputBuffer.getChannelData(1).slice()]); };
    b.last.connect(t); t.connect(audio.destination); b.last.connect(end);
  }
  b.last.disconnect(b.out);
  end.connect(b.out); b.last = end;
  effects.push(tune);
  return effects.length;
}
const reel = [];
export function tape(path) {
  const n = reel.length * 4096, v = new DataView(new ArrayBuffer(44 + n * 4)), say = (at, s) => [...s].forEach((c, i) => v.setUint8(at + i, c.charCodeAt(0)));
  say(0, 'RIFF'); v.setUint32(4, 36 + n * 4, true); say(8, 'WAVEfmt '); v.setUint32(16, 16, true); v.setUint16(20, 1, true); v.setUint16(22, 2, true);
  v.setUint32(24, audio.sampleRate, true); v.setUint32(28, audio.sampleRate * 4, true); v.setUint16(32, 4, true); v.setUint16(34, 16, true); say(36, 'data'); v.setUint32(40, n * 4, true);
  reel.forEach((block, k) => { for (let i = 0; i < 4096; i++) for (let c = 0; c < 2; c++) v.setInt16(44 + (k * 4096 + i) * 4 + c * 2, Math.max(-1, Math.min(1, block[c][i])) * 32767, true); });
  fetch('/bild/' + path.split('/').pop(), { method: 'POST', body: v.buffer }).catch(() => { });
}
export function tune(id, value) { effects[id - 1]?.setTargetAtTime(value, audio.currentTime, 0.02); }

export function sound(id, at, bytes, rate, loop) {
  const b = audio.createBuffer(1, bytes / 2, rate), to = b.getChannelData(0), from = new Int16Array(heap().buffer, at, bytes / 2);
  for (let i = 0; i < from.length; i++) to[i] = from[i] / 32768;
  sounds.set(id, { b, loop });
}
/** Gleitender Sinus und gefiltertes Rauschen, dieselben Formeln wie in Sounds.cs. */
export function sine(at, count, [rate, i, end, start, from, to, fall, volume, shine, attack, wobble]) {
  const data = new Float64Array(heap().buffer, at, count), { sin, exp, min, PI } = Math;
  // Das Abklingen schrumpft je Schritt um denselben Faktor, das spart zwei Exponentialfunktionen je Abtastwert.
  end = min(end, (start + fall * 10) * rate);
  const t0 = i / rate - start, less = exp(-1 / rate / fall), nearer = exp(-1 / rate / (fall * 0.4));
  let loud = exp(-t0 / fall) * volume, bend = exp(-t0 / (fall * 0.4)) * (from - to);
  for (let phase = 0; i < end; i++, loud *= less, bend *= nearer) {
    const t = i / rate - start, f = to + bend;
    phase += 2 * PI * f * (wobble ? 1 + wobble * sin(t * 33) : 1) / rate;
    let v = sin(phase);
    if (shine) v += shine * (0.5 * sin(2 * phase) + 0.3 * sin(3 * phase));
    data[i] += v * loud * min(1, t / attack);
  }
}
export function noise(at, count, [rate, i, end, start, from, to, width, fall, volume, attack, buzz, seed]) {
  const data = new Float64Array(heap().buffer, at, count), { sin, exp, min, sqrt, PI } = Math;
  // Ein eigener Würfel, damit jeder Klang bei jedem Start gleich ist.
  const dice = () => { seed = seed + 0x6D2B79F5 | 0; let t = Math.imul(seed ^ seed >>> 15, 1 | seed); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296; };
  end = min(end, (start + fall * 10) * rate);
  const t0 = i / rate - start, less = exp(-1 / rate / fall), nearer = exp(-1 / rate / (fall * 0.6));
  let loud = exp(-t0 / fall) * volume, bend = exp(-t0 / (fall * 0.6)) * (from - to);
  for (let low = 0, band = 0; i < end; i++, loud *= less, bend *= nearer) {
    const t = i / rate - start, f = to + bend, g = 2 * sin(PI * min(f, 7000) / rate);
    low += g * band;
    band += g * (dice() * 2 - 1 - low - width * band);
    let v = band * sqrt(width) * 1.6;
    if (buzz > 0) v *= sin(2 * PI * buzz * t) > 0 ? 1 : 0.35;
    data[i] += v * loud * min(1, t / attack);
  }
}
export function wave(at, to, count, peak, fade) {
  const data = new Float64Array(heap().buffer, at, count), out = new Uint8Array(heap().buffer, to, count * 2);
  let top = 0;
  for (const v of data) top = Math.max(top, Math.abs(v));
  const scale = top > 0 ? peak / top * 32000 : 0;
  for (let i = 0; i < count; i++) { const v = data[i] * scale * (fade ? Math.min(1, (count - i) / fade) : 1) | 0; out[i * 2] = v; out[i * 2 + 1] = v >> 8; }
}

const early = [];
export function play(id, to, pitch, db, pan) {
  // Vor dem ersten Klick bleibt der Browser stumm. Nur das Rauschen der Tiefe wartet darauf.
  const s = sounds.get(id);
  if (audio.state !== 'running') { if (s.loop) early.push([id, to, pitch, db, pan]); return; }
  const n = audio.createBufferSource(), g = audio.createGain();
  n.buffer = s.b; n.loop = s.loop; n.playbackRate.value = pitch; g.gain.value = loud(db);
  n.connect(g);
  if (pan > 0) {
    const l = audio.createGain(), r = audio.createGain(), both = audio.createChannelMerger(2);
    l.gain.value = 1 - pan; r.gain.value = pan;
    g.connect(l).connect(both, 0, 0); g.connect(r).connect(both, 0, 1); both.connect(buses[to].in);
    n.onended = () => both.disconnect();
  } else { g.connect(buses[to].in); n.onended = () => g.disconnect(); }
  n.start();
}
export async function wake() { try { await audio.resume(); } catch { return; } for (const p of early.splice(0)) play(...p); }

// ---- Speicher und Protokoll ----------------------------------------------------------------

const spare = new Map();
const key = name => 'heartofthesea/' + name.replace('user://', '');
export function load(name) { try { return localStorage.getItem(key(name)); } catch { return spare.get(name) ?? null; } }
export function store(name, s) { try { localStorage.setItem(key(name), s); } catch { spare.set(name, s); } }
export function remove(name) { try { localStorage.removeItem(key(name)); } catch { } spare.delete(name); }
export function log(s, bad) { (bad ? console.error : console.log)(s); if (query.has('test')) fetch('/log', { method: 'POST', body: (bad ? 'ERROR ' : '') + s }).catch(() => { }); }
export const focus = () => document.hasFocus() || query.has('test');
export const args = () => query.get('test') ?? '';
// Das Bild steht nur bis zum Ende des Aufrufs, in dem es gezeichnet wurde.
let fresh = false; const wanted = [];
function snap(name) { canvas.toBlob(b => fetch('/bild/' + name, { method: 'POST', body: b }).catch(() => { })); }
export function shot(path) { const name = path.split('/').pop(); if (fresh) snap(name); else wanted.push(name); }
let running = true;
export function quit(code) { running = false; log('ENDE ' + code); }

// ---- Eingabe -------------------------------------------------------------------------------

function point(e) { const r = canvas.getBoundingClientRect(); return [(e.clientX - r.left) / r.width * WIDE, (e.clientY - r.top) / r.height * HIGH]; }
const ours = new Set(['Space', 'Escape', 'Enter', 'NumpadEnter', 'KeyW', 'KeyA', 'KeyS', 'KeyD', 'KeyB', 'KeyR', 'ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight']);
let full = false;
export async function goFull() {
  try {
    await document.documentElement.requestFullscreen({ navigationUI: 'hide' });
    // Wo der Browser es erlaubt, gehört Escape im Vollbild dem Spiel.
    await navigator.keyboard?.lock?.(['Escape']);
  } catch { }
}
function listen() {
  const g = exports;
  addEventListener('keydown', e => {
    if (e.code === 'KeyF' && !e.repeat && !e.ctrlKey && !e.metaKey) { if (document.fullscreenElement) document.exitFullscreen(); else goFull(); return; }
    if (!ours.has(e.code) || e.ctrlKey || e.metaKey) return;
    e.preventDefault(); g.OnKey(e.code, true, e.repeat);
  });
  addEventListener('keyup', e => { if (ours.has(e.code)) { e.preventDefault(); g.OnKey(e.code, false, false); } });
  addEventListener('pointermove', e => g.OnMouse(...point(e)));
  addEventListener('pointerdown', e => { if (e.pointerType === 'touch') e.preventDefault(); wake(); if (e.button === 0 || e.button === 2) g.OnButton(...point(e), e.button, true); try { canvas.setPointerCapture(e.pointerId); } catch { } });
  addEventListener('pointerup', e => { if (e.button === 0 || e.button === 2) g.OnButton(...point(e), e.button, false); });
  addEventListener('contextmenu', e => e.preventDefault());
  addEventListener('blur', () => g.OnBlur());
  document.addEventListener('visibilitychange', () => { if (document.hidden) { g.OnLeave(); g.OnBlur(); } });
  addEventListener('pagehide', () => g.OnLeave());
  // Ohne Tastatursperre beendet Escape nur das Vollbild. Dann soll das Spiel trotzdem anhalten.
  document.addEventListener('fullscreenchange', () => { const now = !!document.fullscreenElement; if (full && !now) g.OnBlur(); full = now; });
  canvas.addEventListener('webglcontextlost', e => { e.preventDefault(); g.OnLeave(); location.reload(); });
}

// ---- Bild für Bild -------------------------------------------------------------------------

export function begin() { setup(); resize(); }
export function run() {
  if (!query.has('test')) listen();
  let last = 0;
  const step = t => {
    if (!running) return;
    requestAnimationFrame(step);
    const from = performance.now();
    fresh = false;
    exports.Tick(t);
    if (last) adapt(t - last, performance.now() - from);
    last = t;
  };
  requestAnimationFrame(step);
}
/** Für Messungen: Rechenzeit je Bild ohne Warten auf den Bildschirm. */
export const stats = () => ({ drawn, sharp, wide: canvas.width, high: canvas.height });

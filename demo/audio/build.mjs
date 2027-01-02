// Synthesizes the soundtrack from scratch: no samples, no third-party audio.
// Add --store for the Microsoft Store trailer.
// 120 BPM, one bar = 2 s. Times match the blocks in video/film.js.
import fs from 'node:fs';
import path from 'node:path';

const SR = 48000, BPM = 120, BEAT = 60 / BPM, BAR = BEAT * 4, STORE = process.argv.includes('--store'), BARS = STORE ? 24 : 33, LEN = Math.ceil((BARS * BAR + 1) * SR);
const TAU = Math.PI * 2;
const bus = () => [new Float32Array(LEN), new Float32Array(LEN)];
const drums = bus(), music = bus(), send = bus(), fx = bus();
const midi = n => 440 * 2 ** ((n - 69) / 12);
let seed = 1234567;
const rnd = () => ((seed = (seed * 1664525 + 1013904223) >>> 0) / 2 ** 31) - 1;

function put(target, start, dur, gain, pan, fn, wet = 0) {
  const s0 = Math.round(start * SR), n = Math.round(dur * SR);
  const l = gain * Math.cos((pan + 1) * Math.PI / 4), r = gain * Math.sin((pan + 1) * Math.PI / 4);
  for (let i = 0; i < n; i++) {
    const k = s0 + i;
    if (k < 0) continue;
    if (k >= LEN) break;
    const v = fn(i / SR, i);
    target[0][k] += v * l; target[1][k] += v * r;
    if (wet) { send[0][k] += v * l * wet; send[1][k] += v * r * wet; }
  }
}
// State-variable filter, one per voice.
const svf = () => { let lo = 0, bd = 0; return (x, fc, q = 0.7, mode = 'lp') => {
  const f = 2 * Math.sin(Math.PI * Math.min(fc, SR / 7) / SR);
  lo += f * bd; const hi = x - lo - bd / q; bd += f * hi;
  return mode === 'lp' ? lo : mode === 'hp' ? hi : bd; }; };
const saw = p => 2 * (p - Math.floor(p + 0.5));

// ---- instruments ----
const kick = (t, g = 1) => { let p = 0; put(drums, t, 0.34, 0.95 * g, 0, x => {
  p += (46 + 130 * Math.exp(-x * 38)) / SR;
  return Math.tanh(1.6 * Math.sin(TAU * p) * Math.exp(-x * 8.5)) + (x < 0.004 ? rnd() * 0.25 : 0); }); };
const clap = (t, g = 1) => { const f = svf(); put(drums, t, 0.26, 0.5 * g, 0.05, x => {
  const e = Math.exp(-x * 19) + [0, 0.011, 0.022].reduce((a, d) => a + (x >= d ? Math.exp(-(x - d) * 190) : 0), 0);
  return f(rnd(), 1700, 1.1, 'bp') * e; }, 0.22); };
const hat = (t, g = 1, open = false) => { const f = svf(); put(drums, t, open ? 0.22 : 0.05, 0.17 * g, 0.25, x =>
  f(rnd(), 6500, 0.8, 'hp') * Math.exp(-x * (open ? 15 : 85))); };
const bass = (t, n, dur, g = 1) => { const f = svf(), hz = midi(n); put(music, t, dur, 0.36 * g, 0, x => {
  const e = Math.min(1, x * 200) * Math.min(1, (dur - x) * 60);
  return Math.tanh(1.5 * (f(saw(hz * x) + saw(hz * 1.004 * x), 170 + 900 * Math.exp(-x * 13), 1.3) * 0.5 + Math.sin(TAU * hz * x) * 0.7)) * e; }); };
const pluck = (t, n, g = 1, pan = 0) => { const f = svf(), hz = midi(n); put(music, t, 0.42, 0.13 * g, pan, x =>
  f(saw(hz * x) + saw(hz * 1.006 * x) * 0.8, 500 + 4600 * Math.exp(-x * 15), 1.7) * Math.exp(-x * 8.5) * Math.min(1, x * 500), 0.55); };
const pad = (t, notes, dur, g = 1, bright = 1) => notes.forEach((n, i) => [-1, 1].forEach(side => {
  const f = svf(), hz = midi(n) * (1 + side * 0.0028), ph = i * 0.37 + side * 0.2;
  put(music, t, dur, 0.052 * g, side * 0.75, x =>
    f(saw(hz * x + ph), (420 + 950 * bright) * (1 + 0.3 * Math.sin(TAU * 0.18 * x + i)), 0.7) * Math.min(1, x * 2.6) * Math.min(1, (dur - x) * 2.6), 0.6); }));
const bell = (t, n, g = 1, pan = 0) => { const hz = midi(n); put(music, t, 1.7, 0.15 * g, pan, x =>
  Math.sin(TAU * hz * x + 1.9 * Math.exp(-x * 6) * Math.sin(TAU * hz * 3.01 * x)) * Math.exp(-x * 3.1), 0.8); };

// ---- sound effects ----
const key = (t, g = 1) => { const f = svf(), tone = 1500 + 700 * rnd(); put(fx, t, 0.04, 0.42 * g, rnd() * 0.25, x =>
  f(rnd(), tone, 2.2, 'bp') * Math.exp(-x * 150) + Math.sin(TAU * 190 * x) * Math.exp(-x * 120) * 0.35); };
const whoosh = (end, dur = 0.55, g = 1) => { const f = svf(); put(fx, end - dur * 0.75, dur, 0.34 * g, 0, x => {
  const u = x / dur, e = u < 0.75 ? (u / 0.75) ** 2.4 : ((1 - u) / 0.25) ** 1.5;
  return f(rnd(), 350 + 4200 * e, 1.1, 'bp') * e; }, 0.3); };
const impact = (t, g = 1) => { let p = 0; const f = svf(); put(fx, t, 1.7, 0.75 * g, 0, x => {
  p += (34 + 60 * Math.exp(-x * 9)) / SR;
  return Math.sin(TAU * p) * Math.exp(-x * 2.7) + f(rnd(), 2400 * Math.exp(-x * 5) + 120, 0.8) * Math.exp(-x * 4.5) * 0.5; }, 0.35); };
const riser = (end, dur, g = 1) => { const f = svf(); let p = 0; put(fx, end - dur, dur, 0.22 * g, 0, x => {
  const u = x / dur; p += (110 * 2 ** (u * 2.2)) / SR;
  return (f(rnd(), 300 + 7000 * u * u, 1.4, 'bp') * 0.9 + saw(p) * 0.16) * u * u; }, 0.35); };
const tick = (t, g = 1) => put(fx, t, 0.07, 0.17 * g, 0.1, x => Math.sin(TAU * 2350 * x) * Math.exp(-x * 75), 0.4);

// ---- arrangement ----
const chords = [[57, 60, 64, 71], [53, 57, 60, 67], [48, 55, 60, 64], [55, 59, 62, 69]]; // Am9  Fmaj9  C  Gadd9
const roots = [33, 29, 36, 31];
const cue = JSON.parse(fs.readFileSync(new URL(STORE ? './cues-store.json' : './cues.json', import.meta.url)));

// Drums play through the hook, the long middle and the payoff, and drop out for the open loop, the stakes and the tag.
const OUT = STORE ? 42 : 59; // the last chord
const drumsOn = t => STORE ? t >= 5 - 1e-6 && t < 42 - 1e-6 : t < 6 - 1e-6 || (t >= 10 - 1e-6 && t < 47 - 1e-6) || (t >= 51 - 1e-6 && t < 59 - 1e-6);
for (let b = 0; b < BARS; b++) {
  const t = b * BAR, c = chords[b % 4], root = roots[b % 4], quiet = !drumsOn(t + 1);
  if (t < OUT - (STORE ? 0 : 1)) pad(t, c, BAR + 0.35, quiet ? 0.8 : 1, quiet ? 0.2 : 1);
  for (let s = 0; s < 16; s++) {
    const at = t + s * BEAT / 4;
    if (at >= OUT) break;
    if (drumsOn(at)) {
      if (s % 4 === 0) kick(at);
      if (s % 8 === 4) clap(at);
      if (s % 4 === 2) hat(at, 1.1, s % 8 === 6); else hat(at, s % 2 ? 0.35 : 0.6);
      if ([0, 3, 6, 8, 11, 14].includes(s)) bass(at, root + (s === 11 ? 12 : 0), BEAT * 0.42);
      if (b % 4 === 3 && s >= 14) clap(at, 0.4 + (s - 13) * 0.2);
    }
    if (drumsOn(at) || (t >= (STORE ? 0 : 8) && s % 2 === 0 && at < 47)) pluck(at, c[[0, 2, 1, 3, 2, 0, 3, 1][s % 8]] + 12 + (s % 8 === 7 ? 12 : 0), s % 4 === 0 ? 1 : 0.62, s % 2 ? 0.45 : -0.45);
  }
  if ((t >= 14 && t < Math.min(46, OUT)) || (!STORE && t >= 52 && t < 58)) [[0, 3], [1.5, 2], [2.5, 1]].forEach(([q, n], i) => bell(t + q * BEAT, c[n] + 12, 0.55, i - 1));
}
// The last chord rings under the end card, then a riser leads back into the first frame.
pad(OUT, [45, 57, 60, 64, 71], 6.6, 1.2, 0.6);
bass(OUT, 33, 1.6, 0.9);
[76, 83, 88].forEach((n, i) => bell(OUT + i * BEAT / 2, n, 0.8, i - 1));

for (const [at, g] of cue.keys) key(at, g);
for (const at of cue.whoosh) whoosh(at);
for (const at of cue.impact) impact(at);
for (const [at, d] of cue.riser) riser(at, d);
for (const at of cue.tick) tick(at);

// ---- mix ----
// Sidechain: the kick ducks the music.
for (let i = 0; i < LEN; i++) {
  const t = i / SR;
  if (drumsOn(t)) {
    const d = 1 - 0.62 * Math.exp(-(t % BEAT) * 9);
    music[0][i] *= d; music[1][i] *= d; send[0][i] *= d; send[1][i] *= d;
  }
}
// Reverb: parallel combs into allpasses, slightly offset per side.
function reverb(x, spread) {
  const out = new Float32Array(LEN);
  for (const d0 of [1687, 1931, 2053, 2251, 2473, 2699]) {
    const d = d0 + spread, buf = new Float32Array(d); let lp = 0, j = 0;
    for (let i = 0; i < LEN; i++) { const y = buf[j]; lp = y * 0.62 + lp * 0.38; buf[j] = x[i] + lp * 0.83; out[i] += y / 6; if (++j === d) j = 0; }
  }
  for (const d0 of [241, 601, 187]) {
    const d = d0 + spread, buf = new Float32Array(d); let j = 0;
    for (let i = 0; i < LEN; i++) { const y = buf[j], v = out[i] + y * 0.6; buf[j] = v; out[i] = y - v * 0.6; if (++j === d) j = 0; }
  }
  return out;
}
const wet = [reverb(send[0], 0), reverb(send[1], 37)];
const mix = [new Float32Array(LEN), new Float32Array(LEN)];
for (let c = 0; c < 2; c++) for (let i = 0; i < LEN; i++) {
  const t = i / SR, fade = Math.min(1, Math.max(0, (BARS * BAR - t) / 0.02));
  mix[c][i] = Math.tanh((drums[c][i] * 0.8 + music[c][i] * 1.05 + wet[c][i] * 0.75 + fx[c][i] * 0.8) * 0.95) * fade;
}

const frames = Math.round(BARS * BAR * SR), out = Buffer.alloc(44 + frames * 4);
out.write('RIFF', 0); out.writeUInt32LE(36 + frames * 4, 4); out.write('WAVEfmt ', 8); out.writeUInt32LE(16, 16);
out.writeUInt16LE(1, 20); out.writeUInt16LE(2, 22); out.writeUInt32LE(SR, 24); out.writeUInt32LE(SR * 4, 28);
out.writeUInt16LE(4, 32); out.writeUInt16LE(16, 34); out.write('data', 36); out.writeUInt32LE(frames * 4, 40);
for (let i = 0; i < frames; i++) for (let c = 0; c < 2; c++) out.writeInt16LE(Math.round(Math.max(-1, Math.min(1, mix[c][i])) * 32000), 44 + i * 4 + c * 2);
const file = path.join(import.meta.dirname, '..', 'work', STORE ? 'music-store.wav' : 'music.wav');
fs.writeFileSync(file, out);
console.log(file, (frames / SR).toFixed(1) + ' s');

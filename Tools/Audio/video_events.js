// Rework 3 (AUD007): find loud transients (gun shots) in a capture's audio and measure each one as a listener
// hears it: peak, the direct part (first 30 ms) against the early (30-150 ms) and late (150-1200 ms) energy, the
// low-end share (<150 Hz) of the first 150 ms, and the centroid of the first 100 ms.
// A close shot has a strong direct part, a high peak, and low end; a far one is mostly tail.
// Usage: node video_events.js file.wav [fromSec toSec] [--min -24]
'use strict';
const cp = require('child_process');
const ffmpeg = 'D:/DV-tools/ffmpeg/bin/ffmpeg.exe';
const args = process.argv.slice(2);
const file = args[0];
const from = parseFloat(args[1] || '0'), to = parseFloat(args[2] || '1e9');
let minDb = -24; const mi = args.indexOf('--min'); if (mi >= 0) minDb = parseFloat(args[mi + 1]);
const SR = 48000;
const buf = cp.execFileSync(ffmpeg, ['-v', 'error', '-ss', String(from), ...(to < 1e8 ? ['-to', String(to)] : []), '-i', file, '-ac', '1', '-ar', String(SR), '-f', 'f32le', '-'], { maxBuffer: 1 << 30 });
const x = new Float32Array(buf.buffer, buf.byteOffset, buf.byteLength / 4);
const db = (v) => 10 * Math.log10(Math.max(v, 1e-12));
function lowpass(sig, fc) { // 2nd-order Butterworth
  const w0 = 2 * Math.PI * fc / SR, Q = Math.SQRT1_2, al = Math.sin(w0) / (2 * Q), c = Math.cos(w0);
  const b0 = (1 - c) / 2, b1 = 1 - c, b2 = (1 - c) / 2, a0 = 1 + al, a1 = -2 * c, a2 = 1 - al;
  const y = new Float32Array(sig.length); let x1 = 0, x2 = 0, y1 = 0, y2 = 0;
  for (let i = 0; i < sig.length; i++) { const v = (b0 * sig[i] + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2) / a0; x2 = x1; x1 = sig[i]; y2 = y1; y1 = v; y[i] = v; }
  return y;
}
const low = lowpass(lowpass(x, 150), 150);
const B = Math.round(0.005 * SR);
const nb = Math.floor(x.length / B);
const pk = new Float32Array(nb);
for (let b = 0; b < nb; b++) { let m = 0; for (let i = b * B; i < (b + 1) * B; i++) m = Math.max(m, Math.abs(x[i])); pk[b] = m; }
const energy = (s, a, b) => { let e = 0; for (let i = Math.max(0, a); i < Math.min(s.length, b); i++) e += s[i] * s[i]; return e; };
const events = [];
let last = -1e9;
for (let b = 40; b < nb; b++) {
  const p = 20 * Math.log10(pk[b] + 1e-9);
  if (p < minDb) continue;
  const prev = []; for (let k = b - 40; k < b; k++) prev.push(pk[k]); prev.sort((u, v) => u - v);
  const base = 20 * Math.log10(prev[20] + 1e-9);
  if (p - base < 12) continue;
  if ((b - last) * 0.005 < 0.06) continue;
  last = b;
  const s0 = b * B;
  // the true peak within 30 ms
  let peak = 0; for (let i = s0; i < s0 + 0.03 * SR && i < x.length; i++) peak = Math.max(peak, Math.abs(x[i]));
  const d = energy(x, s0, s0 + 0.03 * SR), e = energy(x, s0 + 0.03 * SR, s0 + 0.15 * SR), l = energy(x, s0 + 0.15 * SR, s0 + 1.2 * SR);
  const lo = energy(low, s0, s0 + 0.15 * SR), all = energy(x, s0, s0 + 0.15 * SR);
  // centroid of the first 100 ms by a zero-crossing estimate (cheap and good enough for a ranking)
  let zc = 0; for (let i = s0 + 1; i < s0 + 0.1 * SR && i < x.length; i++) if ((x[i] >= 0) !== (x[i - 1] >= 0)) zc++;
  const t = from + s0 / SR;
  events.push({ t: t.toFixed(2), mmss: Math.floor(t / 60) + ':' + (t % 60).toFixed(1).padStart(4, '0'), peak: (20 * Math.log10(peak)).toFixed(1), direct_vs_early: (db(d) - db(e)).toFixed(1), direct_vs_late: (db(d) - db(l)).toFixed(1), low150: (100 * lo / Math.max(all, 1e-12)).toFixed(1) + '%', zcHz: Math.round(zc / 0.1 / 2) });
}
for (const ev of events) console.log(JSON.stringify(ev));
console.error(events.length + ' events');

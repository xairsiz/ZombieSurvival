// Rework 3: finds where game clips play in a capture by normalised cross-correlation (16 kHz mono, the first
// `win` seconds of each clip, at a few pitch steps to allow for the game's pitch variation).
// Usage: node find_clip.js capture.wav from to threshold clip1.wav [clip2.wav ...]
'use strict';
const cp = require('child_process');
const ffmpeg = 'D:/DV-tools/ffmpeg/bin/ffmpeg.exe';
const SR = 16000;
const [cap, from, to, thr, ...clips] = process.argv.slice(2);
function dec(file, ss, tt, rate) {
  const pre = ss != null ? ['-ss', String(ss), '-to', String(tt)] : [];
  const af = rate && rate !== 1 ? ['-af', `asetrate=${Math.round(48000 * rate)},aresample=48000`] : [];
  const b = cp.execFileSync(ffmpeg, ['-v', 'error', ...pre, '-i', file, ...af, '-ac', '1', '-ar', String(SR), '-f', 'f32le', '-'], { maxBuffer: 1 << 30 });
  return new Float32Array(b.buffer, b.byteOffset, b.byteLength / 4);
}
function fft(re, im, inv) {
  const n = re.length;
  for (let i = 1, j = 0; i < n; i++) { let bit = n >> 1; for (; j & bit; bit >>= 1) j ^= bit; j ^= bit; if (i < j) { let t = re[i]; re[i] = re[j]; re[j] = t; t = im[i]; im[i] = im[j]; im[j] = t; } }
  for (let len = 2; len <= n; len <<= 1) {
    const ang = (inv ? 2 : -2) * Math.PI / len, wr = Math.cos(ang), wi = Math.sin(ang);
    for (let i = 0; i < n; i += len) { let cr = 1, ci = 0;
      for (let k = 0; k < len / 2; k++) { const a = i + k, b = a + len / 2; const vr = re[b] * cr - im[b] * ci, vi = re[b] * ci + im[b] * cr;
        re[b] = re[a] - vr; im[b] = im[a] - vi; re[a] += vr; im[a] += vi; const t = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = t; } }
  }
  if (inv) for (let i = 0; i < n; i++) { re[i] /= n; im[i] /= n; }
}
const x = dec(cap, +from, +to);
let N = 1; while (N < x.length * 2) N <<= 1;
const XR = new Float64Array(N), XI = new Float64Array(N); XR.set(x); fft(XR, XI, false);
// running energy of the capture for normalisation
const cum = new Float64Array(x.length + 1); for (let i = 0; i < x.length; i++) cum[i + 1] = cum[i] + x[i] * x[i];
const hits = [];
const win = 0.08;
for (const c of clips) for (const rate of [0.97, 1.0, 1.03]) {
  const y0 = dec(c, null, null, rate); const L = Math.min(y0.length, Math.round(win * SR));
  const y = y0.subarray(0, L); let ey = 0; for (const v of y) ey += v * v;
  const YR = new Float64Array(N), YI = new Float64Array(N); YR.set(y); fft(YR, YI, false);
  const R = new Float64Array(N), I = new Float64Array(N);
  for (let i = 0; i < N; i++) { R[i] = XR[i] * YR[i] + XI[i] * YI[i]; I[i] = XI[i] * YR[i] - XR[i] * YI[i]; }
  fft(R, I, true);
  for (let t = 0; t + L < x.length; t++) {
    const ex = cum[t + L] - cum[t]; const ncc = R[t] / Math.sqrt(ex * ey + 1e-12);
    if (ncc > +thr) hits.push({ t: +from + t / SR, ncc, clip: c.split(/[\\/]/).pop(), rate, gain: Math.sqrt(ex / ey) });
  }
}
// keep the best hit per 150 ms
hits.sort((a, b) => b.ncc - a.ncc);
const kept = [];
for (const h of hits) if (!kept.some((k) => Math.abs(k.t - h.t) < 0.15)) kept.push(h);
kept.sort((a, b) => a.t - b.t);
for (const h of kept) console.log(`${h.t.toFixed(3)}s  ncc ${h.ncc.toFixed(2)}  ${h.clip} x${h.rate}  level ${(20 * Math.log10(h.gain)).toFixed(1)} dB vs file`);
console.error(kept.length + ' hits');

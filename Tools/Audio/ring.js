// "Ring" detector: how much of a clip's tail (from 60 ms after its loudest 10 ms) sits in a few narrow, sustained
// spectral lines (a bell, a struck metal bar, a sine) rather than in broadband noise (flesh, cloth, voice breath).
// Prints the top three lines of the tail spectrum with their level over the tail's median, and the share of tail
// energy within +-1.5% of those lines.
const fs = require('fs'), path = require('path'), cp = require('child_process');
const ffmpeg = 'D:/DV-tools/ffmpeg/bin/ffmpeg.exe', SR = 48000;
function decode(f) {
  const b = cp.execFileSync(ffmpeg, ['-v', 'error', '-i', f, '-ac', '1', '-ar', String(SR), '-f', 'f32le', '-'], { maxBuffer: 1 << 30 });
  return new Float32Array(b.buffer, b.byteOffset, b.byteLength / 4);
}
function fft(re, im) {
  const n = re.length;
  for (let i = 1, j = 0; i < n; i++) { let bit = n >> 1; for (; j & bit; bit >>= 1) j ^= bit; j ^= bit; if (i < j) { [re[i], re[j]] = [re[j], re[i]]; [im[i], im[j]] = [im[j], im[i]]; } }
  for (let len = 2; len <= n; len <<= 1) {
    const ang = -2 * Math.PI / len, wr = Math.cos(ang), wi = Math.sin(ang);
    for (let i = 0; i < n; i += len) { let cr = 1, ci = 0;
      for (let k = 0; k < len / 2; k++) { const a = i + k, b = a + len / 2; const vr = re[b] * cr - im[b] * ci, vi = re[b] * ci + im[b] * cr;
        re[b] = re[a] - vr; im[b] = im[a] - vi; re[a] += vr; im[a] += vi; const t = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = t; } } }
}
for (const f of process.argv.slice(2)) {
  const x = decode(f); const w = 480; let pk = 0, pki = 0;
  for (let s = 0; s + w <= x.length; s += w) { let e = 0; for (let i = s; i < s + w; i++) e += x[i] * x[i]; if (e > pk) { pk = e; pki = s; } }
  const start = pki + Math.round(0.06 * SR); const N = 4096; const lt = new Float64Array(N / 2); let frames = 0;
  for (let s = start; s + N <= x.length || (frames === 0 && s < x.length); s += N / 2) {
    const re = new Float64Array(N), im = new Float64Array(N);
    for (let i = 0; i < N; i++) re[i] = (x[s + i] || 0) * (0.5 - 0.5 * Math.cos(2 * Math.PI * i / (N - 1)));
    fft(re, im); for (let k = 0; k < N / 2; k++) lt[k] += re[k] * re[k] + im[k] * im[k]; frames++;
  }
  const lo = Math.floor(150 * N / SR), hi = Math.floor(12000 * N / SR);
  const band = []; for (let k = lo; k < hi; k++) band.push([k, lt[k]]);
  const sorted = band.map(b => b[1]).sort((a, b) => a - b); const med = sorted[Math.floor(sorted.length / 2)] || 1e-20;
  const total = band.reduce((a, b) => a + b[1], 0) || 1e-20;
  const peaks = band.filter(([k, v]) => v > lt[k - 1] && v >= lt[k + 1]).sort((a, b) => b[1] - a[1]).slice(0, 3);
  let inLines = 0; for (const [k] of peaks) { const span = Math.max(1, Math.round(k * 0.015)); for (let j = k - span; j <= k + span; j++) inLines += lt[j] || 0; }
  const tailDur = (x.length - start) / SR;
  console.log(`${path.basename(f)}\ttail ${tailDur.toFixed(2)}s\tlines ${peaks.map(([k, v]) => Math.round(k * SR / N) + 'Hz+' + (10 * Math.log10(v / med)).toFixed(0) + 'dB').join(' ')}\tlineShare ${(100 * inLines / total).toFixed(0)}%`);
}

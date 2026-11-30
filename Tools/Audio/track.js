// Per-frame (30 ms) level and the three strongest spectral peaks, to tell a gliding voice from a steady ring.
const cp = require('child_process'), path = require('path');
const ffmpeg = 'D:/DV-tools/ffmpeg/bin/ffmpeg.exe', SR = 48000, N = 2048, hop = 1440;
function fft(re, im) {
  const n = re.length;
  for (let i = 1, j = 0; i < n; i++) { let bit = n >> 1; for (; j & bit; bit >>= 1) j ^= bit; j ^= bit; if (i < j) { [re[i], re[j]] = [re[j], re[i]]; [im[i], im[j]] = [im[j], im[i]]; } }
  for (let len = 2; len <= n; len <<= 1) { const ang = -2 * Math.PI / len, wr = Math.cos(ang), wi = Math.sin(ang);
    for (let i = 0; i < n; i += len) { let cr = 1, ci = 0;
      for (let k = 0; k < len / 2; k++) { const a = i + k, b = a + len / 2; const vr = re[b] * cr - im[b] * ci, vi = re[b] * ci + im[b] * cr;
        re[b] = re[a] - vr; im[b] = im[a] - vi; re[a] += vr; im[a] += vi; const t = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = t; } } }
}
for (const f of process.argv.slice(2)) {
  const b = cp.execFileSync(ffmpeg, ['-v', 'error', '-i', f, '-ac', '1', '-ar', String(SR), '-f', 'f32le', '-'], { maxBuffer: 1 << 30 });
  const x = new Float32Array(b.buffer, b.byteOffset, b.byteLength / 4);
  console.log('== ' + path.basename(f));
  for (let s = 0; s + N <= x.length; s += hop) {
    const re = new Float64Array(N), im = new Float64Array(N); let e = 0;
    for (let i = 0; i < N; i++) { re[i] = x[s + i] * (0.5 - 0.5 * Math.cos(2 * Math.PI * i / (N - 1))); e += x[s + i] * x[s + i]; }
    fft(re, im); const p = []; for (let k = 2; k < N / 2 - 1; k++) p.push([k, re[k] * re[k] + im[k] * im[k]]);
    const pk = p.filter(([k, v], i) => i > 0 && i < p.length - 1 && v > p[i - 1][1] && v >= p[i + 1][1]).sort((a, c) => c[1] - a[1]).slice(0, 4);
    const tot = p.reduce((a, c) => a + c[1], 0);
    console.log(`${(s / SR).toFixed(2)}s ${(10 * Math.log10(e / N + 1e-12)).toFixed(0)}dB  ${pk.map(([k, v]) => Math.round(k * SR / N) + '(' + (100 * v / tot).toFixed(0) + '%)').join(' ')}`);
  }
}

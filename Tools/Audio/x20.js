// Offline twin of AudioTests' X20 bell test: the longest run of 10 ms frames in which one narrow spectral line
// (15 dB over its frame's median, within 30 dB of the clip's strongest line, 150 Hz-12 kHz) holds its frequency.
// Usage: node x20.js <keys comma-separated> [worktree]
const fs = require('fs'), path = require('path'), cp = require('child_process');
const keys = (process.argv[2] || 'hurt,zhit_attack,punch,hit_flesh,punch_wet,punch_bone,bullet_flesh,car_body_thump').split(',');
const wt = process.argv[3] || 'D:/DV-rework2/wt-audio';
const man = JSON.parse(fs.readFileSync(path.join(wt, 'Assets/_Project/Audio/Rework2/sound_manifest.json'), 'utf8'));
const ffmpeg = 'D:/DV-tools/ffmpeg/bin/ffmpeg.exe', SR = 48000, N = 2048, hop = 480;
function fft(re, im) {
  const n = re.length;
  for (let i = 1, j = 0; i < n; i++) { let bit = n >> 1; for (; j & bit; bit >>= 1) j ^= bit; j ^= bit; if (i < j) { [re[i], re[j]] = [re[j], re[i]]; [im[i], im[j]] = [im[j], im[i]]; } }
  for (let len = 2; len <= n; len <<= 1) { const ang = -2 * Math.PI / len, wr = Math.cos(ang), wi = Math.sin(ang);
    for (let i = 0; i < n; i += len) { let cr = 1, ci = 0;
      for (let k = 0; k < len / 2; k++) { const a = i + k, b = a + len / 2; const vr = re[b] * cr - im[b] * ci, vi = re[b] * ci + im[b] * cr;
        re[b] = re[a] - vr; im[b] = im[a] - vi; re[a] += vr; im[a] += vi; const t = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = t; } } }
}
let fails = 0;
for (const k of keys) {
  // rework 3: a folder of processed clips can be checked before it is in the manifest
  let e = man.entries.find(x => x.key === k);
  if (!e && fs.existsSync(k) && fs.statSync(k).isDirectory()) e = { clips: fs.readdirSync(k).filter(f => f.endsWith('.wav')).map(f => ({ path: path.resolve(k, f) })) };
  if (!e) { console.log('no key ' + k); continue; }
  for (const c of e.clips) {
    const b = cp.execFileSync(ffmpeg, ['-v', 'error', '-i', path.isAbsolute(c.path) ? c.path : path.join(wt, c.path), '-ac', '1', '-ar', String(SR), '-f', 'f32le', '-'], { maxBuffer: 2 ** 30 });
    const x = new Float32Array(b.buffer, b.byteOffset, b.byteLength / 4), n = x.length;
    const frames = [];
    for (let s = 0; s < n; s += hop) {
      const re = new Float64Array(N), im = new Float64Array(N);
      for (let i = 0; i < N; i++) { const j = s + i; re[i] = (j < n ? x[j] : 0) * (0.5 - 0.5 * Math.cos(2 * Math.PI * i / (N - 1))); }
      fft(re, im); const p = new Float64Array(N / 2); for (let q = 0; q < N / 2; q++) p[q] = re[q] * re[q] + im[q] * im[q]; frames.push(p);
    }
    const lo = Math.floor(150 * N / SR), hi = Math.min(N / 2 - 2, Math.floor(12000 * N / SR));
    let gmax = 0; for (const p of frames) for (let q = lo; q <= hi; q++) gmax = Math.max(gmax, p[q]);
    const floor = gmax * 1e-3; let run = new Int32Array(N / 2), longest = 0, lb = 0;
    for (const p of frames) {
      const sorted = Array.from(p.slice(lo, hi + 1)).sort((a, b2) => a - b2); const med = sorted[sorted.length >> 1] + 1e-20;
      const next = new Int32Array(N / 2);
      for (let q = lo; q <= hi; q++) {
        if (!(p[q] > floor && p[q] > med * 31.6 && p[q] >= p[q - 1] && p[q] >= p[q + 1])) continue;
        next[q] = Math.max(run[q], run[q - 1], run[q + 1]) + 1; if (next[q] > longest) { longest = next[q]; lb = q; }
      }
      run = next;
    }
    const ms = (longest - 1) * 1000 * hop / SR, bad = ms >= 100;
    if (bad) fails++;
    console.log(`${bad ? 'RING' : 'ok  '}\t${k}\t${path.basename(c.path)}\t${ms.toFixed(0)} ms at ${Math.round(lb * SR / N)} Hz`);
  }
}
console.log(`${fails} clips ring`);

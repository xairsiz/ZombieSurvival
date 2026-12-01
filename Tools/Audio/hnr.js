// Rework 3 (AUD006): how "healthy" a voice sounds. A healthy person's scream or shout is a clean, periodic tone:
// its frames repeat themselves almost exactly at the pitch period (normalised autocorrelation near 1, a high
// harmonics-to-noise ratio). A zombie's voice is rough: rasp, gurgle, fry and noise, so the frames barely repeat.
// For every clip: the median, over its loud frames (within 20 dB of its loudest), of the best normalised
// autocorrelation at a lag of 1.25-12.5 ms (pitch 80-800 Hz), as HNR = 10 log10(r / (1 - r)) dB.
// Usage: node hnr.js <keys or folders, comma-separated> [worktree]
'use strict';
const fs = require('fs'), path = require('path'), cp = require('child_process');
const ffmpeg = 'D:/DV-tools/ffmpeg/bin/ffmpeg.exe', SR = 16000;
const keys = (process.argv[2] || '').split(',').filter(Boolean);
const wt = process.argv[3] || path.resolve(__dirname, '../..');
const man = JSON.parse(fs.readFileSync(path.join(wt, 'Assets/_Project/Audio/Rework2/sound_manifest.json'), 'utf8'));
function hnr(file) {
  const b = cp.execFileSync(ffmpeg, ['-v', 'error', '-i', file, '-af', 'highpass=f=70', '-ac', '1', '-ar', String(SR), '-f', 'f32le', '-'], { maxBuffer: 1 << 28 });
  const x = new Float32Array(b.buffer, b.byteOffset, b.byteLength / 4);
  const W = Math.round(0.04 * SR), H = Math.round(0.01 * SR), lo = Math.round(0.00125 * SR), hi = Math.round(0.0125 * SR);
  const frames = [];
  for (let s = 0; s + W + hi < x.length; s += H) {
    let e = 0; for (let i = 0; i < W; i++) e += x[s + i] * x[s + i];
    frames.push({ s, e });
  }
  const emax = frames.reduce((m, f) => Math.max(m, f.e), 0);
  const rs = [], f0s = [];
  for (const f of frames) {
    if (f.e < emax * 0.01) continue;
    let best = 0, bestLag = 0;
    for (let lag = lo; lag <= hi; lag++) {
      let c = 0, e1 = 0, e2 = 0;
      for (let i = 0; i < W; i++) { const a = x[f.s + i], d = x[f.s + i + lag]; c += a * d; e1 += a * a; e2 += d * d; }
      const r = c / Math.sqrt(e1 * e2 + 1e-12); if (r > best) { best = r; bestLag = lag; }
    }
    rs.push(Math.min(best, 0.999));
    if (best > 0.45) f0s.push(SR / bestLag);
  }
  if (!rs.length) return { hnr: NaN, n: 0 };
  rs.sort((a, b2) => a - b2);
  const r = rs[rs.length >> 1];
  f0s.sort((a, b2) => a - b2);
  return { hnr: 10 * Math.log10(r / (1 - r)), r, n: rs.length, f0: f0s.length >= 5 ? f0s[f0s.length >> 1] : NaN };
}
module.exports = { hnr };
if (require.main === module) {
  for (const k of keys) {
    let files;
    const e = man.entries.find((x) => x.key === k);
    if (e) files = e.clips.map((c) => path.join(wt, c.path));
    else if (fs.existsSync(k) && fs.statSync(k).isDirectory()) files = fs.readdirSync(k).filter((f) => f.endsWith('.wav')).map((f) => path.join(k, f));
    else { console.log('no key ' + k); continue; }
    const vals = files.map((f) => ({ f: path.basename(f), ...hnr(f) }));
    const med = vals.map((v) => v.hnr).sort((a, b2) => a - b2)[vals.length >> 1];
    console.log(`${k.split(/[\\/]/).pop().padEnd(18)} median HNR ${med.toFixed(1).padStart(5)} dB   ` + vals.map((v) => `${v.f.replace(/\.wav$/, '').replace(/^.*_(\d+)$/, '$1')}:${v.hnr.toFixed(1)}/${isNaN(v.f0) ? '-' : Math.round(v.f0)}`).join(' '));
  }
}

// Rework 3 (AUD007): the low-end layer of each first-person report take. For report take N of a gun (the limited
// "_fp" take the game plays) it writes punch_<gun>_N: that same take's first 0.22 s below 150 Hz (4th order), scaled
// so that the report and its punch together put SHARE of the first 150 ms below 150 Hz. GunSound plays take N's punch
// with take N's report at the report's volume (AudioFX.PlayKey's forced clip), so the two stay coherent and every take
// gets the same weight. Nothing is synthesised: the punch is the take's own low end, louder.
// Usage: node punch.js <jobs-out.json> [share=0.35]
'use strict';
const fs = require('fs'), path = require('path'), cp = require('child_process');
const ffmpeg = 'D:/DV-tools/ffmpeg/bin/ffmpeg.exe', SR = 48000, P = 'D:/DV-assets/audio/processed';
const out = process.argv[2], SHARE = +(process.argv[3] || 0.35);
const guns = { pistol: 'shot_glock', deagle: 'shot_magnum50', revolver: 'shot_revolver357', smg: 'shot_uzi', rifle: 'shot_ak47', shotgun: 'shot_shotgun12' };
const dec = (f) => { const b = cp.execFileSync(ffmpeg, ['-v', 'error', '-i', f, '-ac', '1', '-ar', String(SR), '-f', 'f32le', '-'], { maxBuffer: 1 << 28 }); return Float64Array.from(new Float32Array(b.buffer, b.byteOffset, b.byteLength / 4)); };
function biq(x, b, a) { const y = new Float64Array(x.length); let x1 = 0, x2 = 0, y1 = 0, y2 = 0; for (let i = 0; i < x.length; i++) { const v = b[0] * x[i] + b[1] * x1 + b[2] * x2 - a[1] * y1 - a[2] * y2; x2 = x1; x1 = x[i]; y2 = y1; y1 = v; y[i] = v; } return y; }
function lp(x, fc) { const w = 2 * Math.PI * fc / SR, al = Math.sin(w) / (2 * Math.SQRT1_2), c = Math.cos(w), a0 = 1 + al; const b = [(1 - c) / 2 / a0, (1 - c) / a0, (1 - c) / 2 / a0], a = [1, -2 * c / a0, (1 - al) / a0]; return biq(biq(x, b, a), b, a); }
function hp(x, fc) { const w = 2 * Math.PI * fc / SR, al = Math.sin(w) / (2 * Math.SQRT1_2), c = Math.cos(w), a0 = 1 + al; const b = [(1 + c) / 2 / a0, -(1 + c) / a0, (1 + c) / 2 / a0], a = [1, -2 * c / a0, (1 - al) / a0]; return biq(x, b, a); }
// zero phase (forward and backward): the low end must stay in phase with the report it is added to; a one-way
// 4th-order low-pass delays it about 3 ms, a third of a cycle at 100 Hz, and half of it cancelled (first try: 10-22%)
const lpz = (x, fc) => lp(Float64Array.from(lp(x, fc)).reverse(), fc).reverse();
const jobs = [];
for (const [g, set] of Object.entries(guns)) {
  const dir = path.join(P, 'punch_' + g);
  fs.rmSync(dir, { recursive: true, force: true });       // only this gun's punch folder (never a glob over processed/)
  fs.mkdirSync(dir, { recursive: true });
  const takes = fs.readdirSync(path.join(P, set + '_fp')).filter((f) => f.endsWith('.wav')).sort();
  for (const t of takes) {
    const n = t.match(/_(\d+)\.wav$/)[1];
    const rep = dec(path.join(P, set + '_fp', t));
    const N = Math.round(0.15 * SR);
    const low = lpz(rep, 150);
    let L = 0, E = 0; for (let i = 0; i < N && i < rep.length; i++) { L += low[i] * low[i]; E += rep[i] * rep[i]; }
    const H = Math.max(E - L, 1e-12);
    let k = Math.sqrt(SHARE * H / ((1 - SHARE) * Math.max(L, 1e-12))) - 1;   // (1+k)^2 L / (H + (1+k)^2 L) = SHARE
    k = Math.max(0, k);
    const len = Math.min(rep.length, Math.round(0.22 * SR)), fo = Math.round(0.12 * SR);
    let y = Float64Array.from(low.slice(0, len));
    let pk = 0; for (let i = 0; i < len; i++) { y[i] *= k * (i >= len - fo ? (len - i) / fo : 1); pk = Math.max(pk, Math.abs(y[i])); }
    let capped = false;
    if (pk > 0.89) { const s = 0.89 / pk; for (let i = 0; i < len; i++) y[i] *= s; capped = true; }
    const f = Buffer.alloc(len * 4); for (let i = 0; i < len; i++) f.writeFloatLE(y[i], i * 4);
    const o = path.join(dir, `punch_${g}_${n}.wav`);
    cp.execFileSync(ffmpeg, ['-v', 'error', '-y', '-f', 'f32le', '-ar', String(SR), '-ac', '1', '-i', '-', '-c:a', 'pcm_s16le', o], { input: f });
    // the record rw3_sets.js reads: the source is the rework 2 report take this low end comes from
    jobs.push({ src: path.join(P, set, t.replace('_fp_', '_')).replace(/\\/g, '/'), out: o.replace(/\\/g, '/'), start: 0, end: 0.22,
      note: `the low end (below 150 Hz) of ${set}_fp take ${n}, x${(1 + k).toFixed(2)} in all, so the take is ${Math.round(SHARE * 100)}% low end in its first 150 ms${capped ? ' (capped at -1 dBFS)' : ''}` });
    console.log(`${g} take ${n}: low end ${(100 * L / E).toFixed(1)}% -> boost x${(1 + k).toFixed(2)}${capped ? ' (capped)' : ''}`);
  }
}
fs.writeFileSync(out, JSON.stringify(jobs, null, 1));

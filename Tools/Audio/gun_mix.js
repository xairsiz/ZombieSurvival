// Rework 3 (AUD007): renders the player's own shot the way GunSound plays it (every layer at the volume the code
// gives it: key gain x call volume x AudioFX.masterVolume 0.8, all 2D) and measures what a listener gets:
//  - peak (dBFS) and Mmax (the loudest 400 ms, BS.1770 K-weighted, LUFS);
//  - direct/late: the energy of the first 60 ms against 60 ms-1.5 s (dB): close shots are mostly direct sound;
//  - late level: the K-weighted loudness of 0.2-0.6 s after the shot against Mmax (dB): how loud the "tail" is;
//  - low end: the share of the first 150 ms below 150 Hz (%): the chest thump of a close shot.
// Usage: node gun_mix.js before|after [outdoor|indoor]   (reads the manifest for "before", processed sets for "after")
'use strict';
const fs = require('fs'), path = require('path'), cp = require('child_process');
const ffmpeg = 'D:/DV-tools/ffmpeg/bin/ffmpeg.exe', SR = 48000;
const mode = process.argv[2] || 'before', where = process.argv[3] || 'outdoor';
const wt = path.resolve(__dirname, '../..');
const man = JSON.parse(fs.readFileSync(path.join(wt, 'Assets/_Project/Audio/Rework2/sound_manifest.json'), 'utf8'));
const P = 'D:/DV-assets/audio/processed';
const MASTER = 0.8;
const TAIL_OUT = +(process.env.TAIL_OUT || 0.89), TAIL_IN = +(process.env.TAIL_IN || 0.78);   // GunSound.TailOut, TailIn (tail files at -12 dBFS)
const guns = [ // ctx, mech delay, mech gain, punch gain, GunSound Profile.gain (the rank)
  ['shotgun', 0, 0, 0.7, 1.0], ['deagle', 0.03, 0.35, 0.65, 0.94], ['revolver', 0, 0.3, 0.5, 0.84], ['rifle', 0.025, 0.3, 0.85, 0.75], ['pistol', 0.02, 0.3, 0.4, 0.63], ['smg', 0.015, 0.3, 0.35, 0.56]];
function dec(f) { const b = cp.execFileSync(ffmpeg, ['-v', 'error', '-i', f, '-ac', '1', '-ar', String(SR), '-f', 'f32le', '-'], { maxBuffer: 1 << 30 }); return new Float32Array(b.buffer, b.byteOffset, b.byteLength / 4); }
const entry = (k) => man.entries.find((e) => e.key === k);
const clipsOf = (k) => entry(k).clips.map((c) => path.join(wt, c.path));
const gainOf = (k) => Math.pow(10, (entry(k).volumeDb || 0) / 20);
const setFiles = (s) => fs.readdirSync(path.join(P, s)).filter((f) => f.endsWith('.wav')).map((f) => path.join(P, s, f));
function biquad(x, b, a) { const y = new Float64Array(x.length); let x1 = 0, x2 = 0, y1 = 0, y2 = 0; for (let i = 0; i < x.length; i++) { const v = b[0] * x[i] + b[1] * x1 + b[2] * x2 - a[1] * y1 - a[2] * y2; x2 = x1; x1 = x[i]; y2 = y1; y1 = v; y[i] = v; } return y; }
function kw(x) {
  let G = 4, Q = Math.SQRT1_2, fc = 1500, A = Math.pow(10, G / 40), w0 = 2 * Math.PI * fc / SR, al = Math.sin(w0) / (2 * Q), c = Math.cos(w0);
  let b0 = A * ((A + 1) + (A - 1) * c + 2 * Math.sqrt(A) * al), b1 = -2 * A * ((A - 1) + (A + 1) * c), b2 = A * ((A + 1) + (A - 1) * c - 2 * Math.sqrt(A) * al);
  let a0 = (A + 1) - (A - 1) * c + 2 * Math.sqrt(A) * al, a1 = 2 * ((A - 1) - (A + 1) * c), a2 = (A + 1) - (A - 1) * c - 2 * Math.sqrt(A) * al;
  let y = biquad(x, [b0 / a0, b1 / a0, b2 / a0], [1, a1 / a0, a2 / a0]);
  fc = 38; Q = 0.5; w0 = 2 * Math.PI * fc / SR; al = Math.sin(w0) / (2 * Q); c = Math.cos(w0);
  b0 = (1 + c) / 2; b1 = -(1 + c); b2 = (1 + c) / 2; a0 = 1 + al; a1 = -2 * c; a2 = 1 - al;
  return biquad(y, [b0 / a0, b1 / a0, b2 / a0], [1, a1 / a0, a2 / a0]);
}
function lp(x, fc) { const w0 = 2 * Math.PI * fc / SR, al = Math.sin(w0) / (2 * Math.SQRT1_2), c = Math.cos(w0); const b = [(1 - c) / 2, 1 - c, (1 - c) / 2], a0 = 1 + al; return biquad(biquad(x, b.map((v) => v / a0), [1, -2 * c / a0, (1 - al) / a0]), b.map((v) => v / a0), [1, -2 * c / a0, (1 - al) / a0]); }
const L = (z) => -0.691 + 10 * Math.log10(Math.max(z, 1e-12));
function measure(mix) {
  const k = kw(mix), blk = Math.round(0.4 * SR);
  let mmax = -200; for (let s = 0; s + blk <= k.length; s += Math.round(0.01 * SR)) { let z = 0; for (let i = s; i < s + blk; i++) z += k[i] * k[i]; mmax = Math.max(mmax, L(z / blk)); }
  let late = 0; for (let i = Math.round(0.2 * SR); i < Math.round(0.6 * SR) && i < k.length; i++) late += k[i] * k[i]; const lateL = L(late / blk);
  let pk = 0; for (const v of mix) pk = Math.max(pk, Math.abs(v));
  let d = 0, l = 0; for (let i = 0; i < mix.length; i++) { const e = mix[i] * mix[i]; if (i < 0.06 * SR) d += e; else if (i < 1.5 * SR) l += e; }
  const low = lp(mix.subarray(0, Math.round(0.15 * SR)), 150); let el = 0, ea = 0; for (let i = 0; i < low.length; i++) { el += low[i] * low[i]; ea += mix[i] * mix[i]; }
  return { peak: 20 * Math.log10(pk), mmax, dr: 10 * Math.log10(d / Math.max(l, 1e-12)), late: lateL - mmax, low: 100 * el / ea };
}
// rework 2 as shipped (97116fdf): its report sets and gains, its tail sets (the AKM 55 m and the catacomb burst left out)
const OLD = { shotgun: ['shot_shotgun12', -1.6, 'tail_out_shotgun', 'tail_in_shotgun'], deagle: ['shot_magnum50', -3.0, 'tail_out_magnum', 'tail_in_handgun'], revolver: ['shot_revolver357', -6.3, 'tail_out_magnum', 'tail_in_handgun'], rifle: ['shot_ak47', 0, 'tail_out_rifle', 'tail_in_rifle'], pistol: ['shot_glock', -5.2, 'tail_out_handgun', 'tail_in_handgun'], smg: ['shot_uzi', -2.2, 'tail_out_handgun', 'tail_in_handgun'] };
const oldFiles = (s) => setFiles(s).filter((f) => !/tail_out_rifle_01|tail_in_rifle_02/.test(f));
const rows = [];
for (const [ctx, mechDelay, mechGain, punchGain, rank] of guns) {
  const reports = mode === 'before' ? oldFiles(OLD[ctx][0]).filter((f) => new RegExp(OLD[ctx][0] + '_0[1-8]').test(f)) : clipsOf('shot_' + ctx), acc = [];
  const takes = Math.min(+(process.env.TAKES || 3), reports.length);
  for (let t = 0; t < takes; t++) {
    const mix = new Float64Array(Math.round(2.0 * SR)), tailOnly = new Float64Array(mix.length);
    let tailing = false;
    const addAt = (x, g, at) => { const o = Math.round(at * SR); for (let i = 0; i < x.length && o + i < mix.length; i++) { mix[o + i] += x[i] * g; if (tailing) tailOnly[o + i] += x[i] * g; } };
    const rep = dec(reports[t]);
    const tailKey = (where === 'indoor' ? 'tail_in_' : 'tail_out_') + ctx;
    if (mode === 'before') {
      addAt(rep, Math.pow(10, OLD[ctx][1] / 20) * MASTER, 0);
      if (mechGain > 0) addAt(dec(clipsOf('mech_' + ctx)[0]), mechGain * MASTER, mechDelay);
      const of = oldFiles(where === 'indoor' ? OLD[ctx][3] : OLD[ctx][2]);
      tailing = true; addAt(dec(of[t % of.length]), (where === 'indoor' ? 0.8 : 0.6) * MASTER, 0); tailing = false;
    } else {
      const repVol = Math.min(1, gainOf('shot_' + ctx) * 1.25 * MASTER);
      addAt(rep, repVol, 0);
      // GunSound.Punch: take N's own low end, at the report's volume
      const n = reports[t].match(/_(\d+)\.wav$/)[1];
      addAt(dec(path.join(P, 'punch_' + ctx, 'punch_' + ctx + '_' + n + '.wav')), repVol, 0);
      if (mechGain > 0) addAt(dec(clipsOf('mech_' + ctx)[0]), mechGain * 1.5 * MASTER, mechDelay);
      const tf = setFiles(where === 'indoor' ? 'tail_in_room' : 'tail_out_near');
      // the new tails start 80-100 ms after the shot in their recordings: they are placed where they were cut
      tailing = true; addAt(dec(tf[t % tf.length]), (where === 'indoor' ? TAIL_IN : TAIL_OUT) * rank * MASTER, where === 'indoor' ? 0.05 : 0.09); tailing = false;
    }
    const m0 = measure(mix); let et = 0, ed = 0; for (let i = 0; i < mix.length; i++) { et += tailOnly[i] * tailOnly[i]; const d = mix[i] - tailOnly[i]; ed += d * d; } m0.tail = 10 * Math.log10(et / ed); acc.push(m0);
    if (process.env.WRITE && t === 0) { const f = Buffer.alloc(mix.length * 4); for (let i = 0; i < mix.length; i++) f.writeFloatLE(Math.max(-1, Math.min(1, mix[i])), i * 4); cp.execFileSync(ffmpeg, ['-v', 'error', '-y', '-f', 'f32le', '-ar', String(SR), '-ac', '1', '-i', '-', '-c:a', 'pcm_s16le', path.join(process.env.WRITE, `${mode}_${where}_${ctx}.wav`)], { input: f }); }
  }
  const avg = (f) => acc.reduce((s, m) => s + m[f], 0) / acc.length;
  rows.push({ gun: ctx, peak: avg('peak'), mmax: avg('mmax'), dr: avg('dr'), late: avg('late'), low: avg('low'), tail: avg('tail'), lowMin: Math.min(...acc.map((m) => m.low)), tailMax: Math.max(...acc.map((m) => m.tail)) });
}
console.log(`# ${mode}, ${where}: the player's own shot as GunSound plays it (mean of 3 takes)`);
console.log('gun        peak dBFS  Mmax LUFS  direct/late dB  tail 0.2-0.6 s vs Mmax  low<150Hz first 150 ms  tail energy vs the dry shot');
for (const r of rows) console.log(`${r.gun.padEnd(10)} ${r.peak.toFixed(1).padStart(8)}  ${r.mmax.toFixed(1).padStart(9)}  ${r.dr.toFixed(1).padStart(14)}  ${r.late.toFixed(1).padStart(22)}  ${r.low.toFixed(1).padStart(8)}%  ${r.tail.toFixed(1).padStart(8)} dB   (worst take: low ${r.lowMin.toFixed(1)}%, tail ${r.tailMax.toFixed(1)} dB)`);

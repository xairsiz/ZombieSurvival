// Rework 3: finds takes in a recording and writes process.js jobs for them.
//  - steps: a take starts 20 ms before each footstep's onset and lasts `len` seconds (default 0.5);
//  - voices ("until silence"): a take runs from its onset until the level stays 40 dB under the take's peak for
//    150 ms, at most `maxLen` seconds.
// Takes are ranked by peak and the loudest `max` are kept (at least `minGap` seconds apart), in time order.
// Usage: node slice.js <spec.json> <jobs-out.json>
//   spec: [{ "src": "...", "set": "step_asphalt", "max": 6, "mode": "step"|"voice", "len": 0.5, "maxLen": 3,
//            "from": 0, "to": 1e9, "family": "step", "highpass": 60, "lowpass": 0, "filter": "<ffmpeg -af chain>",
//            "note": "..." }]
'use strict';
const fs = require('fs'), path = require('path'), cp = require('child_process');
const ffmpeg = 'D:/DV-tools/ffmpeg/bin/ffmpeg.exe';
const SR = 48000;
const [specFile, jobsOut] = process.argv.slice(2);
const spec = JSON.parse(fs.readFileSync(specFile, 'utf8'));
const counters = {};
const jobs = [];
function decode(file) {
  const b = cp.execFileSync(ffmpeg, ['-v', 'error', '-i', file, '-ac', '1', '-ar', String(SR), '-f', 'f32le', '-'], { maxBuffer: 2 ** 31 });
  return new Float32Array(b.buffer, b.byteOffset, b.byteLength / 4);
}
for (const s of spec) {
  const x = decode(s.src);
  const B = Math.round(0.005 * SR), nb = Math.floor(x.length / B);
  const env = new Float32Array(nb);
  for (let b = 0; b < nb; b++) { let m = 0; for (let i = b * B; i < (b + 1) * B; i++) m = Math.max(m, Math.abs(x[i])); env[b] = m; }
  const filePeak = env.reduce((a, v) => Math.max(a, v), 0);
  const from = Math.floor((s.from || 0) / 0.005), to = Math.min(nb, Math.floor((s.to || 1e9) / 0.005));
  const cands = [];
  if (s.mode === 'segments') {
    // voices that swell: every stretch louder than 30 dB under the file's peak, with gaps under 150 ms bridged
    const thr = filePeak * Math.pow(10, -(s.floorDb || 30) / 20);
    let a = -1, quiet = 0;
    const segs = [];
    for (let b = from; b <= to; b++) {
      const loud = b < to && env[b] > thr;
      if (loud) { if (a < 0) a = b; quiet = 0; }
      else if (a >= 0 && ++quiet >= 30) { segs.push([a, b - quiet]); a = -1; quiet = 0; }
    }
    if (a >= 0) segs.push([a, to - 1]);
    const picked = [];
    for (const [s0, s1] of segs) {
      const len = (s1 - s0 + 1) * 0.005;
      if (len < (s.minLen || 0.3)) continue;
      let pk = 0; for (let k = s0; k <= s1; k++) pk = Math.max(pk, env[k]);
      picked.push({ s0, s1: Math.min(s1, s0 + Math.round((s.maxLen || 3) / 0.005)), pk });
    }
    picked.sort((p, q) => q.pk - p.pk);
    const keep = picked.slice(0, s.max || 6).sort((p, q) => p.s0 - q.s0);
    for (const c of keep) {
      counters[s.set] = (counters[s.set] || 0) + 1;
      const n = String(counters[s.set]).padStart(2, '0');
      const start = Math.max(0, c.s0 * 0.005 - 0.03), end = Math.min(x.length / SR, c.s1 * 0.005 + 0.08);
      jobs.push({ src: s.src, out: `D:/DV-assets/audio/processed/${s.set}/${s.set}_${n}.wav`, start: +start.toFixed(3), end: +end.toFixed(3), family: s.family || 'voice', trim: true, highpass: s.highpass || 0, lowpass: s.lowpass || 0, fadeIn: 0.005, fadeOut: 0.08, filter: s.filter || null, note: (s.note || '') + ` take at ${(c.s0 * 0.005).toFixed(2)}-${(c.s1 * 0.005).toFixed(2)} s` });
    }
    console.log(`${path.basename(s.src)} -> ${s.set}: ${keep.length} of ${segs.length} segments`);
    continue;
  }
  // an onset: the 5 ms peak jumps 12 dB over the median of the previous 150 ms and is within 24 dB of the file peak
  for (let b = Math.max(from, 30); b < to; b++) {
    if (env[b] < filePeak * Math.pow(10, -(s.floorDb || 24) / 20)) continue;
    const prev = Array.from(env.slice(b - 30, b)).sort((p, q) => p - q)[15];
    if (env[b] < prev * 4) continue;
    // the take's peak within the next 60 ms
    let pk = 0; for (let k = b; k < Math.min(nb, b + 12); k++) pk = Math.max(pk, env[k]);
    cands.push({ b, pk });
  }
  // keep the loudest, at least minGap apart
  const gap = (s.minGap || (s.mode === 'voice' ? 1.0 : 0.3)) / 0.005;
  const chosen = [];
  for (const c of cands.sort((p, q) => q.pk - p.pk)) {
    if (chosen.some((o) => Math.abs(o.b - c.b) < gap)) continue;
    chosen.push(c);
    if (chosen.length >= (s.max || 6)) break;
  }
  chosen.sort((p, q) => p.b - q.b);
  for (const c of chosen) {
    const start = Math.max(0, c.b * 0.005 - 0.02);
    let end;
    if (s.mode === 'voice') {
      const thr = c.pk * 0.01, maxB = Math.min(nb, c.b + Math.round((s.maxLen || 3) / 0.005));
      let quiet = 0, e = c.b;
      for (let k = c.b; k < maxB; k++) { if (env[k] < thr) { quiet++; if (quiet >= 30) { e = k - 30; break; } } else { quiet = 0; e = k; } }
      end = Math.min(x.length / SR, (e + 6) * 0.005 + 0.05);
      if (end - start < (s.minLen || 0.25)) continue;
    } else end = start + (s.len || 0.5);
    counters[s.set] = (counters[s.set] || 0) + 1;
    const n = String(counters[s.set]).padStart(2, '0');
    jobs.push({
      src: s.src, out: `D:/DV-assets/audio/processed/${s.set}/${s.set}_${n}.wav`, start: +start.toFixed(3), end: +end.toFixed(3),
      family: s.family || (s.mode === 'voice' ? 'voice' : 'step'), trim: true, highpass: s.highpass || 0, lowpass: s.lowpass || 0,
      fadeIn: 0.003, fadeOut: s.mode === 'voice' ? 0.06 : 0.04, filter: s.filter || null, note: (s.note || '') + ` take at ${(c.b * 0.005).toFixed(2)} s`,
    });
  }
  console.log(`${path.basename(s.src)} -> ${s.set}: ${chosen.length} of ${cands.length} onsets`);
}
fs.writeFileSync(jobsOut, JSON.stringify(jobs, null, 1));
console.log(jobs.length + ' jobs');

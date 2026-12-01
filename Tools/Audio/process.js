// Cuts, cleans and levels recordings for the game, consistently for every stream helper.
// Usage: node process.js <jobs.json>
// jobs.json: [{ "src": "D:/.../x.ogg", "out": "D:/DV-assets/audio/processed/<event>/<event>_01.wav",
//   "start": 0.0, "end": 1.2,            // seconds in the source (end optional = to the end)
//   "family": "gun|impact|voice|foley|step|bed|spot|music|ui|engine",   // sets the level target (see TARGETS)
//   "stereo": false,                      // keep two channels (beds, music); default mono
//   "loop": 0,                            // >0: make a seamless loop with this crossfade (s)
//   "trim": true,                         // cut leading/trailing silence below -50 dB of the clip's peak
//   "highpass": 0, "lowpass": 0,          // optional filters in Hz (remove rumble/hiss), 0 = off
//   "fadeIn": 0.003, "fadeOut": 0.03,     // seconds
//   "gainDb": null }]                     // override the computed gain
// Output: 48 kHz 16-bit WAV; prints the measured result of every file; writes <jobs>.result.json.
const fs = require('fs'), path = require('path'), cp = require('child_process');
const ffmpeg = 'D:/DV-tools/ffmpeg/bin/ffmpeg.exe', SR = 48000;
// level targets: "mmax" = max momentary loudness (400 ms, BS.1770) for one-shots; "int" = integrated for loops/beds.
const TARGETS = {
  gun: { peak: -1 },                       // gunshots: peak-normalised, the loudness follows the recording
  tail: { peak: -12 },                     // rework 3: gun tails sit 11 dB under the reports in the files (AudioTests)
  impact: { mmax: -16, peak: -1 }, foley: { mmax: -18, peak: -1 }, voice: { mmax: -16, peak: -1 },
  step: { mmax: -20, peak: -1 }, spot: { mmax: -20, peak: -1 }, ui: { mmax: -22, peak: -3 },
  music: { mmax: -16, peak: -1 }, bed: { int: -24, peak: -3 }, engine: { int: -18, peak: -1 },
};
// rework 3: an optional ffmpeg filter chain ("filter" in a job) runs on the cut segment, before levelling: the zombie
// voices' processing (pitch and formant shift, rasp, strain) is a documented chain per take, not hand edits
function decode(file, ch, start, end, filter) {
  const pre = start != null ? ['-ss', String(start), ...(end ? ['-to', String(end)] : [])] : [];
  const af = filter ? ['-af', filter] : [];
  const b = cp.execFileSync(ffmpeg, ['-v', 'error', ...pre, '-i', file, ...af, '-ac', String(ch), '-ar', String(SR), '-f', 'f32le', '-'], { maxBuffer: 2 ** 31 });
  const f = new Float32Array(b.buffer, b.byteOffset, b.byteLength / 4); const n = Math.floor(f.length / ch);
  const c = []; for (let k = 0; k < ch; k++) { const a = new Float32Array(n); for (let i = 0; i < n; i++) a[i] = f[i * ch + k]; c.push(a); } return c;
}
function encode(chans, out) {
  const n = chans[0].length, ch = chans.length, buf = Buffer.alloc(n * ch * 4);
  for (let i = 0; i < n; i++) for (let k = 0; k < ch; k++) buf.writeFloatLE(chans[k][i], (i * ch + k) * 4);
  fs.mkdirSync(path.dirname(out), { recursive: true });
  cp.execFileSync(ffmpeg, ['-v', 'error', '-y', '-f', 'f32le', '-ar', String(SR), '-ac', String(ch), '-i', '-', '-c:a', 'pcm_s16le', out], { input: buf, maxBuffer: 2 ** 31 });
}
function biquad(x, b, a) { let x1 = 0, x2 = 0, y1 = 0, y2 = 0; for (let i = 0; i < x.length; i++) { const v = b[0] * x[i] + b[1] * x1 + b[2] * x2 - a[1] * y1 - a[2] * y2; x2 = x1; x1 = x[i]; y2 = y1; y1 = v; x[i] = v; } }
function filt(x, type, fc, Q = 0.7071) {
  const w = 2 * Math.PI * fc / SR, al = Math.sin(w) / (2 * Q), c = Math.cos(w); let b, a;
  if (type === 'hp') { b = [(1 + c) / 2, -(1 + c), (1 + c) / 2]; } else { b = [(1 - c) / 2, 1 - c, (1 - c) / 2]; }
  a = [1 + al, -2 * c, 1 - al]; biquad(x, b.map(v => v / a[0]), [1, a[1] / a[0], a[2] / a[0]]);
}
function kw(x) {
  const y = Float64Array.from(x);
  let A = Math.pow(10, 4 / 40), w0 = 2 * Math.PI * 1500 / SR, al = Math.sin(w0) / (2 / Math.sqrt(2)), c = Math.cos(w0);
  let a0 = (A + 1) - (A - 1) * c + 2 * Math.sqrt(A) * al;
  biquad(y, [A * ((A + 1) + (A - 1) * c + 2 * Math.sqrt(A) * al) / a0, -2 * A * ((A - 1) + (A + 1) * c) / a0, A * ((A + 1) + (A - 1) * c - 2 * Math.sqrt(A) * al) / a0], [1, 2 * ((A - 1) - (A + 1) * c) / a0, ((A + 1) - (A - 1) * c - 2 * Math.sqrt(A) * al) / a0]);
  w0 = 2 * Math.PI * 38 / SR; al = Math.sin(w0) / (2 * 0.5); c = Math.cos(w0); a0 = 1 + al;
  biquad(y, [(1 + c) / 2 / a0, -(1 + c) / a0, (1 + c) / 2 / a0], [1, -2 * c / a0, (1 - al) / a0]);
  return y;
}
function loud(chans) {
  const k = chans.map(kw), n = chans[0].length, blk = Math.round(0.4 * SR), hop = Math.round(0.1 * SR), L = z => -0.691 + 10 * Math.log10(Math.max(z, 1e-12));
  if (n < blk) { let z = 0; for (const y of k) { let s = 0; for (let i = 0; i < n; i++) s += y[i] * y[i]; z += s / Math.max(1, n); } return { int: L(z), mmax: L(z) }; }
  const bl = []; for (let s = 0; s + blk <= n; s += hop) { let z = 0; for (const y of k) { let a = 0; for (let i = s; i < s + blk; i++) a += y[i] * y[i]; z += a / blk; } bl.push(z); }
  const mmax = Math.max(...bl.map(L)), abs = bl.filter(z => L(z) > -70); if (!abs.length) return { int: -70, mmax };
  const rel = L(abs.reduce((a, b) => a + b, 0) / abs.length) - 10, g = abs.filter(z => L(z) > rel);
  return { int: L(g.reduce((a, b) => a + b, 0) / g.length), mmax };
}
const peakOf = ch => { let p = 0; for (const c of ch) for (const v of c) p = Math.max(p, Math.abs(v)); return p; };
const db = v => 20 * Math.log10(Math.max(v, 1e-9));
const jobsFile = process.argv[2], jobs = JSON.parse(fs.readFileSync(jobsFile, 'utf8')), results = [];
for (const j of jobs) {
  try {
    const ch = j.stereo ? 2 : 1, T = TARGETS[j.family]; if (!T) throw new Error('unknown family ' + j.family);
    let c = j.filter ? decode(j.src, ch, j.start || 0, j.end, j.filter) : decode(j.src, ch);
    const s0 = j.filter ? 0 : Math.max(0, Math.round((j.start || 0) * SR)), s1 = j.filter ? c[0].length : Math.min(c[0].length, j.end ? Math.round(j.end * SR) : c[0].length);
    c = c.map(a => Float32Array.from(a.subarray(s0, s1 + (j.loop ? Math.round(j.loop * SR) : 0))));
    for (const a of c) { if (j.highpass) { filt(a, 'hp', j.highpass); filt(a, 'hp', j.highpass); } if (j.lowpass) { filt(a, 'lp', j.lowpass); filt(a, 'lp', j.lowpass); } }
    // DC
    for (const a of c) { let m = 0; for (const v of a) m += v; m /= a.length; for (let i = 0; i < a.length; i++) a[i] -= m; }
    if (j.loop) {
      const xf = Math.round(j.loop * SR), n = c[0].length - xf;
      c = c.map(a => { const o = Float32Array.from(a.subarray(0, n)); for (let i = 0; i < xf; i++) { const t = i / xf; o[i] = a[n + i] * Math.cos(t * Math.PI / 2) + a[i] * Math.sin(t * Math.PI / 2); } return o; });
    } else if (j.trim !== false) {
      const pk = peakOf(c), th = pk * Math.pow(10, -50 / 20), n = c[0].length; let a0 = 0, a1 = n - 1;
      const loudAt = i => c.some(a => Math.abs(a[i]) > th);
      while (a0 < n && !loudAt(a0)) a0++; while (a1 > a0 && !loudAt(a1)) a1--;
      a0 = Math.max(0, a0 - Math.round(0.002 * SR)); a1 = Math.min(n - 1, a1 + Math.round(0.02 * SR));
      c = c.map(a => Float32Array.from(a.subarray(a0, a1 + 1)));
      const fi = Math.round((j.fadeIn ?? 0.003) * SR), fo = Math.round((j.fadeOut ?? 0.03) * SR), m = c[0].length;
      for (const a of c) { for (let i = 0; i < Math.min(fi, m); i++) a[i] *= i / fi; for (let i = 0; i < Math.min(fo, m); i++) a[m - 1 - i] *= i / fo; }
    }
    const before = loud(c), pk = peakOf(c);
    let gain;
    if (j.gainDb != null) gain = j.gainDb;
    else if (T.int != null) gain = T.int - before.int;
    else if (T.mmax != null) gain = T.mmax - before.mmax;
    else gain = T.peak - db(pk);
    let limited = false;
    if (db(pk) + gain > T.peak) { gain = T.peak - db(pk); limited = true; }
    const k = Math.pow(10, gain / 20); for (const a of c) for (let i = 0; i < a.length; i++) a[i] *= k;
    encode(c, j.out);
    const after = loud(c);
    const r = { out: j.out, src: j.src, family: j.family, dur: +(c[0].length / SR).toFixed(3), gainDb: +gain.toFixed(1), peakLimited: limited, peakDb: +(db(peakOf(c))).toFixed(1), mmax: +after.mmax.toFixed(1), int: +after.int.toFixed(1) };
    results.push(r);
    console.log(`${path.basename(j.out)}\t${r.dur}s\tgain ${r.gainDb}${limited ? ' (peak-limited)' : ''}\tpk ${r.peakDb}\tMmax ${r.mmax}\tI ${r.int}`);
  } catch (e) { console.log(`ERROR ${j.out}: ${e.message}`); results.push({ out: j.out, error: e.message }); }
}
fs.writeFileSync(jobsFile.replace(/\.json$/, '') + '.result.json', JSON.stringify(results, null, 1));

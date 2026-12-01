// Measures audio files: duration, sample peak, BS.1770 loudness (integrated, max momentary), spectral centroid,
// spectral flatness, tonality (peak bin over median of the long-term spectrum), decay (-40 dB after the peak).
// Usage: node measure.js [--json out.json] [--ffmpeg path] files-or-dirs...
const fs = require('fs'), path = require('path'), cp = require('child_process');
let args = process.argv.slice(2), jsonOut = null, ffmpeg = 'D:/DV-tools/ffmpeg/bin/ffmpeg.exe', ffprobe = 'D:/DV-tools/ffmpeg/bin/ffprobe.exe';
const files = [];
for (let i = 0; i < args.length; i++) {
  if (args[i] === '--json') jsonOut = args[++i];
  else if (args[i] === '--ffmpeg') ffmpeg = args[++i];
  else {
    const p = args[i];
    if (fs.statSync(p).isDirectory()) walk(p); else files.push(p);
  }
}
function walk(d) {
  for (const e of fs.readdirSync(d, { withFileTypes: true })) {
    const p = path.join(d, e.name);
    if (e.isDirectory()) walk(p);
    else if (/\.(wav|ogg|mp3|flac|aif|aiff)$/i.test(e.name)) files.push(p);
  }
}
const SR = 48000;
function decode(file) {
  const ch = parseInt(cp.execFileSync(ffprobe, ['-v', 'error', '-select_streams', 'a:0', '-show_entries', 'stream=channels', '-of', 'csv=p=0', file]).toString().trim()) || 1;
  const nch = Math.min(ch, 2);
  const buf = cp.execFileSync(ffmpeg, ['-v', 'error', '-i', file, '-ac', String(nch), '-ar', String(SR), '-f', 'f32le', '-'], { maxBuffer: 1 << 30 });
  const f = new Float32Array(buf.buffer, buf.byteOffset, buf.byteLength / 4);
  const n = Math.floor(f.length / nch);
  const chans = [];
  for (let c = 0; c < nch; c++) { const a = new Float32Array(n); for (let i = 0; i < n; i++) a[i] = f[i * nch + c]; chans.push(a); }
  return chans;
}
// K-weighting biquads (BS.1770) from the analogue prototypes, as pyloudnorm does
function biquad(b, a, x) {
  const y = new Float64Array(x.length); let x1 = 0, x2 = 0, y1 = 0, y2 = 0;
  for (let i = 0; i < x.length; i++) { const v = b[0] * x[i] + b[1] * x1 + b[2] * x2 - a[1] * y1 - a[2] * y2; x2 = x1; x1 = x[i]; y2 = y1; y1 = v; y[i] = v; }
  return y;
}
function kweight(x) {
  // high shelf
  let G = 4.0, Q = 1 / Math.sqrt(2), fc = 1500.0, fs = SR;
  let A = Math.pow(10, G / 40), w0 = 2 * Math.PI * fc / fs, alpha = Math.sin(w0) / (2 * Q);
  let b0 = A * ((A + 1) + (A - 1) * Math.cos(w0) + 2 * Math.sqrt(A) * alpha), b1 = -2 * A * ((A - 1) + (A + 1) * Math.cos(w0)), b2 = A * ((A + 1) + (A - 1) * Math.cos(w0) - 2 * Math.sqrt(A) * alpha);
  let a0 = (A + 1) - (A - 1) * Math.cos(w0) + 2 * Math.sqrt(A) * alpha, a1 = 2 * ((A - 1) - (A + 1) * Math.cos(w0)), a2 = (A + 1) - (A - 1) * Math.cos(w0) - 2 * Math.sqrt(A) * alpha;
  let y = biquad([b0 / a0, b1 / a0, b2 / a0], [1, a1 / a0, a2 / a0], x);
  // high pass
  fc = 38.0; Q = 0.5; w0 = 2 * Math.PI * fc / fs; alpha = Math.sin(w0) / (2 * Q);
  b0 = (1 + Math.cos(w0)) / 2; b1 = -(1 + Math.cos(w0)); b2 = (1 + Math.cos(w0)) / 2;
  a0 = 1 + alpha; a1 = -2 * Math.cos(w0); a2 = 1 - alpha;
  return biquad([b0 / a0, b1 / a0, b2 / a0], [1, a1 / a0, a2 / a0], y);
}
function loudness(chans) {
  const n = chans[0].length, kw = chans.map(kweight);
  const blk = Math.round(0.4 * SR), hop = Math.round(0.1 * SR);
  const L = z => -0.691 + 10 * Math.log10(Math.max(z, 1e-12));
  const blocks = [];
  if (n < blk) {
    let z = 0; for (const k of kw) { let s = 0; for (let i = 0; i < n; i++) s += k[i] * k[i]; z += s / Math.max(1, n); }
    return { integrated: L(z), momentaryMax: L(z) };
  }
  for (let s = 0; s + blk <= n; s += hop) {
    let z = 0; for (const k of kw) { let a = 0; for (let i = s; i < s + blk; i++) a += k[i] * k[i]; z += a / blk; }
    blocks.push(z);
  }
  const mmax = Math.max(...blocks.map(L));
  const abs = blocks.filter(z => L(z) > -70);
  if (!abs.length) return { integrated: -70, momentaryMax: mmax };
  const rel = L(abs.reduce((a, b) => a + b, 0) / abs.length) - 10;
  const g = abs.filter(z => L(z) > rel);
  return { integrated: L(g.reduce((a, b) => a + b, 0) / g.length), momentaryMax: mmax };
}
function fft(re, im) {
  const n = re.length;
  for (let i = 1, j = 0; i < n; i++) { let bit = n >> 1; for (; j & bit; bit >>= 1) j ^= bit; j ^= bit; if (i < j) { [re[i], re[j]] = [re[j], re[i]]; [im[i], im[j]] = [im[j], im[i]]; } }
  for (let len = 2; len <= n; len <<= 1) {
    const ang = -2 * Math.PI / len, wr = Math.cos(ang), wi = Math.sin(ang);
    for (let i = 0; i < n; i += len) {
      let cr = 1, ci = 0;
      for (let k = 0; k < len / 2; k++) {
        const ur = re[i + k], ui = im[i + k], vr = re[i + k + len / 2] * cr - im[i + k + len / 2] * ci, vi = re[i + k + len / 2] * ci + im[i + k + len / 2] * cr;
        re[i + k] = ur + vr; im[i + k] = ui + vi; re[i + k + len / 2] = ur - vr; im[i + k + len / 2] = ui - vi;
        const t = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = t;
      }
    }
  }
}
function spectral(mono) {
  const N = 2048, hop = 1024, win = new Float64Array(N);
  for (let i = 0; i < N; i++) win[i] = 0.5 - 0.5 * Math.cos(2 * Math.PI * i / (N - 1));
  const lt = new Float64Array(N / 2);
  let cNum = 0, cDen = 0, fNum = 0, fDen = 0;
  for (let s = 0; s + N <= Math.max(N, mono.length); s += hop) {
    const re = new Float64Array(N), im = new Float64Array(N);
    for (let i = 0; i < N; i++) re[i] = (mono[s + i] || 0) * win[i];
    fft(re, im);
    let e = 0, num = 0, logSum = 0, lin = 0, cnt = 0;
    for (let k = 1; k < N / 2; k++) {
      const p = re[k] * re[k] + im[k] * im[k]; lt[k] += p; e += p; num += p * k * SR / N;
      logSum += Math.log(p + 1e-20); lin += p; cnt++;
    }
    if (e > 1e-9) { cNum += num; cDen += e; const flat = Math.exp(logSum / cnt) / (lin / cnt); fNum += flat * e; fDen += e; }
    if (mono.length < N) break;
  }
  // tonality: strongest bin of the long-term spectrum (200 Hz - 8 kHz) over the median there, in dB
  const lo = Math.floor(200 * N / SR), hi = Math.floor(8000 * N / SR);
  const band = Array.from(lt.slice(lo, hi)); const sorted = band.slice().sort((a, b) => a - b);
  const med = sorted[Math.floor(sorted.length / 2)] || 1e-20, mx = Math.max(...band), mxk = lo + band.indexOf(mx);
  return { centroid: cDen > 0 ? cNum / cDen : 0, flatness: fDen > 0 ? fNum / fDen : 0, tonalDb: 10 * Math.log10(mx / med), tonalHz: mxk * SR / N };
}
const rows = [];
for (const f of files) {
  try {
    const ch = decode(f);
    const n = ch[0].length;
    const mono = new Float64Array(n); for (const c of ch) for (let i = 0; i < n; i++) mono[i] += c[i] / ch.length;
    let peak = 0, pi = 0; for (const c of ch) for (let i = 0; i < n; i++) { const a = Math.abs(c[i]); if (a > peak) { peak = a; pi = i; } }
    // decay: 10 ms RMS envelope, first time after the peak it stays 40 dB under the peak window
    const w = Math.round(0.01 * SR); let pk = 0; const env = [];
    for (let s = 0; s + w <= n; s += w) { let a = 0; for (let i = s; i < s + w; i++) a += mono[i] * mono[i]; env.push(Math.sqrt(a / w)); }
    for (const e of env) pk = Math.max(pk, e);
    const pkIdx = env.indexOf(pk); let dec = env.length; for (let i = env.length - 1; i > pkIdx; i--) if (env[i] > pk * 0.01) { dec = i + 1; break; }
    const lu = loudness(ch), sp = spectral(mono);
    // crest factor: sample peak over the RMS of the loudest 400 ms (the event, not its silence)
    const bw = Math.min(n, Math.round(0.4 * SR)); let best = 0, acc = 0;
    for (let i = 0; i < n; i++) { acc += mono[i] * mono[i]; if (i >= bw) acc -= mono[i - bw] * mono[i - bw]; if (i >= bw - 1) best = Math.max(best, acc / bw); }
    const rmsDb = 10 * Math.log10(best + 1e-12), peakDb = 20 * Math.log10(peak + 1e-12);
    rows.push({ file: f.split(path.sep).join('/'), ch: ch.length, dur: +(n / SR).toFixed(3), peakDb: +peakDb.toFixed(1), lufs: +lu.integrated.toFixed(1), mMax: +lu.momentaryMax.toFixed(1), crest: +(peakDb - rmsDb).toFixed(1), centroid: Math.round(sp.centroid), flat: +sp.flatness.toFixed(3), tonalDb: +sp.tonalDb.toFixed(1), tonalHz: Math.round(sp.tonalHz), decay40: +((dec - pkIdx) * 0.01).toFixed(2) });
  } catch (e) { rows.push({ file: f, error: String(e.message || e).slice(0, 120) }); }
}
if (jsonOut) fs.writeFileSync(jsonOut, JSON.stringify(rows, null, 1));
for (const r of rows) {
  if (r.error) { console.log(`${r.file}\tERROR ${r.error}`); continue; }
  console.log(`${path.basename(r.file)}\tch${r.ch}\t${r.dur}s\tpk ${r.peakDb}\tI ${r.lufs}\tMmax ${r.mMax}\tcrest ${r.crest}\tcent ${r.centroid}\tflat ${r.flat}\ttonal ${r.tonalDb}dB@${r.tonalHz}\tdecay ${r.decay40}`);
}

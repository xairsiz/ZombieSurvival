// Per-clip measurements of every shipped clip (R17), from measure-all.json, as Credits/audio_measurements.csv:
// clip, set, seconds, sample peak dBFS, integrated LUFS, max momentary LUFS, crest dB, spectral centroid Hz, decay to -40 dB.
// Usage: node measure_csv.js <worktree> <assetsRoot>
const fs = require('fs'), path = require('path');
const wt = process.argv[2] || 'D:/DV-rework2/wt-audio', A = process.argv[3] || 'D:/DV-assets/audio';
const meas = {};
for (const mf of ['measure-all.json', 'measure-extra.json', 'measure-rw3.json'])
  if (fs.existsSync(path.join(A, 'manifest', mf))) for (const r of JSON.parse(fs.readFileSync(path.join(A, 'manifest', mf), 'utf8'))) meas[path.basename(r.file)] = r;
const man = JSON.parse(fs.readFileSync(path.join(wt, 'Assets/_Project/Audio/Rework2/sound_manifest.json'), 'utf8'));
const seen = new Set(), rows = ['clip,set,seconds,peak_dbfs,integrated_lufs,mmax_lufs,crest_db,centroid_hz,decay40_s'];
for (const e of man.entries) for (const c of e.clips) {
  if (!c.path.includes('/Rework2/') || seen.has(c.path)) continue; seen.add(c.path);
  const m = meas[path.basename(c.path)] || {};
  rows.push([c.path.replace('Assets/_Project/Audio/Rework2/', ''), c.path.split('/').slice(-2)[0], m.dur, m.peakDb, m.lufs, m.mMax, m.crest, m.centroid, m.decay40].join(','));
}
fs.writeFileSync(path.join(wt, 'Credits', 'audio_measurements.csv'), rows.join('\n') + '\n');
console.log(`${rows.length - 1} clips`);

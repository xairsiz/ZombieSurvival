// Offline twin of AudioTests.Audio_ClipLoudnessInFamilyRanges: applies the same family ranges to measure-all.json
// for every clip the sound manifest uses, so a failing clip is found before a Unity run.
const fs = require('fs'), path = require('path');
const wt = process.argv[2] || 'D:/DV-rework2/wt-audio', A = process.argv[3] || 'D:/DV-assets/audio';
const man = JSON.parse(fs.readFileSync(path.join(wt, 'Assets/_Project/Audio/Rework2/sound_manifest.json'), 'utf8'));
const meas = {};
for (const mf of ['measure-all.json', 'measure-extra.json'])
  if (fs.existsSync(path.join(A, 'manifest', mf))) for (const r of JSON.parse(fs.readFileSync(path.join(A, 'manifest', mf), 'utf8'))) meas[path.basename(r.file)] = r;
function family(e) {
  const k = e.key;
  if (k.startsWith('shot_')) return 'gun';
  if (k.startsWith('tail_')) return 'tail';
  if (e.bus === 'AmbienceBeds') return 'bed';
  if (e.bus === 'Music') return 'music';
  if (k.startsWith('e39_') || k.startsWith('w212_') || k.startsWith('tyre_') || k === 'wind_car' || k === 'pump_engine' || k === 'car_scrape') return 'engine';
  if (e.bus === 'ZombieVocals' || e.bus === 'PlayerVoice') return 'voice';
  if (k.startsWith('step') || k === 'zombie_step') return 'step';
  if (e.bus === 'UI') return 'ui';
  if (e.bus === 'AmbienceSpots') return 'spot';
  return 'hit';
}
function check(f, m) {
  if (m.peakDb > -0.4) return `peak ${m.peakDb}`;
  const r = { gun: null, tail: null, bed: ['lufs', -38, -20], engine: ['lufs', -30, -14], music: ['mMax', -28, -10], voice: ['mMax', -28, -10], step: ['mMax', -34, -14], ui: ['mMax', -36, -16], spot: ['mMax', -34, -12], hit: ['mMax', -34, -10] }[f];
  if (f === 'gun') return m.peakDb < -2 ? `report peak ${m.peakDb}` : null;
  if (f === 'tail') return m.peakDb > -8 ? `tail peak ${m.peakDb}` : null;
  const v = m[r[0]];
  return v < r[1] || v > r[2] ? `${r[0]} ${v} (range ${r[1]}..${r[2]})` : null;
}
const seen = new Set(); let n = 0, bad = 0;
for (const e of man.entries) for (const c of e.clips) {
  if (!c.path.endsWith('.wav') || seen.has(c.path)) continue; seen.add(c.path);
  const m = meas[path.basename(c.path)]; if (!m) { console.log(`NOT MEASURED ${c.path}`); continue; }
  n++; const why = check(family(e), m); if (why) { bad++; console.log(`${e.key}\t${path.basename(c.path)}\t${family(e)}\t${why}`); }
}
console.log(`${n} clips, ${bad} outside their range`);

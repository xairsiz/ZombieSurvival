// Builds the game's sound manifest from the sourcing helpers' manifests and the key map (rework 2 audio).
// - copies every clip a key uses from D:\DV-assets\audio\processed\<set>\ into Assets/_Project/Audio/Rework2/<set>/
//   (only when the bytes differ) and removes Rework2 clips no key uses;
// - writes Assets/_Project/Audio/Rework2/sound_manifest.json (read by the Unity SoundImporter);
// - writes the licence ledger Assets/_Project/Audio/Rework2/_Ledger/audio_ledger.csv (one row per shipped clip, with the
//   raw source's SHA-256) and Credits/audio.md (every source, CC BY credit lines first);
// - sets each gun report's gain from its measured loudness so the loudness order holds (pump 0, .50 -0.5, .357 -1.5,
//   AK -2.5, Glock -4, machine pistol -5 dB at 400 ms short-term; AUD5).
// Usage: node build_manifest.js <worktree> [assetsRoot]
const fs = require('fs'), path = require('path'), crypto = require('crypto');
const wt = process.argv[2] || 'D:/DV-rework2/wt-audio', A = process.argv[3] || 'D:/DV-assets/audio';
const keymap = require('./keymap.js');
const outDir = path.join(wt, 'Assets/_Project/Audio/Rework2');
const helpers = ['guns', 'vehicles', 'bodies', 'world', 'rw3'];   // rw3: rework 3 audio (steps, gun layers, zombie voices)

// ---- sets from the helper manifests, with their measurements and raw-source records
const sets = {}, measure = {}, fsSources = {}, sonniss = [];
for (const h of helpers) {
  const m = JSON.parse(fs.readFileSync(path.join(A, 'manifest', h + '.json'), 'utf8'));
  for (const [name, s] of Object.entries(m.clipsets || {})) sets[name] = { ...s, helper: h };
  const sj = path.join(A, 'freesound', h, 'sources.jsonl');
  if (fs.existsSync(sj)) for (const l of fs.readFileSync(sj, 'utf8').split(/\r?\n/)) if (l.trim()) { const r = JSON.parse(l); fsSources[r.file] = { ...r, helper: h }; }
}
// our own measurement of every processed clip (measure.js --json measure-all.json processed): R17
for (const mf of ['measure-all.json', 'measure-extra.json', 'measure-rw3.json']) {
  const mAll = path.join(A, 'manifest', mf);
  if (fs.existsSync(mAll)) for (const r of JSON.parse(fs.readFileSync(mAll, 'utf8'))) measure[path.normalize(r.file).toLowerCase()] = r;
}
const sj2 = path.join(A, 'sonniss', 'sources.jsonl');
if (fs.existsSync(sj2)) for (const l of fs.readFileSync(sj2, 'utf8').split(/\r?\n/)) if (l.trim()) sonniss.push(JSON.parse(l));

const sha = f => crypto.createHash('sha256').update(fs.readFileSync(f)).digest('hex');
function clipInfo(setName, c) {
  const s = sets[setName];
  const out = { set: setName, file: c.file, subject: (c.note ? c.note + '. ' : '') + (s.what || ''), rpm: c.rpm || 0 };
  if (c.source === 'sonniss' || (c.url && c.url.includes('sonniss'))) {
    const base = c.src ? String(c.src).split(/[\\/]/).pop() : '';
    const raw = sonniss.find(r => (c.url && r.url === c.url) || r.file === c.src || r.file === base) || {};
    Object.assign(out, { source: c.url || raw.url, author: c.library || raw.library || 'Sonniss GDC bundle', licence: 'Sonniss GDC licence (royalty-free, commercial use, no attribution)', preview: false,
      year: c.year || raw.year, rawSha: c.sha256 || raw.sha256 || '', rawKey: `Sonniss${c.year || raw.year}/individual/${c.library || raw.library}/${c.src || raw.file}` });
  } else {
    const raw = fsSources[c.src] || {};
    const id = c.freesoundId || raw.id;
    const rawFile = raw.helper ? path.join(A, 'freesound', raw.helper, raw.file) : null;
    Object.assign(out, { source: c.url || raw.url || (id ? `https://freesound.org/s/${id}/` : ''), author: c.author || raw.author || '', licence: c.licence || raw.licence || '', preview: true,
      title: (raw.title || '').replace(/ by [^ ]+$/, ''), rawKey: 'freesound:' + id, rawSha: rawFile && fs.existsSync(rawFile) ? sha(rawFile) : '' });
  }
  if (out.subject.length > 300) out.subject = out.subject.slice(0, out.subject.lastIndexOf(' ', 297)) + '...';
  return out;
}

// ---- keys
const entries = [], used = new Map(), problems = [];
for (const [key, o] of Object.entries(keymap)) {
  const e = { key, bus: o.bus, volumeDb: o.db || 0, pitchVar: o.pitch ?? 0.04, volumeVar: o.vvar ?? (o.loop ? 0 : 0.1), maxVoices: o.voices || 4,
    minDistance: o.min ?? 1.5, maxDistance: o.max ?? 40, ignoreCallerPitch: !!o.fixedPitch, context: o.ctx || '', duckDb: o.duck ? o.duck[0] : 0,
    duckRelease: o.duck ? o.duck[1] : 0, loop: !!o.loop, stream: !!o.stream, note: o.note || '', clips: [], layers: [] };
  const picks = [];
  if (o.files) for (const f of o.files) { const sn = f.split('/')[0]; const c = (sets[sn]?.clips || []).find(x => x.file === f); if (c) picks.push([sn, c]); else problems.push(`${key}: ${f} not in the manifests`); }
  else for (const sn of o.sets || []) { if (!sets[sn] || !(sets[sn].clips || []).length) { problems.push(`${key}: set ${sn} has no clips`); continue; } for (const c of sets[sn].clips) if (!(o.exclude || []).includes(c.file)) picks.push([sn, c]); }
  for (const [sn, c] of picks) {
    const src = path.join(A, 'processed', c.file);
    if (!fs.existsSync(src)) { problems.push(`${key}: ${src} missing on disk`); continue; }
    const info = clipInfo(sn, c);
    const rel = `Assets/_Project/Audio/Rework2/${c.file}`;
    used.set(rel, { src, info });
    const meas = measure[path.normalize(src).toLowerCase()] || {};
    e.clips.push({ path: rel, subject: info.subject, source: info.source, author: info.author, licence: info.licence, preview: info.preview, rpm: info.rpm || 0, _mmax: meas.mMax, _peak: meas.peakDb, _lufs: meas.lufs, _cent: meas.centroid, _dur: meas.dur });
  }
  if (o.legacy) e.clips.push({ path: o.legacy, ...o.legacyInfo, preview: false, rpm: 0 });
  for (const l of o.layers || []) e.layers.push({ key: l[0], chance: l[1], delay: l[2], volumeDb: l[3] });
  if (!e.clips.length && !e.layers.length) problems.push(`${key}: NO CLIPS`);
  e._gunRank = o.gunRank;
  entries.push(e);
}
// gun loudness order from the measured 400 ms short-term loudness (Mmax)
const guns = entries.filter(e => e._gunRank !== undefined);
const mean = e => { const v = e.clips.map(c => c._mmax).filter(x => typeof x === 'number'); return v.reduce((a, b) => a + b, 0) / Math.max(1, v.length); };
const pump = guns.find(e => e.key === 'shot_shotgun');
if (pump) {
  for (const g of guns) g.volumeDb = +(g._gunRank - (mean(g) - mean(pump))).toFixed(1);
  const top = Math.max(...guns.map(g => g.volumeDb));
  for (const g of guns) g.volumeDb = +(g.volumeDb - Math.max(0, top)).toFixed(1);
}
// ---- copy clips (only changed bytes), remove unused
let copied = 0;
for (const [rel, u] of used) {
  const dst = path.join(wt, rel);
  fs.mkdirSync(path.dirname(dst), { recursive: true });
  const b = fs.readFileSync(u.src);
  if (!fs.existsSync(dst) || !fs.readFileSync(dst).equals(b)) { fs.writeFileSync(dst, b); copied++; }
}
let removed = 0;
(function walk(d) {
  if (!fs.existsSync(d)) return;
  for (const n of fs.readdirSync(d, { withFileTypes: true })) {
    const p = path.join(d, n.name);
    if (n.isDirectory()) { walk(p); continue; }
    if (!n.name.endsWith('.wav')) continue;
    const rel = path.relative(wt, p).split(path.sep).join('/');
    if (!used.has(rel)) { fs.unlinkSync(p); if (fs.existsSync(p + '.meta')) fs.unlinkSync(p + '.meta'); removed++; }
  }
})(outDir);
// ---- manifest json (without the private measurement fields)
const clean = entries.map(e => { const { _gunRank, ...r } = e; r.clips = r.clips.map(c => { const { _mmax, _peak, _lufs, _cent, _dur, ...x } = c; return x; }); return r; });
fs.mkdirSync(outDir, { recursive: true });
fs.writeFileSync(path.join(outDir, 'sound_manifest.json'), JSON.stringify({ entries: clean }, null, 1));
// ---- ledger
const ledger = ['clip,set,source_key,raw_sha256,author,licence,url,preview,download_date,credit'];
const q = s => '"' + String(s ?? '').replace(/"/g, '""') + '"';
for (const [rel, u] of [...used].sort()) {
  const i = u.info;
  const credit = /CC BY/.test(i.licence) ? `"${i.title || i.set}" by ${i.author} (${i.source}), ${i.licence}` : '';
  ledger.push([rel, i.set, i.rawKey, i.rawSha, i.author, i.licence, i.source, i.preview, '2026-11-30', credit].map(q).join(','));
}
fs.mkdirSync(path.join(outDir, '_Ledger'), { recursive: true });
fs.writeFileSync(path.join(outDir, '_Ledger', 'audio_ledger.csv'), ledger.join('\n') + '\n');
// ---- credits
const bySource = new Map();
for (const [rel, u] of used) { const i = u.info; const k2 = i.source; if (!bySource.has(k2)) bySource.set(k2, { ...i, sets: new Set(), files: [] }); bySource.get(k2).sets.add(i.set); bySource.get(k2).files.push(rel.replace('Assets/_Project/Audio/Rework2/', '')); }
const rows = [...bySource.values()].sort((a, b) => (a.licence + a.author).localeCompare(b.licence + b.author));
const md = ['# Audio credits (rework 2)', '',
  'Every sound the game ships, by source. Made by `Tools/Audio/build_manifest.js`; the per-clip ledger with SHA-256 is `Assets/_Project/Audio/Rework2/_Ledger/audio_ledger.csv`.', '',
  '- **Freesound** sounds are the public HQ previews (no sign-in), flagged `preview` in the manifest: they stand in until the originals are downloaded with the owner\'s sign-in (X31).',
  '- **Sonniss GDC Game Audio Bundle** files came from the bundles\' public per-file mirror (ftpmirror.your.org, Sonniss folders). Sonniss licence: royalty-free, commercial use, no attribution required; no redistribution as sound files; no AI training.',
  '- The menu music (Centurion_of_war, CC0, OpenGameArt) is kept from before rework 2.', '',
  '## Credit lines (CC BY: required)', ''];
for (const r of rows.filter(r => /CC BY/.test(r.licence))) md.push(`- "${r.title || [...r.sets][0]}" by ${r.author}, ${r.source}, licensed ${r.licence} (https://creativecommons.org/licenses/by/${r.licence.split(' ').pop()}/). Used in: ${[...r.sets].join(', ')}.`);
md.push('', '## Every source', '', '| Source | Author | Licence | Preview | Clip sets | Files |', '|---|---|---|---|---|---|');
for (const r of rows) md.push(`| ${r.source} | ${r.author} | ${r.licence} | ${r.preview ? 'yes' : 'no'} | ${[...r.sets].join(', ')} | ${r.files.length} |`);
fs.mkdirSync(path.join(wt, 'Credits'), { recursive: true });
fs.writeFileSync(path.join(wt, 'Credits', 'audio.md'), md.join('\n') + '\n');
// ---- report
console.log(`keys ${entries.length}, clips ${used.size} (copied ${copied}, removed ${removed}), sources ${rows.length}, CC BY sources ${rows.filter(r => /CC BY/.test(r.licence)).length}, Sonniss files ${rows.filter(r => !r.preview && r.licence.startsWith('Sonniss')).length}`);
for (const g of guns) console.log(`gun ${g.key}: mean Mmax ${mean(g).toFixed(1)} LUFS, gain ${g.volumeDb} dB`);
if (problems.length) console.log('PROBLEMS:\n' + problems.join('\n'));

// Rework 3 audio: writes the "rw3" helper manifest (D:/DV-assets/audio/manifest/rw3.json) that build_manifest.js
// reads beside guns/vehicles/bodies/world: one clipset per processed folder made by this stream's jobs (slice.js and
// process.js), each clip with its cut and its raw source (Sonniss single WAV with SHA-256, or Freesound preview with
// licence). Takes removed from a processed folder (rejected by x20.js or hnr.js) are left out.
// Usage: node rw3_sets.js <jobs.json>...
'use strict';
const fs = require('fs'), path = require('path');
const A = 'D:/DV-assets/audio';
const jobs = [];
for (const f of process.argv.slice(2)) jobs.push(...JSON.parse(fs.readFileSync(f, 'utf8')));
const sonniss = [];
for (const f of [path.join(A, 'sonniss/sources.jsonl'), path.join(A, 'sonniss_rw3/sources.jsonl')])
  if (fs.existsSync(f)) for (const l of fs.readFileSync(f, 'utf8').split(/\r?\n/)) if (l.trim()) sonniss.push(JSON.parse(l));
const fsrc = {};
for (const h of ['rw3', 'bodies', 'guns', 'world', 'vehicles']) {
  const f = path.join(A, 'freesound', h, 'sources.jsonl');
  if (fs.existsSync(f)) for (const l of fs.readFileSync(f, 'utf8').split(/\r?\n/)) if (l.trim()) { const r = JSON.parse(l); fsrc[r.file] = r; }
}
// earlier helper clips (punch layers are cut from the shipped gun reports: they carry that report's source)
const older = {};
for (const h of ['guns', 'bodies', 'world', 'vehicles']) {
  const m = JSON.parse(fs.readFileSync(path.join(A, 'manifest', h + '.json'), 'utf8'));
  for (const s of Object.values(m.clipsets || {})) for (const c of s.clips || []) older[c.file.replace(/\\/g, '/')] = c;
}
const SETS = {
  step_asphalt: ['A boot on an asphalt road or a bitmac footway, outdoors: a dry, gritty heel-toe, no ring.', 'Tovusound boots on asphalt (Sonniss GDC 2017, close), Frigus_XIII boots on a surfaced road, kyles shoes on a road; takes that held a tonal line for 100 ms or more (x20.js) left out.'],
  step_pavement: ['A shoe on concrete paving outdoors: a firm, dry, short step with a little grit.', 'florianreichelt steps on concrete and conleec foley steps on a sidewalk (both CC0); ringing takes (x20.js) left out. Joins the InspectorJ concrete takes; the AMBIOSIS takes that rang 120-170 ms were dropped.'],
  step_tile: ['A boot on a tiled floor indoors: a hard click with a short scuff.', 'Nox_Sound mountain boots on tiles (the same boots as the gravel and landing sets) and RutgerMuller steps on tiles; ringing takes left out.'],
  step_mud: ['A boot in wet mud: a soft squelch and suck.', 'Nox_Sound mountain boots in mud and BenDrain steps in mud (CC0); ringing takes left out.'],
  tail_out_near: ['The street around the shooter answering a shot: near reflections and the low roll of the shot, without the shot itself.', 'Pole Position Outdoor Gun Acoustics (Sonniss 2018): an AK47 in a big open area heard 2 m behind the gun and an MP5 on a forest road 10 m behind, cut 80-100 ms after the shot so no distant report is heard; replaces the distant-perspective tails (75 m, over a hill) that made the player\'s own shots sound far away.'],
  tail_in_room: ['A room answering a shot: a short, hard slap that dies in well under a second.', 'Audiobeast London Warehouse (Sonniss 2016): an HK416 in a small room at 5 m and a Remington 870 in a medium warehouse at 10 m, cut after the direct sound and faded by 0.65-0.7 s, for houses instead of whole-warehouse tails.'],
  vx_female_creature: ['A female infected: a ragged, rasping, wet snarl-scream, inhuman but a woman\'s voice.', 'Coll Anderson Monster Zombie Vocal (Sonniss 2015): Female Ragging Creature 03 A, a performer\'s zombie-creature voice. Female runners, pain, death and alerts.'],
  vx_rage: ['A raging infected man: a long, torn, gargled roar.', 'Coll Anderson Rage Monster 13 B (Sonniss 2015).'],
  vx_creature_attack: ['A lunging infected: a short, high, rasping shriek.', 'MatiasMacSD CREATURES ZONE, Creature Monster Attack 09 (Sonniss 2017).'],
  vx_creature_pain: ['An infected hit: a choked, gargling cry.', 'MatiasMacSD CREATURES ZONE, Creature Monster Pain 01 (Sonniss 2017).'],
  vx_roar: ['An infected roar: a strained, guttural roar from the chest.', 'SoundBits Screams & Shouts 2 Monsters, Monster Roar Growl 164 (Sonniss 2016).'],
  vx_grunt: ['A heavy infected straining: guttural grunts.', 'SoundBits Screams & Shouts 2 Monsters, Monster Struggle Grunt 240 (Sonniss 2016).'],
  vx_paindeath: ['A big infected dying: a gargled, collapsing groan.', 'SoundBits Screams & Shouts 2 Monsters, Monster Pain Death 121 (Sonniss 2016).'],
  vx_groan: ['A zombie groan: low, wet, rattling.', 'Glitchedtones Zombie (Sonniss 2019): Zombie Groan Pitched Down (6) and Zombie Subject B Groan (8).'],
  vx_hiss: ['A blind infected: a hissing, corroded rasp.', 'Glitchedtones Zombie Subject B Hiss (1) (Sonniss 2019) and Audiomeals Dark Creature Sounds, Corroded Throat (Sonniss 2020).'],
  vx_snarl: ['A wet creature snarl.', 'Audiomeals Dark Creature Sounds, Creature Snarl 2 (Sonniss 2020).'],
};
for (const g of ['pistol', 'deagle', 'revolver', 'smg', 'rifle', 'shotgun'])
  SETS['punch_' + g] = [`The body of the ${g}'s own close shot: the same recorded take below 150 Hz, felt in the chest.`, `Cut from the shipped ${g} reports (their first 0.22 s, low-passed at 150 Hz, 4th order): the report's own low end, under the report, as a close shot has. No synthesis; each gun keeps its own recording.`];
for (const s of ['shot_glock', 'shot_magnum50', 'shot_revolver357', 'shot_uzi', 'shot_ak47', 'shot_shotgun12'])
  SETS[s + '_fp'] = [`The player's own ${s.slice(5)} report, close: the rework 2 take with its first peaks held 6 dB down, so it plays about 4-5 dB louder at the same peak.`, `The rework 2 ${s} takes (same recordings and cuts) through a 1 ms look-ahead limiter (ffmpeg alimiter, limit -6 dB, release 40 ms) and raised back to -1 dBFS: a first-person shot is the loudest thing in the mix; the gun's character (the recording) is unchanged.`];
const out = { helper: 'rw3', clipsets: {}, rejected: [] };
for (const j of jobs) {
  const set = path.basename(path.dirname(j.out));
  if (!SETS[set]) continue;
  if (!fs.existsSync(j.out)) { out.rejected.push({ file: `${set}/${path.basename(j.out)}`, why: 'rejected after measuring (x20 ring or hnr)' }); continue; }
  const cs = out.clipsets[set] || (out.clipsets[set] = { what: SETS[set][0], why: SETS[set][1], clips: [] });
  const base = path.basename(j.src);
  const c = { file: `${set}/${path.basename(j.out)}`, src: base, cut: `${j.start}-${j.end}`, note: j.note || '' };
  const sn = sonniss.find((r) => r.file === base || path.basename(r.file) === base || (r.local && path.basename(r.local) === base));
  const prior = older[`${path.basename(path.dirname(j.src))}/${base}`];
  if (sn) Object.assign(c, { source: 'sonniss', year: sn.year, library: sn.library, url: sn.url, sha256: sn.sha256, licence: sn.licence });
  else if (fsrc[base]) Object.assign(c, { source: 'freesound-preview', freesoundId: fsrc[base].id, author: fsrc[base].author, licence: fsrc[base].licence, url: fsrc[base].url });
  else if (prior) { const { file, cut, note, ...rest } = prior; Object.assign(c, rest, { src: prior.src, note: `${j.note}; from ${prior.file} (${prior.note || ''})` }); }
  else { console.log('NO SOURCE for', c.file, j.src); continue; }
  cs.clips.push(c);
}
fs.writeFileSync(path.join(A, 'manifest', 'rw3.json'), JSON.stringify(out, null, 1));
for (const [k, v] of Object.entries(out.clipsets)) console.log(k.padEnd(20), v.clips.length, v.clips.map((c) => c.source).filter((x, i, a) => a.indexOf(x) === i).join(','));
console.log('rejected', out.rejected.length);

// Writes Unity .meta files for the rework 2 audio (clips, folders, text files, new scripts) and
// Resources/SoundManifest.asset straight from sound_manifest.json, so the branch carries stable GUIDs and a working
// manifest even before a Unity import has run (the shared Unity queue was full for hours on 2026-11-30).
// SoundImporter (Zombie Survival > Import Sounds, and every map build) rebuilds the same asset in Unity's own format.
// Existing .meta files keep their GUID; clip metas are rewritten only when their import settings differ.
// Usage: node write_metas.js <worktree>
const fs = require('fs'), path = require('path'), crypto = require('crypto');
const wt = process.argv[2] || 'D:/DV-rework2/wt-audio';
const A = p => path.join(wt, p);
const man = JSON.parse(fs.readFileSync(A('Assets/_Project/Audio/Rework2/sound_manifest.json'), 'utf8'));
const newGuid = () => crypto.randomBytes(16).toString('hex');
const guidOf = metaPath => { const m = fs.existsSync(metaPath) ? /guid: ([0-9a-f]{32})/.exec(fs.readFileSync(metaPath, 'utf8')) : null; return m ? m[1] : null; };
let written = 0;
function writeMeta(file, body) {
  const meta = file + '.meta';
  const guid = guidOf(meta) || newGuid();
  const text = `fileFormatVersion: 2\nguid: ${guid}\n${body}`;
  if (!fs.existsSync(meta) || fs.readFileSync(meta, 'utf8') !== text) { fs.writeFileSync(meta, text); written++; }
  return guid;
}
const folderBody = 'folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n';
const textBody = 'TextScriptImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n';
function audioBody(loadType, quality) {
  return `AudioImporter:\n  externalObjects: {}\n  serializedVersion: 8\n  defaultSettings:\n    serializedVersion: 2\n    loadType: ${loadType}\n    sampleRateSetting: 0\n    sampleRateOverride: 44100\n    compressionFormat: 1\n    quality: ${quality}\n    conversionMode: 0\n    preloadAudioData: 1\n  platformSettingOverrides: {}\n  forceToMono: 0\n  normalize: 0\n  loadInBackground: 0\n  ambisonic: 0\n  3D: 1\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n`;
}
// import settings per clip from the keys that use it (same rules as SoundImporter.Configure)
const settings = {};
for (const e of man.entries) for (const c of e.clips) {
  const bed = e.stream || e.bus === 'AmbienceBeds' || e.bus === 'Music';
  const q = e.bus === 'PlayerWeapons' ? 0.85 : bed ? 0.6 : 0.75;
  const prev = settings[c.path];
  if (!prev || bed || q > prev.q) settings[c.path] = { load: bed ? 1 : (prev && prev.load === 1 ? 1 : 0), q: Math.max(q, prev ? prev.q : 0) };
}
// folders under Rework2
const root = A('Assets/_Project/Audio/Rework2');
writeMeta(root, folderBody);
(function walk(d) {
  for (const n of fs.readdirSync(d, { withFileTypes: true })) {
    const p = path.join(d, n.name);
    if (n.isDirectory()) { writeMeta(p, folderBody); walk(p); }
    else if (n.name.endsWith('.json') || n.name.endsWith('.csv')) writeMeta(p, textBody);
  }
})(root);
// clips
const clipGuid = {};
for (const [rel, s] of Object.entries(settings)) {
  if (!rel.startsWith('Assets/_Project/Audio/Rework2/')) { clipGuid[rel] = guidOf(A(rel) + '.meta'); continue; }   // the kept title music
  clipGuid[rel] = writeMeta(A(rel), audioBody(s.load, s.q));
}
// new scripts (MonoImporter metas are two lines in this project)
for (const s of ['Assets/_Project/Scripts/Visual/SoundManifest.cs', 'Assets/_Project/Scripts/Visual/ZombieAudio.cs', 'Assets/_Project/Scripts/World/VehicleAudio.cs', 'Assets/_Project/Tests/AudioTests.cs'])
  if (fs.existsSync(A(s)) && !fs.existsSync(A(s) + '.meta')) { fs.writeFileSync(A(s) + '.meta', `fileFormatVersion: 2\nguid: ${newGuid()}\n`); written++; }
// the manifest asset
const scriptGuid = guidOf(A('Assets/_Project/Scripts/Visual/SoundManifest.cs.meta'));
const buses = ['PlayerWeapons', 'PlayerFoley', 'PlayerHurt', 'PlayerVoice', 'Impacts', 'Gore', 'Vehicles', 'ZombieVocals', 'ZombieFoley', 'AmbienceBeds', 'AmbienceSpots', 'Music', 'UI'];
const q = s => JSON.stringify(String(s ?? ''));
const f = x => (+x).toPrecision(7).replace(/\.?0+$/, '').replace(/\.?0+e/, 'e');
const L = ['%YAML 1.1', '%TAG !u! tag:unity3d.com,2011:', '--- !u!114 &11400000', 'MonoBehaviour:', '  m_ObjectHideFlags: 0', '  m_CorrespondingSourceObject: {fileID: 0}',
  '  m_PrefabInstance: {fileID: 0}', '  m_PrefabAsset: {fileID: 0}', '  m_GameObject: {fileID: 0}', '  m_Enabled: 1', '  m_EditorHideFlags: 0',
  `  m_Script: {fileID: 11500000, guid: ${scriptGuid}, type: 3}`, '  m_Name: SoundManifest', '  m_EditorClassIdentifier: ', '  entries:'];
let missing = 0;
for (const e of man.entries) {
  L.push(`  - key: ${q(e.key)}`, `    bus: ${Math.max(0, buses.indexOf(e.bus))}`, `    volume: ${f(Math.pow(10, (e.volumeDb || 0) / 20))}`, `    pitchVar: ${f(e.pitchVar)}`,
    `    volumeVar: ${f(e.volumeVar)}`, `    maxVoices: ${Math.max(1, e.maxVoices)}`, `    minDistance: ${f(e.minDistance)}`, `    maxDistance: ${f(e.maxDistance)}`,
    `    ignoreCallerPitch: ${e.ignoreCallerPitch ? 1 : 0}`, `    context: ${q(e.context)}`, `    duckDepth: ${f(e.duckDb < 0 ? Math.pow(10, e.duckDb / 20) : 1)}`,
    `    duckRelease: ${f(e.duckRelease || 0)}`, `    loop: ${e.loop ? 1 : 0}`);
  const clips = e.clips.filter(c => { if (!clipGuid[c.path]) { missing++; console.log('no guid for ' + c.path); return false; } return true; });
  if (!clips.length) L.push('    clips: []'); else { L.push('    clips:'); for (const c of clips) L.push(`    - {fileID: 8300000, guid: ${clipGuid[c.path]}, type: 3}`); }
  if (!clips.length) L.push('    info: []'); else {
    L.push('    info:');
    for (const c of clips) L.push(`    - file: ${q(c.path)}`, `      subject: ${q(c.subject)}`, `      source: ${q(c.source)}`, `      author: ${q(c.author)}`, `      licence: ${q(c.licence)}`, `      preview: ${c.preview ? 1 : 0}`, `      rpm: ${f(c.rpm || 0)}`);
  }
  if (!e.layers.length) L.push('    layers: []'); else {
    L.push('    layers:');
    for (const l of e.layers) L.push(`    - key: ${q(l.key)}`, `      chance: ${f(l.chance)}`, `      delay: ${f(l.delay)}`, `      volume: ${f(Math.pow(10, (l.volumeDb || 0) / 20))}`);
  }
  L.push(`    note: ${q(e.note)}`);
}
const assetPath = A('Assets/_Project/Resources/SoundManifest.asset');
fs.writeFileSync(assetPath, L.join('\n') + '\n');
writeMeta(assetPath, 'NativeFormatImporter:\n  externalObjects: {}\n  mainObjectFileID: 11400000\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n');
console.log(`metas written ${written}, clips ${Object.keys(clipGuid).length}, entries ${man.entries.length}, missing guids ${missing}, script guid ${scriptGuid}`);

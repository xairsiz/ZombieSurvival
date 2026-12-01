// Lists the clip sets in the helpers' manifests (D:\DV-assets\audio\manifest\*.json) with their clip counts,
// sources (sonniss / preview) and files on disk, so the key map can be checked against what exists.
const fs = require('fs'), path = require('path');
const root = process.argv[2] || 'D:/DV-assets/audio';
for (const f of fs.readdirSync(path.join(root, 'manifest')).filter(n => /^[a-z]+\.json$/.test(n))) {
  const m = JSON.parse(fs.readFileSync(path.join(root, 'manifest', f), 'utf8'));
  console.log(`== ${f}`);
  for (const [k, v] of Object.entries(m.clipsets || {})) {
    const clips = v.clips || [];
    const onDisk = fs.existsSync(path.join(root, 'processed', k)) ? fs.readdirSync(path.join(root, 'processed', k)).filter(n => n.endsWith('.wav')).length : 0;
    const src = [...new Set(clips.map(c => c.source || (c.freesoundId ? 'fs' : '?')))].join('/');
    console.log(`${k}\t${clips.length} clips\t${onDisk} wav\t${src}${v.missing ? '\tMISSING: ' + String(v.missing).slice(0, 60) : ''}`);
  }
}

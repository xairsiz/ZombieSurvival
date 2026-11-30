// Maps SoundBank.asset groups to clip file paths (via .meta GUIDs).
const fs = require('fs'), path = require('path');
const root = process.argv[2];
const bankPath = path.join(root, 'Assets/_Project/Resources/SoundBank.asset');
const guidToPath = {};
function walk(d) {
  for (const e of fs.readdirSync(d, { withFileTypes: true })) {
    const p = path.join(d, e.name);
    if (e.isDirectory()) walk(p);
    else if (e.name.endsWith('.meta')) {
      const m = /guid: ([0-9a-f]+)/.exec(fs.readFileSync(p, 'utf8'));
      if (m) guidToPath[m[1]] = path.relative(root, p.slice(0, -5)).split(path.sep).join('/');
    }
  }
}
walk(path.join(root, 'Assets/_Project/Audio'));
const txt = fs.readFileSync(bankPath, 'utf8').split(/\r?\n/);
let cur = null; const out = [];
for (const l of txt) {
  let m = /^\s+- name: (.+)$/.exec(l);
  if (m) { cur = { name: m[1], volume: null, clips: [] }; out.push(cur); continue; }
  m = /^\s+volume: (.+)$/.exec(l); if (m && cur) cur.volume = m[1];
  m = /guid: ([0-9a-f]+)/.exec(l); if (m && cur) cur.clips.push(guidToPath[m[1]] || ('MISSING ' + m[1]));
}
for (const g of out) console.log(`${g.name} (vol ${g.volume}, ${g.clips.length}): ${g.clips.map(c => c.replace('Assets/_Project/Audio/', '')).join(' | ')}`);

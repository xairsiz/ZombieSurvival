// Offline twin of AudioTests.KeysInCode: lists sound keys the scripts reference that the key map does not define.
const fs = require('fs'), path = require('path');
const root = process.argv[2] || 'D:/DV-rework2/wt-audio';
const keymap = require('./keymap.js');
const pats = [
  /AudioFX\.(?:Play|Play2D|PlayVariant)\(\s*"([a-z0-9_@]+)"/g,
  /Resolve\(\s*"([a-z0-9_]+)"/g,
  /MakeLoop\([^"\)]*"([a-z0-9_]+)"/g,
  /"(rl_[a-z_]+)"/g,
  /return (?:open \? )?"((?:step|impact|open|close)_[a-z]+|search)"/g,
  /: "((?:close|open)_[a-z]+)"/g,
  /(?:klaxonClip|motorClip) = "([a-z_]+)"/g,
  /"(car_[a-z_]+|crescendo_[a-z_]+|chapel_[a-z_]+|stinger_[a-z_]+|bed_[a-z_]+|spot_[a-z_]+|player_[a-z_]+|heartbeat_[a-z]+|zombie_[a-z_]+)"/g,
];
const keys = new Map();
(function walk(d) {
  for (const e of fs.readdirSync(d, { withFileTypes: true })) {
    const p = path.join(d, e.name);
    if (e.isDirectory()) walk(p);
    else if (e.name.endsWith('.cs')) {
      const t = fs.readFileSync(p, 'utf8');
      for (const re of pats) for (const m of t.matchAll(re)) if (!m[1].endsWith('_') && !m[1].includes('@')) keys.set(m[1], path.basename(p));
    }
  }
})(path.join(root, 'Assets/_Project/Scripts'));
if (process.argv[3] === '--all') for (const [k, f] of [...keys].sort()) console.log(`${k}\t${f}\t${(keymap[k]?.sets || keymap[k]?.files || []).join(' ')}`);
const missing = [...keys].filter(([k]) => !keymap[k]);
console.log(`keys in code ${keys.size}, missing from the key map ${missing.length}`);
for (const [k, f] of missing) console.log(`  ${k}\t(${f})`);

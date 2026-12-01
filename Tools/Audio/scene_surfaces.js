// Rework 3 (AUD005): classify every collider in the built scene the way Surface.Of does (name words over the
// collider's object and its two parents), offline, so a footstep mapping can be audited without Unity.
// Usage: node Tools/Audio/scene_surfaces.js Assets/_Project/Scenes/Prototype.unity [rules=old|new] > report.txt
'use strict';
const fs = require('fs');
const readline = require('readline');

const file = process.argv[2];
const rules = process.argv[3] || 'old';

// --- the rework 2 rule set, copied from Surface.cs at 97116fdf --------------------------------------------------
const MetalWords = ['car', 'bin', 'lamp', 'barrier', 'container', 'truck', 'engine', 'fridge', 'rail', 'pole', 'van', 'bus', 'sign', 'hydrant', 'postbox', 'phonebox', 'workshop', 'dumpster', 'barrel', 'locker'];
const WoodWords = ['cabinet', 'table', 'shelf', 'door', 'board', 'plank', 'counter', 'crate', 'pallet', 'bench', 'stair', 'couch', 'pew', 'workbench', 'fence', 'barricade', 'bookshelf', 'drawer', 'unit'];
function oldKind(n) {
  if (n.includes('glass') || n.includes('window')) return 'Glass';
  for (const w of MetalWords) if (n.includes(w)) return 'Metal:' + w;
  for (const w of WoodWords) if (n.includes(w)) return 'Wood:' + w;
  if (n.includes('foundation') || n.includes('floor') || n.includes('step')) return 'Concrete|Wood(indoors)';
  return 'Concrete';
}

const COLLIDERS = { '64': 'Mesh', '65': 'Box', '135': 'Sphere', '136': 'Capsule', '154': 'Terrain' };
const go = new Map();      // id -> {name, comps:[]}
const tr = new Map();      // transform id -> {go, father}
const goTr = new Map();    // go id -> transform id
const colliders = [];      // {type, go}
const matNames = new Map();

(async () => {
  const rl = readline.createInterface({ input: fs.createReadStream(file), crlfDelay: Infinity });
  let cur = null, id = null, type = null;
  for await (const line of rl) {
    if (line.startsWith('--- !u!')) {
      const m = /^--- !u!(\d+) &(-?\d+)/.exec(line);
      type = m[1]; id = m[2]; cur = { type, id };
      if (type === '1') go.set(id, cur);
      else if (type === '4' || type === '224') tr.set(id, cur);
      else if (COLLIDERS[type]) colliders.push(cur);
      continue;
    }
    if (!cur) continue;
    let m;
    if (type === '1' && (m = /^  m_Name: (.*)$/.exec(line))) cur.name = m[1];
    else if ((m = /^  m_GameObject: \{fileID: (-?\d+)\}/.exec(line))) { cur.go = m[1]; if (type === '4' || type === '224') goTr.set(m[1], id); }
    else if ((type === '4' || type === '224') && (m = /^  m_Father: \{fileID: (-?\d+)\}/.exec(line))) cur.father = m[1];
    else if (COLLIDERS[type] && (m = /^  m_Material: \{fileID: (-?\d+)(, guid: (\w+))?/.exec(line))) cur.pm = m[3] || m[1];
    else if (COLLIDERS[type] && (m = /^  m_IsTrigger: (\d)/.exec(line))) cur.trigger = m[1] === '1';
  }
  const nameOf = (g) => (go.get(g) || {}).name || '?';
  const parentGo = (g) => { const t = tr.get(goTr.get(g)); if (!t || !t.father || t.father === '0') return null; const f = tr.get(t.father); return f ? f.go : null; };
  const path = (g) => { const out = []; let c = g; for (let i = 0; i < 8 && c; i++) { out.push(nameOf(c)); c = parentGo(c); } return out; };
  const counts = {};
  const rows = [];
  for (const c of colliders) {
    if (c.trigger) continue;
    const p = path(c.go);
    const n = p.slice(0, 3).map((s) => s.toLowerCase()).join('|') + '|';
    const k = COLLIDERS[c.type] === 'Terrain' ? 'Terrain(alphamap)' : oldKind(n);
    const key = k.split(':')[0];
    counts[key] = (counts[key] || 0) + 1;
    rows.push({ k, col: COLLIDERS[c.type], path: p.join(' < '), pm: c.pm });
  }
  console.log('# collider classification (rules=' + rules + ')');
  console.log(JSON.stringify(counts));
  // the walkable ground suspects: anything whose path names a road, street, pavement, path, kerb, plaza, car park
  const ground = /road|street|pavement|kerb|footway|path|plaza|square|car ?park|parking|forecourt|lane|avenue|drive|court|close|terrace|bridge|causeway|deck|boardwalk|floor|foundation|ground|tarmac|asphalt/i;
  console.log('\n## ground-like colliders classified Metal');
  const byWord = {};
  for (const r of rows) if (r.k.startsWith('Metal') && ground.test(r.path)) { byWord[r.k] = (byWord[r.k] || 0) + 1; }
  console.log(JSON.stringify(byWord));
  let shown = {};
  for (const r of rows) if (r.k.startsWith('Metal') && ground.test(r.path)) { shown[r.k] = (shown[r.k] || 0) + 1; if (shown[r.k] <= 6) console.log(r.k, '|', r.col, '|', r.path); }
  console.log('\n## every distinct top-3 name path (first 400), with kind');
  const seen = new Map();
  for (const r of rows) { const key = r.k + ' | ' + r.col + ' | ' + r.path.split(' < ').slice(0, 3).join(' < '); seen.set(key, (seen.get(key) || 0) + 1); }
  [...seen.entries()].sort((a, b) => b[1] - a[1]).slice(0, 400).forEach(([k, v]) => console.log(v, k));
})();

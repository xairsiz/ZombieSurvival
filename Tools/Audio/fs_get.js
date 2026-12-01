// Fetches Freesound sounds by page URL or id path ("user/id"): reads the sound page for the licence, title, author,
// tags and description, refuses anything that is not CC0 or CC BY (3.0/4.0), downloads the HQ OGG preview (falls
// back to the HQ MP3) into <outDir>/<id>_<slug>.<ext>, and appends a JSON line to <outDir>/sources.jsonl.
// Usage: node fs_get.js <outDir> <soundPageUrl|user/id> [...]
const https = require('https'), fs = require('fs'), path = require('path');
const out = process.argv[2]; fs.mkdirSync(out, { recursive: true });
function get(url, bin) {
  return new Promise((res, rej) => {
    https.get(url, { headers: { 'User-Agent': 'Mozilla/5.0 (Windows NT 10.0; Win64; x64)', 'Accept-Language': 'en' } }, r => {
      if (r.statusCode >= 300 && r.statusCode < 400 && r.headers.location) return res(get(new URL(r.headers.location, url).href, bin));
      const chunks = []; r.on('data', c => chunks.push(c)); r.on('end', () => { const b = Buffer.concat(chunks); res({ status: r.statusCode, body: bin ? b : b.toString('utf8') }); });
    }).on('error', rej);
  });
}
const sleep = ms => new Promise(r => setTimeout(r, ms));
const dec = s => s.replace(/&amp;/g, '&').replace(/&#x27;|&#39;/g, "'").replace(/&quot;/g, '"').replace(/&lt;/g, '<').replace(/&gt;/g, '>');
(async () => {
  for (let arg of process.argv.slice(3)) {
    let url = arg.startsWith('http') ? arg : `https://freesound.org/people/${arg.split('/')[0]}/sounds/${arg.split('/')[1]}/`;
    if (!url.endsWith('/')) url += '/';
    const id = /sounds\/(\d+)/.exec(url)[1];
    const { status, body } = await get(url);
    if (status !== 200) { console.log(`FAIL ${url} HTTP ${status}`); continue; }
    const licM = /creativecommons\.org\/(publicdomain\/zero\/1\.0|licenses\/by\/(3\.0|4\.0))\/?"/.exec(body);
    const licAny = /creativecommons\.org\/(licenses|publicdomain)\/([a-z\-]+)\/(\d\.\d)/.exec(body);
    if (!licM) { console.log(`SKIP ${url} licence ${licAny ? licAny[2] + ' ' + licAny[3] : 'unknown'}`); continue; }
    const licence = licM[1].startsWith('publicdomain') ? 'CC0 1.0' : 'CC BY ' + licM[2];
    const title = dec((/<meta property="og:title" content="([^"]*)"/.exec(body) || [])[1] || '');
    const user = /\/people\/([^/]+)\/sounds/.exec(url)[1];
    const descM = /<div id="soundDescriptionSection"[^>]*>([\s\S]*?)<\/div>/.exec(body) || /<meta name="description" content="([^"]*)"/.exec(body);
    const desc = descM ? dec(descM[1].replace(/<[^>]+>/g, ' ').replace(/\s+/g, ' ').trim()).slice(0, 400) : '';
    const tags = [...body.matchAll(/href="\/browse\/tags\/([^/"]+)\/"/g)].map(x => x[1]).filter((v, i, a) => a.indexOf(v) === i).slice(0, 20);
    const ogg = (/data-ogg="([^"]+)"/.exec(body) || [])[1], mp3 = (/data-mp3="([^"]+)"/.exec(body) || [])[1];
    let saved = null;
    for (const u of [ogg && ogg.replace('-lq.ogg', '-hq.ogg'), mp3 && mp3.replace('-lq.mp3', '-hq.mp3')].filter(Boolean)) {
      const r = await get(u, true);
      const ext = u.endsWith('.ogg') ? 'ogg' : 'mp3';
      const magicOk = ext === 'ogg' ? r.body.slice(0, 4).toString() === 'OggS' : (r.body[0] === 0x49 && r.body[1] === 0x44) || r.body[0] === 0xFF;
      if (r.status === 200 && r.body.length > 1000 && magicOk) {
        const slug = title.toLowerCase().replace(/\.(wav|mp3|ogg|flac|aiff?)$/, '').replace(/[^a-z0-9]+/g, '_').replace(/^_|_$/g, '').slice(0, 48);
        saved = path.join(out, `${id}_${slug}.${ext}`); fs.writeFileSync(saved, r.body); break;
      }
    }
    if (!saved) { console.log(`FAIL ${url} no preview`); continue; }
    const rec = { id: +id, title, author: user, url, licence, file: path.basename(saved), bytes: fs.statSync(saved).size, tags, description: desc };
    fs.appendFileSync(path.join(out, 'sources.jsonl'), JSON.stringify(rec) + '\n');
    console.log(`OK ${licence}\t${id}\t${user}\t${title}\t${path.basename(saved)}\t${rec.bytes}`);
    await sleep(500);
  }
})();

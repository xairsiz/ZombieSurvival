// Freesound search without a login: reads the public search page and lists each result with its id, author,
// title, duration, sample rate, downloads and the HQ preview URL. Licence filter: cc0 (default) or ccby.
// Usage: node fs_search.js "<query>" [cc0|ccby|both] [pages] [minDur] [maxDur]
const https = require('https');
const q = process.argv[2], lic = process.argv[3] || 'cc0', pages = +(process.argv[4] || 1);
const minDur = +(process.argv[5] || 0), maxDur = +(process.argv[6] || 1e9);
function get(url) {
  return new Promise((res, rej) => {
    https.get(url, { headers: { 'User-Agent': 'Mozilla/5.0 (Windows NT 10.0; Win64; x64)', 'Accept-Language': 'en' } }, r => {
      if (r.statusCode >= 300 && r.statusCode < 400 && r.headers.location) return res(get(new URL(r.headers.location, url).href));
      let d = ''; r.setEncoding('utf8'); r.on('data', c => d += c); r.on('end', () => res({ status: r.statusCode, body: d }));
    }).on('error', rej);
  });
}
const sleep = ms => new Promise(r => setTimeout(r, ms));
(async () => {
  const filters = { cc0: 'license:"Creative Commons 0"', ccby: 'license:"Attribution"' };
  const lics = lic === 'both' ? ['cc0', 'ccby'] : [lic];
  const seen = new Set();
  for (const L of lics) for (let p = 1; p <= pages; p++) {
    const url = `https://freesound.org/search/?q=${encodeURIComponent(q)}&f=${encodeURIComponent(filters[L])}&page=${p}`;
    const { status, body } = await get(url);
    if (status !== 200) { console.log(`# ${L} page ${p}: HTTP ${status}`); break; }
    const re = /<div\s+class="bw-player"([\s\S]*?)tabindex="0">/g; let m, n = 0;
    while ((m = re.exec(body))) {
      const a = m[1], attr = k => { const x = new RegExp(`data-${k}="([^"]*)"`).exec(a); return x ? x[1] : ''; };
      const id = attr('sound-id'); if (seen.has(id)) continue; seen.add(id); n++;
      const dur = +attr('duration'); if (dur < minDur || dur > maxDur) continue;
      const mp3 = attr('mp3').replace('-lq.mp3', '-hq.mp3');
      console.log([L, id, attr('username'), dur.toFixed(1) + 's', (+attr('samplerate') / 1000) + 'k', 'dl' + attr('num-downloads'), attr('title').replace(/&amp;/g, '&').replace(/&#x27;|&#39;/g, "'").replace(/&quot;/g, '"'), mp3].join('\t'));
    }
    if (n === 0) break;
    await sleep(700);
  }
})();

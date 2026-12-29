// Vérifie le module wasl-secrets.js dans un vrai navigateur. Hors CI : demande Playwright (Apache-2.0, outil de dev).
// Usage : npm i -g playwright && npx playwright install chromium && node tools/secrets-browser-test/run.mjs
import { createRequire } from 'module';
const require = createRequire('/usr/lib/node_modules/');
let chromium;
try { ({ chromium } = require('playwright')); } catch { ({ chromium } = await import('playwright')); }
import http from 'http'; import fs from 'fs'; import path from 'path';
const dir = process.argv[2] ?? path.resolve(path.dirname(new URL(import.meta.url).pathname), '../../src/Wasl.Client.Web/wwwroot/js');
const server = http.createServer((q, r) => {
  if (q.url === '/') { r.writeHead(200, { 'content-type': 'text/html' }); r.end('<!doctype html><title>h</title>'); return; }
  fs.readFile(path.join(dir, q.url.split('?')[0]), (e, d) => { if (e) { r.writeHead(404); r.end(); } else { r.writeHead(200, { 'content-type': 'text/javascript' }); r.end(d); } });
}).listen(0);
const browser = await chromium.launch();
const page = await browser.newPage();
page.on('console', m => console.log('  [console]', m.text()));
await page.goto(`http://localhost:${server.address().port}/`);
const results = await page.evaluate(async () => {
  const out = []; const check = (n, ok, extra) => out.push({ n, ok: !!ok, extra });
  const mod = await import('/wasl-secrets.js');
  const key = 'sk-test-é€-1234567890';
  const blob = await mod.encrypt('phrase secrète 123', key);
  check('encrypt returns a JSON text', typeof blob === 'string' && JSON.parse(blob).v === 1);
  check('the plain key does not appear in the blob', !blob.includes('sk-test') && !blob.includes(btoa('sk-test-')));
  check('decrypt with the right passphrase gives the key back (UTF-8)', (await mod.decrypt('phrase secrète 123', blob)) === key);
  check('decrypt with a wrong passphrase gives null', (await mod.decrypt('autre phrase 123', blob)) === null);
  const other = await mod.encrypt('phrase secrète 123', key);
  check('two encryptions of the same secret differ (random salt and iv)', other !== blob);
  check('both still decrypt', (await mod.decrypt('phrase secrète 123', other)) === key);
  check('garbage text gives null', (await mod.decrypt('x', 'pas du json')) === null);
  check('unknown version gives null', (await mod.decrypt('x', JSON.stringify({ v: 2, i: 1, s: '', n: '', d: '' }))) === null);
  const parsed = JSON.parse(blob);
  parsed.d = parsed.d.slice(0, -4) + (parsed.d.endsWith('AAAA') ? 'BBBB' : 'AAAA');
  check('tampered data gives null', (await mod.decrypt('phrase secrète 123', JSON.stringify(parsed))) === null);
  check('absurd iteration count gives null', (await mod.decrypt('x', JSON.stringify({ ...JSON.parse(blob), i: 999999999 }))) === null);
  check('empty secret round-trips', (await mod.decrypt('phrase secrète 123', await mod.encrypt('phrase secrète 123', ''))) === '');
  return out;
});
let failed = 0;
for (const r of results) { if (!r.ok) failed++; console.log(`${r.ok ? 'OK  ' : 'FAIL'} ${r.n}${r.ok ? '' : ' ' + (r.extra ?? '')}`); }
console.log(failed ? `${failed} échec(s)` : `${results.length} vérifications réussies`);
await browser.close(); server.close(); process.exit(failed ? 1 : 0);

// Vérifie le module wasl-files.js dans un vrai navigateur. Hors CI : demande Playwright (Apache-2.0, outil de dev).
// Usage : npm i -g playwright && npx playwright install chromium && node tools/files-browser-test/run.mjs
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
const page = await browser.newPage({ acceptDownloads: true });
page.on('console', m => console.log('  [console]', m.text()));
await page.goto(`http://localhost:${server.address().port}/`);
const content = '{"nom":"Carrefour é","total":12.5}';
const downloadPromise = page.waitForEvent('download');
const results = await page.evaluate(async (content) => {
  const out = []; const check = (n, ok, extra) => out.push({ n, ok: !!ok, extra });
  const mod = await import('/wasl-files.js');
  const original = Object.getOwnPropertyDescriptor(Navigator.prototype, 'share');
  const originalCan = Object.getOwnPropertyDescriptor(Navigator.prototype, 'canShare');
  const setShare = (share, canShare) => {
    Object.defineProperty(navigator, 'share', { value: share, configurable: true });
    Object.defineProperty(navigator, 'canShare', { value: canShare, configurable: true });
  };
  const unsetShare = () => { delete navigator.share; delete navigator.canShare; Object.defineProperty(navigator, 'share', { value: undefined, configurable: true }); Object.defineProperty(navigator, 'canShare', { value: undefined, configurable: true }); };

  unsetShare();
  check('canShareFiles false without Web Share', mod.canShareFiles() === false);
  check('share -> failed without Web Share', (await mod.share('a.json', 'application/json', content)) === 'failed');

  setShare(async () => {}, () => true);
  check('canShareFiles true when supported', mod.canShareFiles() === true);
  let sent = null;
  setShare(async (data) => { sent = data; }, () => true);
  check('share -> shared', (await mod.share('a.json', 'application/json', content)) === 'shared');
  check('share sends one json file', sent.files.length === 1 && sent.files[0].name === 'a.json' && sent.files[0].type === 'application/json' && (await sent.files[0].text()) === content);

  setShare(async () => { throw new DOMException('closed', 'AbortError'); }, () => true);
  check('AbortError -> cancelled', (await mod.share('a.json', 'application/json', content)) === 'cancelled');
  setShare(async () => { throw new Error('nope'); }, () => true);
  check('other error -> failed', (await mod.share('a.json', 'application/json', content)) === 'failed');
  setShare(async () => {}, () => false);
  check('canShare false -> failed', (await mod.share('a.json', 'application/json', content)) === 'failed');
  setShare(async () => {}, () => { throw new Error('x'); });
  check('canShare throwing -> false', mod.canShareFiles() === false);

  mod.download('sauvegarde.json', 'application/json', content);
  check('no leftover link in the page', document.querySelectorAll('a[download]').length === 0);
  return out;
}, content);
const download = await Promise.race([downloadPromise, new Promise(r => setTimeout(() => r(null), 5000))]);
results.push({ n: 'download event fired with the file name', ok: !!download && download.suggestedFilename() === 'sauvegarde.json' });
if (download) { const text = fs.readFileSync(await download.path(), 'utf8'); results.push({ n: 'downloaded content identical (UTF-8)', ok: text === content, extra: text }); }
let failed = 0;
for (const r of results) { if (!r.ok) failed++; console.log(`${r.ok ? 'OK  ' : 'FAIL'} ${r.n}${r.ok ? '' : ' ' + (r.extra ?? '')}`); }
console.log(failed ? `${failed} échec(s)` : `${results.length} vérifications réussies`);
await browser.close(); server.close(); process.exit(failed ? 1 : 0);

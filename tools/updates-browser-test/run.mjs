// Vérifie wasl-updates.js avec un vrai service worker dans Chromium : détection d'une nouvelle version, aucune alerte
// à la première installation, activation seulement sur demande. Hors CI : demande Playwright (Apache-2.0, outil de dev).
// Usage : npm i -g playwright && npx playwright install chromium && node tools/updates-browser-test/run.mjs
import { createRequire } from 'module';
const require = createRequire('/usr/lib/node_modules/');
let chromium;
try { ({ chromium } = require('playwright')); } catch { ({ chromium } = await import('playwright')); }
import http from 'http'; import fs from 'fs'; import path from 'path';
const dir = process.argv[2] ?? path.resolve(path.dirname(new URL(import.meta.url).pathname), '../../src/Wasl.Client.Web/wwwroot/js');
let version = 1;
const html = `<!doctype html><title>h</title><script>
  window.waslSwReady = navigator.serviceWorker.register('/sw.js', { updateViaCache: 'none' });
  window.waslSwReady.catch(() => {});
</script>`;
const sw = () => `// version ${version}
self.addEventListener('message', e => { if (e.data && e.data.type === 'SKIP_WAITING') self.skipWaiting(); });`;
const server = http.createServer((q, r) => {
  const url = q.url.split('?')[0];
  if (url === '/') { r.writeHead(200, { 'content-type': 'text/html' }); r.end(html); }
  else if (url === '/sw.js') { r.writeHead(200, { 'content-type': 'text/javascript', 'cache-control': 'no-store' }); r.end(sw()); }
  else if (url === '/__bump') { version++; r.writeHead(200); r.end('ok'); }
  else fs.readFile(path.join(dir, url), (e, d) => { if (e) { r.writeHead(404); r.end(); } else { r.writeHead(200, { 'content-type': 'text/javascript' }); r.end(d); } });
}).listen(0);
const origin = `http://localhost:${server.address().port}`;
const browser = await chromium.launch();
const results = []; const check = (n, ok, extra) => results.push({ n, ok: !!ok, extra });
const listener = `window.__notified = 0; window.__listener = { invokeMethodAsync: async (m) => { if (m === 'OnUpdateReady') window.__notified++; } };`;
const sleep = ms => new Promise(r => setTimeout(r, ms));

// 1. Première installation : aucune alerte, rien à appliquer.
{
  const ctx = await browser.newContext(); const page = await ctx.newPage();
  await page.goto(origin + '/');
  await page.evaluate(listener);
  check('watch finds the registration', await page.evaluate(async () => { const m = await import('/wasl-updates.js'); window.__mod = m; return await m.watch(window.__listener); }));
  await page.evaluate(() => navigator.serviceWorker.ready);
  await sleep(500);
  check('first install is not announced as an update', (await page.evaluate(() => window.__notified)) === 0);
  check('apply with nothing waiting -> false', (await page.evaluate(() => window.__mod.apply())) === false);
  await ctx.close();
}

// 2. Mise à jour : détectée, en attente, activée seulement sur demande.
{
  const ctx = await browser.newContext(); const page = await ctx.newPage();
  await page.goto(origin + '/');
  await page.evaluate(() => navigator.serviceWorker.ready);
  await page.reload(); // le service worker contrôle maintenant la page
  check('page is controlled', await page.evaluate(() => !!navigator.serviceWorker.controller));
  await page.evaluate(listener);
  await page.evaluate(async () => { const m = await import('/wasl-updates.js'); window.__mod = m; await m.watch(window.__listener); });
  check('no alert while up to date', (await page.evaluate(() => window.__notified)) === 0);

  await fetch(origin + '/__bump');
  await page.evaluate(async () => { (await navigator.serviceWorker.getRegistration()).update(); });
  await page.waitForFunction(() => window.__notified > 0, null, { timeout: 8000 }).catch(() => { });
  check('new version announced once', (await page.evaluate(() => window.__notified)) === 1);
  check('new version waits, not active', await page.evaluate(async () => { const r = await navigator.serviceWorker.getRegistration(); return !!r.waiting && r.waiting !== r.active; }));
  await sleep(500);
  check('still waiting without the user asking', await page.evaluate(async () => !!(await navigator.serviceWorker.getRegistration()).waiting));

  await page.evaluate(() => { window.__marker = 1; });
  const navigation = page.waitForNavigation({ timeout: 8000 }).then(() => true, () => false);
  const applied = await page.evaluate(() => window.__mod.apply());
  check('apply -> true', applied === true);
  check('page reloaded after activation', await navigation);
  await page.waitForLoadState('load');
  check('page state was reset by the reload', (await page.evaluate(() => window.__marker)) === undefined);
  check('nothing waiting after activation', await page.evaluate(async () => !(await navigator.serviceWorker.getRegistration()).waiting));
  await ctx.close();
}

// 3. Pas de service worker : watch renvoie false sans lever d'exception.
{
  const ctx = await browser.newContext({ serviceWorkers: 'block' }); const page = await ctx.newPage();
  await page.goto(origin + '/');
  await page.evaluate(listener);
  check('no service worker -> watch false', (await page.evaluate(async () => { const m = await import('/wasl-updates.js'); return await m.watch(window.__listener); })) === false);
  await ctx.close();
}

let failed = 0;
for (const r of results) { if (!r.ok) failed++; console.log(`${r.ok ? 'OK  ' : 'FAIL'} ${r.n}${r.ok ? '' : ' ' + (r.extra ?? '')}`); }
console.log(failed ? `${failed} échec(s)` : `${results.length} vérifications réussies`);
await browser.close(); server.close(); process.exit(failed ? 1 : 0);

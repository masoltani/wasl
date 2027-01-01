// Vérifie wasl-network.js dans Chromium : état initial, passage hors ligne puis en ligne. Hors CI : demande Playwright (Apache-2.0, outil de dev).
// Usage : npm i -g playwright && npx playwright install chromium && node tools/network-browser-test/run.mjs
import { createRequire } from 'module';
const require = createRequire('/usr/lib/node_modules/');
let chromium;
try { ({ chromium } = require('playwright')); } catch { ({ chromium } = await import('playwright')); }
import http from 'http'; import fs from 'fs'; import path from 'path';
const dir = process.argv[2] ?? path.resolve(path.dirname(new URL(import.meta.url).pathname), '../../src/Wasl.Client.Web/wwwroot/js');
const server = http.createServer((q, r) => {
  const url = q.url.split('?')[0];
  if (url === '/') { r.writeHead(200, { 'content-type': 'text/html' }); r.end('<!doctype html><title>h</title>'); }
  else fs.readFile(path.join(dir, url), (e, d) => { if (e) { r.writeHead(404); r.end(); } else { r.writeHead(200, { 'content-type': 'text/javascript' }); r.end(d); } });
}).listen(0);
const origin = `http://localhost:${server.address().port}`;
const browser = await chromium.launch();
const results = []; const check = (n, ok) => results.push({ n, ok: !!ok });
const sleep = ms => new Promise(r => setTimeout(r, ms));
try {
  const context = await browser.newContext();
  const page = await context.newPage();
  await page.goto(origin);
  const initial = await page.evaluate(async () => {
    window.__events = [];
    window.__listener = { invokeMethodAsync: async (m, online) => { window.__events.push([m, online]); } };
    const mod = await import('/wasl-network.js');
    return mod.watch(window.__listener);
  });
  check('initial state is online', initial === true);
  await context.setOffline(true); await sleep(200);
  check('offline event reported', JSON.stringify(await page.evaluate(() => window.__events)) === '[["OnChanged",false]]');
  await context.setOffline(false); await sleep(200);
  check('online event reported', JSON.stringify(await page.evaluate(() => window.__events)) === '[["OnChanged",false],["OnChanged",true]]');
  const failing = await page.evaluate(async () => {
    const mod = await import('/wasl-network.js');
    mod.watch({ invokeMethodAsync: () => Promise.reject(new Error('x')) });
    window.dispatchEvent(new Event('online'));
    return 'no unhandled rejection';
  });
  check('a failing listener does not throw', failing === 'no unhandled rejection');
} finally { await browser.close(); server.close(); }
for (const r of results) console.log(`${r.ok ? 'OK  ' : 'FAIL'} ${r.n}`);
const failed = results.filter(r => !r.ok).length;
console.log(`${results.length - failed}/${results.length}`);
process.exit(failed ? 1 : 0);

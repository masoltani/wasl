// Vérifie le module wasl-storage.js dans un vrai navigateur (IndexedDB). Hors CI : demande Playwright (Apache-2.0, outil de dev).
// Usage : npm i -g playwright && npx playwright install chromium && node tools/storage-browser-test/run.mjs
import { createRequire } from 'module';
const require = createRequire('/usr/lib/node_modules/');
let chromium;
try { ({ chromium } = require('playwright')); } catch { ({ chromium } = await import('playwright')); }
import http from 'http'; import fs from 'fs'; import path from 'path';
const dir = process.argv[2] ?? path.resolve(path.dirname(new URL(import.meta.url).pathname), '../../src/Wasl.Client.Web/wwwroot/js');
const server = http.createServer((q, r) => { const f = path.join(dir, q.url === '/' ? 'index.html' : q.url.split('?')[0]); fs.readFile(f, (e, d) => { if (q.url === '/') { r.writeHead(200, { 'content-type': 'text/html' }); r.end('<!doctype html><title>h</title>'); } else if (e) { r.writeHead(404); r.end(); } else { r.writeHead(200, { 'content-type': f.endsWith('.js') ? 'text/javascript' : 'text/html' }); r.end(d); } }); }).listen(0);
const port = server.address().port;
const browser = await chromium.launch();
const page = await browser.newPage();
page.on('console', m => console.log('  [console]', m.text()));
await page.goto(`http://localhost:${port}/`);
const results = await page.evaluate(async () => {
  const out = []; const check = (n, ok, extra) => out.push({ n, ok: !!ok, extra });
  const m1 = [{ version: 1, description: 'v1', operations: [{ kind: 'createCollection', collection: 'receipts' }] }];
  const m2 = [...m1, { version: 2, description: 'v2', operations: [{ kind: 'addIndex', collection: 'receipts', property: 'label', unique: false }] }];
  await new Promise(r => { const q = indexedDB.deleteDatabase('t'); q.onsuccess = q.onerror = r; });
  let mod = await import('/wasl-storage.js');
  const doc = (id, label) => JSON.stringify({ id, label, createdAt: '2026-12-07T09:00:00+00:00' });

  check('get before open throws', await mod.get('receipts', 'x').then(() => false, () => true));
  let r = await mod.open('t', m1);
  check('open v1 ok', r.failure === null, JSON.stringify(r));
  check('get missing -> null', (await mod.get('receipts', 'a')) === null);
  check('add new -> true', (await mod.add('receipts', doc('a', 'lait'))) === true);
  check('add duplicate -> false', (await mod.add('receipts', doc('a', 'autre'))) === false);
  check('duplicate left stored value intact', JSON.parse(await mod.get('receipts', 'a')).label === 'lait');
  await mod.add('receipts', doc('b', 'pain'));
  check('getAll returns 2', (await mod.getAll('receipts')).length === 2);
  check('put replaces', (await mod.put('receipts', doc('a', 'lait 1L'))) === true && JSON.parse(await mod.get('receipts', 'a')).label === 'lait 1L');
  check('put creates', (await mod.put('receipts', doc('c', 'riz'))) === true && (await mod.getAll('receipts')).length === 3);
  check('unknown collection rejects', await mod.get('nope', 'a').then(() => false, () => true));
  check('date roundtrip', JSON.parse(await mod.get('receipts', 'b')).createdAt === '2026-12-07T09:00:00+00:00');

  // Réouverture avec une migration 2 (nouvelle instance du module = nouvelle connexion) : les données survivent, l'index apparaît.
  const mod2 = await import('/wasl-storage.js?second');
  r = await mod2.open('t', m2);
  // la première connexion reçoit versionchange et se ferme : l'ouverture ne doit pas être bloquée
  check('upgrade to v2 not blocked', r.failure === null, JSON.stringify(r));
  check('data survives upgrade', (await mod2.getAll('receipts')).length === 3);
  const idx = await new Promise(res => { const q = indexedDB.open('t'); q.onsuccess = () => { const names = [...q.result.transaction('receipts').objectStore('receipts').indexNames]; const v = q.result.version; q.result.close(); res({ names, v }); }; });
  check('index created, version 2', idx.names.includes('label') && idx.v === 2, JSON.stringify(idx));
  check('old connection closed itself', await mod.get('receipts', 'a').then(() => false, () => true));

  // Ouverture avec une version plus ancienne que la base : schemaTooNew
  const mod3 = await import('/wasl-storage.js?third');
  r = await mod3.open('t', m1);
  check('older app on newer db -> schemaTooNew', r.failure === 'schemaTooNew', JSON.stringify(r));

  // Ouverture bloquée par une connexion qui ne se ferme pas
  await new Promise(res => { const q = indexedDB.deleteDatabase('b'); q.onsuccess = q.onerror = res; });
  const hold = await new Promise(res => { const q = indexedDB.open('b', 1); q.onupgradeneeded = () => q.result.createObjectStore('receipts', { keyPath: 'id' }); q.onsuccess = () => res(q.result); });
  const mod4 = await import('/wasl-storage.js?fourth');
  r = await mod4.open('b', m2);
  check('held connection -> blocked', r.failure === 'blocked', JSON.stringify(r));
  hold.close();
  await new Promise(res => setTimeout(res, 100));
  r = await mod4.open('b', m2);
  check('retry after release succeeds', r.failure === null, JSON.stringify(r));

  // Persistance
  const p = await mod.requestPersistence();
  check('persistence answer is a known value', ['granted', 'denied', 'unsupported'].includes(p), p);

  // Pas d'IndexedDB
  const saved = Object.getOwnPropertyDescriptor(window, 'indexedDB');
  Object.defineProperty(window, 'indexedDB', { value: undefined, configurable: true });
  const mod5 = await import('/wasl-storage.js?fifth');
  r = await mod5.open('z', m1);
  check('no indexedDB -> unsupported', r.failure === 'unsupported', JSON.stringify(r));
  Object.defineProperty(window, 'indexedDB', saved ?? { value: indexedDB, configurable: true });

  // Migration inconnue
  await new Promise(res => { const q = indexedDB.deleteDatabase('u'); q.onsuccess = q.onerror = res; });
  const mod6 = await import('/wasl-storage.js?sixth');
  r = await mod6.open('u', [{ version: 1, description: 'x', operations: [{ kind: 'boom', collection: 'a' }] }]);
  check('bad migration -> unknown, nothing left', r.failure === 'unknown', JSON.stringify(r));
  return out;
});
let bad = 0;
for (const r of results) { console.log((r.ok ? 'PASS ' : 'FAIL ') + r.n + (r.ok ? '' : '  -> ' + r.extra)); if (!r.ok) bad++; }
await browser.close(); server.close();
console.log(bad ? `${bad} FAILED` : 'ALL PASSED'); process.exit(bad ? 1 : 0);

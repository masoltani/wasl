// Vérifie le module wasl-images.js dans un vrai navigateur. Hors CI : demande Playwright (Apache-2.0, outil de dev).
// Usage : npm i -g playwright && npx playwright install chromium && node tools/images-browser-test/run.mjs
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
  const mod = await import('/wasl-images.js');
  const png = async (w, h, color, transparent) => {
    const c = document.createElement('canvas'); c.width = w; c.height = h;
    const x = c.getContext('2d'); if (!transparent) { x.fillStyle = color; x.fillRect(0, 0, w, h); }
    const blob = await new Promise(r => c.toBlob(r, 'image/png'));
    return new Uint8Array(await blob.arrayBuffer());
  };
  const decode = async (base64) => {
    const bin = atob(base64); const bytes = new Uint8Array(bin.length); for (let i = 0; i < bin.length; i++) bytes[i] = bin.charCodeAt(i);
    const bmp = await createImageBitmap(new Blob([bytes], { type: 'image/jpeg' })); const s = { w: bmp.width, h: bmp.height }; bmp.close();
    return { bytes, ...s };
  };

  const big = await mod.resize(await png(3000, 2000, '#336699'), 'image/png', 1600, 0.85);
  check('large landscape is scaled to 1600 on the long side', big && big.width === 1600 && big.height === 1067, JSON.stringify(big && { w: big.width, h: big.height }));
  check('result is a JPEG', big && big.mime === 'image/jpeg' && big.data.startsWith('/9j/'));
  const decoded = await decode(big.data);
  check('the returned data really decodes to the announced size', decoded.w === 1600 && decoded.h === 1067);

  const tall = await mod.resize(await png(1000, 4000, '#993366'), 'image/png', 1600, 0.85);
  check('tall image is scaled on its height', tall.height === 1600 && tall.width === 400);

  const small = await mod.resize(await png(400, 300, '#669933'), 'image/png', 1600, 0.85);
  check('small image is never enlarged', small.width === 400 && small.height === 300);

  const clear = await mod.resize(await png(200, 100, '#000', true), 'image/png', 1600, 0.85);
  const clearDecoded = await decode(clear.data);
  const probe = document.createElement('canvas'); probe.width = 1; probe.height = 1;
  const bmp = await createImageBitmap(new Blob([clearDecoded.bytes], { type: 'image/jpeg' }));
  const px = probe.getContext('2d'); px.drawImage(bmp, 100, 50, 1, 1, 0, 0, 1, 1); const [r, g, b] = px.getImageData(0, 0, 1, 1).data;
  check('transparent areas become white', r > 240 && g > 240 && b > 240, `${r},${g},${b}`);

  check('garbage bytes give null', (await mod.resize(new Uint8Array([1, 2, 3, 4]), 'image/png', 1600, 0.85)) === null);
  check('empty content gives null', (await mod.resize(new Uint8Array([]), 'image/png', 1600, 0.85)) === null);
  return out;
});
let failed = 0;
for (const r of results) { if (!r.ok) failed++; console.log(`${r.ok ? 'OK  ' : 'FAIL'} ${r.n}${r.ok ? '' : ' ' + (r.extra ?? '')}`); }
console.log(failed ? `${failed} échec(s)` : `${results.length} vérifications réussies`);
await browser.close(); server.close(); process.exit(failed ? 1 : 0);

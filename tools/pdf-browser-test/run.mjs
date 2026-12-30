// Vérifie le module wasl-pdf.js (pdf.js) dans un vrai navigateur. Hors CI : demande Playwright (Apache-2.0, outil de dev).
// Usage : npm i -g playwright && npx playwright install chromium && node tools/pdf-browser-test/run.mjs
import { createRequire } from 'module';
const require = createRequire('/usr/lib/node_modules/');
let chromium;
try { ({ chromium } = require('playwright')); } catch { ({ chromium } = await import('playwright')); }
import http from 'http'; import fs from 'fs'; import path from 'path';
const dir = process.argv[2] ?? path.resolve(path.dirname(new URL(import.meta.url).pathname), '../../src/Wasl.Client.Web/wwwroot/js');

// Petit PDF écrit à la main : une page par taille, avec un rectangle noir de 100 x 100 points à (20, 20).
function buildPdf(sizes) {
  const objects = [];
  const add = body => { objects.push(body); return objects.length; };
  const catalog = add('');
  const pages = add('');
  const kids = [];
  for (const [w, h] of sizes) {
    const content = '0 0 0 rg 20 20 100 100 re f';
    const stream = add(`<< /Length ${content.length} >>\nstream\n${content}\nendstream`);
    const page = add(`<< /Type /Page /Parent ${pages} 0 R /MediaBox [0 0 ${w} ${h}] /Contents ${stream} 0 R >>`);
    kids.push(`${page} 0 R`);
  }
  objects[catalog - 1] = `<< /Type /Catalog /Pages ${pages} 0 R >>`;
  objects[pages - 1] = `<< /Type /Pages /Kids [${kids.join(' ')}] /Count ${sizes.length} >>`;
  let out = '%PDF-1.4\n'; const offsets = [];
  objects.forEach((body, i) => { offsets.push(out.length); out += `${i + 1} 0 obj\n${body}\nendobj\n`; });
  const xref = out.length;
  out += `xref\n0 ${objects.length + 1}\n0000000000 65535 f \n` + offsets.map(o => String(o).padStart(10, '0') + ' 00000 n \n').join('');
  out += `trailer\n<< /Size ${objects.length + 1} /Root ${catalog} 0 R >>\nstartxref\n${xref}\n%%EOF\n`;
  return [...Buffer.from(out, 'latin1')];
}
const twoPages = buildPdf([[595, 842], [226, 1700]]);

const mime = { '.mjs': 'text/javascript', '.js': 'text/javascript' };
const server = http.createServer((q, r) => {
  if (q.url === '/') { r.writeHead(200, { 'content-type': 'text/html' }); r.end('<!doctype html><title>h</title>'); return; }
  fs.readFile(path.join(dir, q.url.split('?')[0]), (e, d) => {
    if (e) { r.writeHead(404); r.end(); } else { r.writeHead(200, { 'content-type': mime[path.extname(q.url)] ?? 'application/octet-stream' }); r.end(d); }
  });
}).listen(0);
const browser = await chromium.launch();
const page = await browser.newPage();
page.on('console', m => console.log('  [console]', m.text()));
page.on('pageerror', e => console.log('  [pageerror]', e.message));
await page.goto(`http://localhost:${server.address().port}/`);
const results = await page.evaluate(async (twoPages) => {
  const out = []; const check = (n, ok, extra) => out.push({ n, ok: !!ok, extra });
  const mod = await import('/wasl-pdf.js');
  const pixels = async (base64) => {
    const bin = atob(base64); const bytes = new Uint8Array(bin.length); for (let i = 0; i < bin.length; i++) bytes[i] = bin.charCodeAt(i);
    const bmp = await createImageBitmap(new Blob([bytes], { type: 'image/jpeg' }));
    const c = document.createElement('canvas'); c.width = bmp.width; c.height = bmp.height;
    const x = c.getContext('2d'); x.drawImage(bmp, 0, 0); const w = bmp.width, h = bmp.height; bmp.close();
    return { w, h, at: (px, py) => Array.from(x.getImageData(px, py, 1, 1).data.slice(0, 3)) };
  };

  check('scaleFor an A4 page puts the long side at maxSide', Math.abs(mod.scaleFor(595, 842, 1600) * 842 - 1600) < 0.01);
  check('scaleFor a narrow receipt keeps 700 px of width', Math.abs(mod.scaleFor(226, 1700, 1600) * 226 - 425) < 1, String(mod.scaleFor(226, 1700, 1600) * 226));
  check('scaleFor never exceeds twice maxSide on the long side', mod.scaleFor(50, 1700, 1600) * 1700 <= 3200.01);

  const result = await mod.renderPages(new Uint8Array(twoPages), 1600, 0.85, 8);
  check('two-page PDF is read entirely', result.status === 'success' && result.total === 2 && result.pages.length === 2, JSON.stringify({ s: result.status, t: result.total }));
  const [a4, tall] = result.pages;
  check('A4 page: 1600 px on the long side', a4 && a4.height === 1600 && Math.abs(a4.width - 1131) <= 2, JSON.stringify(a4 && { w: a4.width, h: a4.height }));
  check('narrow tall page keeps a readable width', tall && Math.abs(tall.width - 425) <= 2 && Math.abs(tall.height - 3200) <= 2, JSON.stringify(tall && { w: tall.width, h: tall.height }));
  check('pages are JPEG', a4 && a4.mime === 'image/jpeg' && a4.data.startsWith('/9j/'));

  const first = await pixels(a4.data);
  const scale = first.h / 842;
  const inside = first.at(Math.round(70 * scale), Math.round(first.h - 70 * scale));
  const outside = first.at(Math.round(300 * scale), Math.round(300 * scale));
  check('the drawn square is black', inside.every(v => v < 40), inside.join(','));
  check('the rest of the page is white', outside.every(v => v > 240), outside.join(','));

  const tooMany = await mod.renderPages(new Uint8Array(twoPages), 1600, 0.85, 1);
  check('a PDF over the page limit is refused with its real page count', tooMany.status === 'tooManyPages' && tooMany.total === 2 && tooMany.pages.length === 0);

  const garbage = await mod.renderPages(new Uint8Array([1, 2, 3, 4, 5]), 1600, 0.85, 8);
  check('garbage bytes are unreadable', garbage.status === 'unreadable' && garbage.pages.length === 0);
  const empty = await mod.renderPages(new Uint8Array([]), 1600, 0.85, 8);
  check('empty content is unreadable', empty.status === 'unreadable');
  const truncated = await mod.renderPages(new Uint8Array(twoPages.slice(0, 30)), 1600, 0.85, 8);
  check('a truncated PDF is unreadable', truncated.status === 'unreadable');
  return out;
}, twoPages);
let failed = 0;
for (const r of results) { if (!r.ok) failed++; console.log(`${r.ok ? 'OK  ' : 'FAIL'} ${r.n}${r.ok ? '' : ' ' + (r.extra ?? '')}`); }
console.log(failed ? `${failed} échec(s)` : `${results.length} vérifications réussies`);
await browser.close(); server.close(); process.exit(failed ? 1 : 0);

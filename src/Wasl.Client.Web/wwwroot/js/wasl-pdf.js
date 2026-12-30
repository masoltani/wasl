// Rendu des pages d'un PDF en images JPEG, avec pdf.js (Apache-2.0, voir pdfjs/LICENSE). Aucun appel réseau :
// pdf.js et son worker sont servis avec l'application. Chargé à la demande par BrowserPdfRenderer.cs.
import * as pdfjs from "./pdfjs/pdf.min.mjs";

let configured = false;

function configure() {
  if (!configured) {
    pdfjs.GlobalWorkerOptions.workerSrc = new URL("./pdfjs/pdf.worker.min.mjs", import.meta.url).href;
    configured = true;
  }
}

function toBase64(blob) {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onerror = () => reject(reader.error);
    reader.onload = () => {
      const text = String(reader.result);
      resolve(text.slice(text.indexOf(",") + 1));
    };
    reader.readAsDataURL(blob);
  });
}

/**
 * Échelle de rendu d'une page : grand côté à maxSide pixels, mais un ticket très long et étroit (80 mm de large)
 * garde au moins 700 px de large pour rester lisible, sans dépasser deux fois maxSide sur le grand côté.
 */
export function scaleFor(width, height, maxSide) {
  const long = Math.max(width, height);
  const short = Math.min(width, height);
  return Math.min(Math.max(maxSide / long, 700 / short), (2 * maxSide) / long);
}

/**
 * Rend chaque page du PDF en JPEG sur fond blanc. Renvoie
 * { status: "success" | "unreadable" | "tooManyPages", total, pages: [{ data (base 64), mime, width, height }] }.
 * "unreadable" : fichier corrompu, protégé par un mot de passe, ou pas un PDF.
 */
export async function renderPages(bytes, maxSide, quality, maxPages) {
  configure();
  // pdf.js prend possession du tampon : on lui passe une copie.
  const task = pdfjs.getDocument({ data: new Uint8Array(bytes) });
  let doc;
  try {
    doc = await task.promise;
  } catch {
    await task.destroy().catch(() => {});
    return { status: "unreadable", total: 0, pages: [] };
  }

  try {
    if (doc.numPages > maxPages) {
      return { status: "tooManyPages", total: doc.numPages, pages: [] };
    }

    const pages = [];
    for (let number = 1; number <= doc.numPages; number++) {
      const page = await doc.getPage(number);
      const base = page.getViewport({ scale: 1 });
      const viewport = page.getViewport({ scale: scaleFor(base.width, base.height, maxSide) });
      const canvas = document.createElement("canvas");
      canvas.width = Math.max(1, Math.round(viewport.width));
      canvas.height = Math.max(1, Math.round(viewport.height));
      const context = canvas.getContext("2d");
      context.fillStyle = "#ffffff";
      context.fillRect(0, 0, canvas.width, canvas.height);
      await page.render({ canvasContext: context, viewport, canvas }).promise;
      page.cleanup();

      const blob = await new Promise(resolve => canvas.toBlob(resolve, "image/jpeg", quality));
      if (!blob) {
        return { status: "unreadable", total: doc.numPages, pages: [] };
      }

      pages.push({ data: await toBase64(blob), mime: "image/jpeg", width: canvas.width, height: canvas.height });
    }

    return { status: "success", total: doc.numPages, pages };
  } catch {
    return { status: "unreadable", total: 0, pages: [] };
  } finally {
    await task.destroy().catch(() => {});
  }
}

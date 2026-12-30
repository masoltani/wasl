// Réduction d'une image avant son envoi à l'IA, avec le canvas du navigateur. Aucune dépendance externe.
// Chargé à la demande par BrowserImageResizer.cs.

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
 * Réduit l'image à maxSide pixels sur le grand côté (jamais agrandie), l'oriente comme à l'écran (EXIF) et la
 * renvoie en JPEG sur fond blanc. Renvoie { data (base 64), mime, width, height }, ou null si l'image est illisible.
 */
export async function resize(bytes, mime, maxSide, quality) {
  let bitmap;
  try {
    bitmap = await createImageBitmap(new Blob([bytes], { type: mime }), { imageOrientation: "from-image" });
  } catch {
    return null;
  }

  try {
    const scale = Math.min(1, maxSide / Math.max(bitmap.width, bitmap.height));
    const width = Math.max(1, Math.round(bitmap.width * scale));
    const height = Math.max(1, Math.round(bitmap.height * scale));
    const canvas = document.createElement("canvas");
    canvas.width = width;
    canvas.height = height;
    const context = canvas.getContext("2d");
    context.fillStyle = "#ffffff";
    context.fillRect(0, 0, width, height);
    context.drawImage(bitmap, 0, 0, width, height);

    const blob = await new Promise(resolve => canvas.toBlob(resolve, "image/jpeg", quality));
    if (!blob) {
      return null;
    }

    return { data: await toBase64(blob), mime: "image/jpeg", width, height };
  } finally {
    bitmap.close();
  }
}

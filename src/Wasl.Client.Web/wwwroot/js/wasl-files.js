// Remise de fichiers à l'utilisateur : téléchargement et partage système. Aucune dépendance externe.
// Chargé à la demande par BrowserFileSaver.cs.

function toFile(name, mime, content) {
  return new File([content], name, { type: mime });
}

/** Vrai si le navigateur sait partager un fichier JSON (menu de partage du système, surtout sur mobile). */
export function canShareFiles() {
  try {
    if (typeof navigator === "undefined" || typeof navigator.share !== "function" || typeof navigator.canShare !== "function") {
      return false;
    }

    return navigator.canShare({ files: [toFile("test.json", "application/json", "{}")] });
  } catch {
    return false;
  }
}

/** Télécharge le fichier : lien temporaire sur un Blob. */
export function download(name, mime, content) {
  const url = URL.createObjectURL(new Blob([content], { type: mime }));
  try {
    const link = document.createElement("a");
    link.href = url;
    link.download = name;
    link.style.display = "none";
    document.body.appendChild(link);
    link.click();
    link.remove();
  } finally {
    // Laisse au navigateur le temps de démarrer le téléchargement avant de libérer l'adresse.
    setTimeout(() => URL.revokeObjectURL(url), 10000);
  }
}

/** Partage le fichier. Renvoie "shared", "cancelled" (fenêtre fermée) ou "failed" (non pris en charge ou erreur). */
export async function share(name, mime, content) {
  if (!canShareFiles()) {
    return "failed";
  }

  try {
    await navigator.share({ files: [toFile(name, mime, content)], title: name });
    return "shared";
  } catch (error) {
    return error && error.name === "AbortError" ? "cancelled" : "failed";
  }
}

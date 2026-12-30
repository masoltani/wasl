# Composants tiers fournis avec l'application

Les dépendances NuGet sont contrôlées par `tools/check-licenses.sh` (voir `docs/adr/0006-licences-des-dependances.md`).
Ce fichier liste ce qui est copié à la main dans le dépôt, donc hors de ce contrôle.

## pdf.js

- Fichiers : `src/Wasl.Client.Web/wwwroot/js/pdfjs/pdf.min.mjs` et `pdf.worker.min.mjs` (version « legacy » de pdfjs-dist 6.2.108, non modifiée).
- Usage : rendre en images les pages d'un PDF de ticket, dans le navigateur, sans appel réseau (US-018).
- Licence : Apache-2.0, copyright Mozilla Foundation. Texte complet : `src/Wasl.Client.Web/wwwroot/js/pdfjs/LICENSE`.
- Mise à jour : remplacer les deux fichiers par ceux de `legacy/build/` d'une nouvelle version de pdfjs-dist, relancer `node tools/pdf-browser-test/run.mjs`, et mettre à jour la version ci-dessus.
- Non fournis (pour garder l'application légère) : polices standard, cartes de caractères (cmaps) et modules wasm de pdf.js. Un PDF dont les polices ne sont pas incorporées, ou qui contient des images JPEG 2000, peut s'afficher moins fidèlement.

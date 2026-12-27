# Déployer Wasl sur GitHub Pages

Wasl est un site statique (Blazor WebAssembly) : GitHub Pages suffit, sans serveur. Le déploiement est fait par `.github/workflows/deploy.yml` à chaque push sur `main`.

## Ce qu'il faut savoir avant

- **Dépôt public ou offre payante.** GitHub Pages est gratuit pour un dépôt **public**. Un dépôt privé exige une offre payante (Pro, Team...). Un dépôt public rend le code visible : le `LICENSE` actuel (« Tous droits réservés ») reste valable, mais personne n'a le droit de réutiliser le code.
- **Adresse.** Par défaut : `https://<compte>.github.io/<depot>/`. L'application est alors dans un sous-dossier ; le workflow règle tout seul la base (`<base href>` et la constante `base` du service worker). Avec un domaine personnalisé, voir l'étape 6.
- **HTTPS** est fourni par GitHub : il est indispensable à l'installation de la PWA et au service worker.

## Étapes

1. **Repartir d'un état propre.** Si une ancienne tentative existe : dans `Settings > Pages`, mettre la source sur « None » ou la changer à l'étape 3 ; supprimer une éventuelle branche `gh-pages` (`Code > branches`), un ancien fichier `.github/workflows` de déploiement autre que `ci.yml` et `deploy.yml`, et un ancien `CNAME` si vous n'utilisez pas de domaine.
2. **Mettre le code à jour.** Appliquer les patchs dans l'ordre (`git am`), puis `git push origin main`. Les fichiers `ci.yml` et `deploy.yml` doivent être dans `.github/workflows/` sur la branche `main`.
3. **Activer Pages avec GitHub Actions.** `Settings > Pages > Build and deployment > Source` : choisir **GitHub Actions** (et non « Deploy from a branch »).
4. **Autoriser les workflows.** `Settings > Actions > General > Workflow permissions` : « Read repository contents » suffit ; le fichier demande lui-même les droits `pages` et `id-token`. Vérifier aussi que les Actions ne sont pas désactivées pour le dépôt.
5. **Lancer le déploiement.** Onglet `Actions` > workflow **Deploy** > `Run workflow` (ou pousser un commit). Les étapes sont : licences, build, tests, réglage de la base, publication, envoi. Le job `deploy` affiche l'adresse du site ; elle est aussi dans `Settings > Pages`. Au premier déploiement GitHub peut demander d'approuver l'environnement `github-pages` : l'approuver.
6. **(Optionnel) Domaine personnalisé ou `<compte>.github.io`.** Si l'application est à la racine du domaine : créer la variable de dépôt `PAGES_BASE_PATH` = `/` (`Settings > Secrets and variables > Actions > Variables`). Puis `Settings > Pages > Custom domain`, enregistrement DNS chez le fournisseur du domaine, et cocher « Enforce HTTPS » quand c'est proposé.
7. **Vérifier.** Ouvrir l'adresse : l'accueil s'affiche, `/achats` rechargé directement fonctionne, l'option « Installer » apparaît dans le navigateur, et après une première visite l'application s'ouvre hors ligne (mode avion). Pour une nouvelle version, publier puis rouvrir l'application : la bannière « nouvelle version prête » doit apparaître.

## En cas de problème

| Symptôme | Cause probable | Correction |
|---|---|---|
| Page blanche, erreurs 404 sur `_framework/...` | Base incorrecte, ou fichier `.nojekyll` absent | Vérifier la ligne « Base de l'application » dans le journal du job `build` ; elle doit valoir `/<depot>/` (ou `/` avec un domaine) |
| `/achats` donne une page 404 de GitHub | `404.html` absente | Elle est créée par le workflow ; vérifier l'étape « Prepare for GitHub Pages » |
| Le workflow ne se lance pas | Fichier hors de `.github/workflows/` ou branche autre que `main` | Corriger le chemin ; lancer à la main avec `Run workflow` |
| « Pages is not enabled » ou erreur 404 sur `deploy-pages` | Source non réglée sur « GitHub Actions » | Étape 3 |
| Dépôt privé : l'option Pages est grisée | Offre gratuite | Passer le dépôt en public ou changer d'offre |
| L'ancienne version reste affichée | Service worker : la nouvelle version attend votre accord | Cliquer « Recharger » dans la bannière, ou fermer tous les onglets de l'application |
| Le contrôle des licences échoue | Voir `tools/check-licenses.sh` et l'ADR 0006 | Ne pas contourner : lire le nom du paquet en cause |

## Notes

- Le workflow de déploiement relance les tests et le contrôle des licences : un échec empêche la publication.
- Les données des utilisateurs restent dans leur navigateur (IndexedDB) : un déploiement ne les touche pas. Une nouvelle adresse (autre domaine ou autre dossier) est une **autre origine**, donc un autre stockage vide : exporter la sauvegarde (US-009) avant de changer d'adresse, puis l'importer.

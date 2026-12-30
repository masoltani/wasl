# Journal des changements

Le format suit [Keep a Changelog](https://keepachangelog.com/fr/1.1.0/) et le versionnement [SemVer](https://semver.org/lang/fr/).
La version courante est définie dans `Directory.Build.props`.

## [Non publié]

### Ajouté

- Prendre un ticket en photo (US-017) : la tuile « Scanner un ticket » ouvre l'appareil photo, propose de refaire ou de valider la photo, permet d'ajouter une deuxième photo pour un ticket long (jusqu'à 4, lues ensemble), et garde l'import d'une image si l'appareil photo est refusé. La lecture réussie ouvre le brouillon à relire. `IReceiptExtractor.ExtractAsync` accepte plusieurs images.
- Repérer les lignes douteuses (US-016) : à la relecture d'un ticket, les lignes que l'IA a lues avec peu de confiance sont marquées « À relire », avec le pourcentage. Tu règles le seuil, tu passes d'une ligne douteuse à la suivante d'un bouton, et une ligne corrigée (ou confirmée par « C'est bon ») n'est plus signalée. `LineDoubt`, `ReviewSettingsService`.
- Être averti quand le ticket est incohérent (US-015) : si le total TTC ne correspond pas à la somme des lignes (remises déduites) ou au total HT + TVA, à plus de 0,02 € près, un encart montre l'écart en euros pendant la relecture, dans le détail et l'historique (« à vérifier »). Tu peux enregistrer quand même ; l'alerte disparaît dès que tu corriges. `TicketConsistency`.
- Créer un achat à partir de l'extraction (US-014) : après la lecture d'un ticket, « Créer un achat à partir de ce résultat » ouvre un brouillon prérempli que tu corriges (en-tête, lignes, paiements, adresse, HT, TVA, remise, fidélité) avec les totaux recalculés. Rien n'est compté avant « Enregistrer » ; tu peux abandonner le brouillon. Un achat identique déjà présent est signalé. L'achat enregistré est « Avec ticket ». `ReceiptDraft`, `TicketDetails`, `PurchaseService.FindDuplicateAsync`.
- Mesure de la qualité d'extraction (US-013) : un outil à lancer à la main compare la lecture de l'IA à une saisie de référence sur tes vrais tickets, pour deux ou trois modèles, et mesure lignes exactes, totaux exacts, tickets sans correction, durée et coût par ticket. Guide : `docs/mesure-extraction.md`. L'essai d'extraction affiche aussi les jetons consommés.
- Extraire les données d'un ticket (US-012) : « Plus » > Intelligence artificielle > Essayer l'extraction. Tu choisis une photo, elle est réduite sur ton appareil puis lue par ton IA, et tu vois ce qu'elle a compris (enseigne, date, totaux, articles, paiements, fidélité) avec des alertes si les montants ne collent pas. Une réponse inexploitable est redemandée une seule fois. Rien n'est ajouté à ton historique. `AiReceiptExtractor`, `ExtractionParser`, `ExtractionSchema`, module `wasl-images.js` (contrôle : `tools/images-browser-test/run.mjs`).
- Configurer mon IA (US-011) : « Plus » > Intelligence artificielle. Tu choisis ton fournisseur (préréglages ou adresse libre), ton modèle et ses capacités, et tu saisis ta clé : elle est chiffrée sur ton appareil avec une phrase secrète et ne s'affiche plus jamais. Un bouton teste la connexion et explique l'échec (clé refusée, quota, modèle introuvable, réseau ou accès navigateur refusé). Tu peux modifier ou supprimer la clé à tout moment. `AiConfigService`, `AiConnectionTester`, `BrowserSecretCipher`, module `wasl-secrets.js` (contrôle : `tools/secrets-browser-test/run.mjs`).
- Ajouter un achat simplement (US-062) : un accueil de l'ajout, une saisie rapide (enseigne en un geste, montant au pavé numérique, date, moyen de paiement) et un détail article par article avec suggestions tirées de tes achats passés, écart avec le total toujours visible. Le formulaire complet reste disponible pour plusieurs moyens de paiement. Scanner et importer arrivent bientôt. `AmountEntry`, `TextSearch`, `PurchaseService.SuggestItemsAsync`.
- Mise à jour à la demande (US-010) : bannière « nouvelle version prête » avec Recharger ou Plus tard, activation de la nouvelle version seulement après accord (`SKIP_WAITING`), page « Nouveautés » alimentée par ce journal. `IUpdateNotifier`, `BrowserUpdateNotifier`, `ChangelogParser`, module `wasl-updates.js` (contrôle avec un vrai service worker : `tools/updates-browser-test/run.mjs`).
- Sauvegarde et restauration (US-009) : export JSON versionné (achats, lignes, paiements, suppressions), import avec aperçu et fusion par date de modification, jamais de suppression, rappel de sauvegarde réglable sur l'accueil, enregistrement ou partage selon l'appareil. `BackupService`, `IFileSaver`, module `wasl-files.js` (contrôle : `tools/files-browser-test/run.mjs`), migration 2 (collection locale `settings`).
- Solution .NET 10 : `Wasl.Domain`, `Wasl.Application`, `Wasl.Client.Core`, `Wasl.UI` (bibliothèque Razor), `Wasl.Web` (hôte PWA).
- PWA installable avec manifeste, icônes et service worker hors ligne (US-002).
- Coquille de l'application : navigation, écran d'accueil, écran « Plus » avec la version (US-003).
- Dépenses du mois (US-008) : total, nombre d'achats et répartition par enseigne avec part en pourcentage, navigation mois précédent et suivant, état vide explicite, entrée « Dépenses » dans la navigation. `SpendingService`.
- Détail article par article (US-007) : lignes d'un achat (nom, quantité décimale, prix unitaire, remise, titre-restaurant, gain de fidélité, garantie 2 ans), total des lignes et écart, modification et suppression des lignes, affichage dans le détail. `ReceiptItem`, `ItemInput`.
- Historique des achats (US-006) : liste du plus récent au plus ancien avec filtres (enseigne, période, montant), détail, modification, suppression avec confirmation et annulation. `IRepository<T>.RestoreAsync`.
- Saisie d'un achat (US-005) : écran « Ajouter » (enseigne avec suggestions, date et heure, montant TTC, moyens de paiement multiples), validation (enseigne, date non future, montant positif, paiements cohérents), enregistrement hors ligne. Entité `Receipt`, `PurchaseService`.
- Énumérations stockées en texte dans IndexedDB.
- Stockage local IndexedDB (US-004) : `DocumentRepository<T>` derrière `IRepository<T>`, projet `Wasl.Client.Web` (module `wasl-storage.js`), migrations versionnées (`SchemaMigrations`), demande de stockage persistant, écran d'erreur si le stockage est indisponible, état de la persistance dans « Plus ».
- Contrôle du module IndexedDB dans un vrai navigateur : `tools/storage-browser-test/run.mjs` (hors CI).
- Dépôt en mémoire `InMemoryRepository<T>` et contrat `IRepository<T>` (suppression logique, dates gérées).
- Tests xUnit avec AutoFixture et AwesomeAssertions, structurés en Arrange / Act / Assert.
- Documentation : user stories, spécifications fonctionnelles et techniques, décisions d'architecture.
- Contrôle des licences de toutes les dépendances (`tools/check-licenses.sh`, exécuté par la CI) : seules les licences permissives sont acceptées.

### Corrigé

- Contrôle des licences : quatre dépendances transitives des tests (`Fare`, `xunit.abstractions`, `NETStandard.Library`, `Microsoft.NETCore.Platforms`), illisibles pour l'outil, sont ignorées par nom sous `tests/` uniquement, avec la justification dans `tools/check-licenses.sh` et l'ADR 0006.

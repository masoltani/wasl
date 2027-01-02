# Journal des changements

Ce journal est affiché dans l'application (« Plus » > Nouveautés). Il est écrit pour l'utilisateur : ce qui change pour lui, sans numéro d'US ni vocabulaire technique (le détail technique est dans `docs/`).

Le format suit [Keep a Changelog](https://keepachangelog.com/fr/1.1.0/) et le versionnement [SemVer](https://semver.org/lang/fr/).

**Règle : chaque livraison (US, correctif ou bug) ajoute ici, en tête, une version, et c'est le seul endroit à modifier.** La version de l'application est la première version numérotée de ce fichier (lue par `Directory.Build.props`). Nouvelle fonction : version mineure (0.X.0). Correctif ou bug : version de correctif (0.X.Y). Rubriques : « Nouveautés », « Améliorations », « Corrections ».

## [0.23.0] - 2027-01-02

### Nouveautés

- Un catalogue de produits (« Plus » > Catalogue) : tu peux créer, modifier et rechercher tes produits avec un nom lisible, une marque, une unité, une contenance, l'éligibilité titre-restaurant et la garantie de 2 ans.
- La recherche ignore les accents et les majuscules, et cherche aussi dans la marque.
- Supprimer un produit déjà utilisé dans tes achats est refusé, sauf si tu choisis un produit de remplacement : tes achats sont alors reportés dessus.
- Ton catalogue est inclus dans la sauvegarde de tes données.

## [0.22.0] - 2027-01-01

### Nouveautés

- La page « Nouveautés » indique la version de chaque changement et repère celle que tu utilises.

## [0.21.0] - 2027-01-01

### Améliorations

- Un seul formulaire pour ajouter, modifier et relire un achat. Les paiements, les articles et le ticket sont des sections que tu déplies.
- Les articles s'affichent en cartes compactes, une ligne par article. Touche une carte pour la modifier ; les suggestions restent proposées quand tu ajoutes une ligne.
- Le détail d'un achat est plus lisible : un résumé (enseigne, total, date, paiements) puis des sections repliables (articles, original du ticket, ticket, informations).
- Certains liens deviennent des boutons, le retour est une flèche en haut de page, et les boutons sont alignés à gauche (pleine largeur sur téléphone). Ceux de la file « Tickets à extraire » sont mieux placés.
- « Détailler » après une saisie rapide ouvre le formulaire de modification. L'ancienne page « Articles » et le petit formulaire « sans ticket » de l'accueil de l'ajout disparaissent : la saisie rapide les remplace.
- La touche Entrée n'enregistre plus l'achat par mégarde.

## [0.20.2] - 2027-01-01

### Corrections

- Fiabilisation interne des vérifications automatiques de la file « Tickets à extraire » (aucun changement visible).

## [0.20.1] - 2026-12-31

### Corrections

- Sur un ticket Carrefour, « 4* » ou « 6* » devant un article (code de rayon) n'est plus lu comme une quantité, et n'est plus recopié dans le nom.
- Un bon de réduction ne provoque plus un faux écart entre le total lu et le total calculé. Le champ s'appelle « Remise hors lignes (bon de réduction, coupon) ».

## [0.20.0] - 2026-12-31

### Nouveautés

- Scanner sans réseau : « Mettre en file » garde tes photos sur l'appareil. Elles sont lues au retour du réseau, ou quand tu le demandes (« Tickets à extraire »).
- Chaque ticket de la file montre son état (en attente, échec avec la cause, brouillon prêt) et peut être relu, réessayé ou supprimé. L'accueil signale les brouillons prêts.
- En ligne aussi, « Extraire plus tard » met un ticket de côté.

## [0.19.1] - 2026-12-30

### Corrections

- La date et l'heure choisies à la saisie d'un achat sont enfin prises en compte (saisie rapide et formulaire complet).

## [0.19.0]

### Nouveautés

- Avant d'enregistrer un ticket lu par l'IA, Wasl t'avertit si un achat identique existe déjà (même enseigne, même total, même heure à une minute près). Tu peux le conserver quand même ou annuler.

## [0.18.0]

### Nouveautés

- La photo ou le PDF d'origine du ticket peut être gardé avec l'achat, comme preuve d'achat (garantie). Tu le revois depuis le détail de l'achat. Il est effacé avec l'achat et peut être inclus dans la sauvegarde.

## [0.17.0]

### Nouveautés

- « Importer un fichier » accepte une image ou un PDF exporté depuis l'application d'une enseigne. Les PDF de plusieurs pages sont lus en entier.

## [0.16.0]

### Nouveautés

- « Scanner un ticket » ouvre l'appareil photo. Tu peux refaire une photo, ou en ajouter (jusqu'à quatre) pour un ticket long.

## [0.15.0]

### Nouveautés

- À la relecture d'un ticket, les lignes que l'IA a lues avec peu de confiance sont marquées « à relire ». Tu règles le seuil, et tu passes d'une ligne douteuse à l'autre.

## [0.14.0]

### Nouveautés

- Un avertissement s'affiche quand le total d'un ticket ne correspond pas à la somme des lignes ou à HT + TVA.

## [0.13.0]

### Nouveautés

- Après la lecture d'un ticket, tu relis et corrige le résultat dans le formulaire d'achat, puis tu l'enregistres : rien n'est ajouté à ton historique sans ton accord.

## [0.12.0]

### Nouveautés

- Un outil à lancer à part mesure la qualité de lecture d'un modèle d'IA sur tes propres tickets, pour choisir le plus fiable.

## [0.11.0]

### Nouveautés

- « Plus » > Intelligence artificielle > Essayer l'extraction : tu choisis une photo et tu vois ce que l'IA lit sur le ticket (enseigne, date, lignes, totaux, paiements).

## [0.10.0]

### Nouveautés

- « Plus » > Intelligence artificielle : tu choisis ton fournisseur (préréglages ou adresse libre), ton modèle et ta clé. La clé reste sur ton appareil, protégée par une phrase secrète, et n'est envoyée qu'à ton fournisseur. Un test vérifie la connexion.

## [0.9.0]

### Nouveautés

- Ajout d'un achat simplifié : un écran d'accueil de l'ajout, une saisie rapide (enseigne en un geste, montant au pavé numérique, date, moyen de paiement) et l'ajout des articles après coup, avec suggestions.

## [0.8.1]

### Corrections

- Publication automatique de l'application en ligne, à chaque version.

## [0.8.0]

### Nouveautés

- Quand une nouvelle version est prête, une bannière te le dit : tu choisis de recharger ou de le faire plus tard, sans perdre ce que tu saisis.

## [0.7.0]

### Nouveautés

- Sauvegarde et restauration : tu exportes tes achats dans un fichier, et tu les restaures avec un aperçu avant de fusionner. Un rappel te prévient quand la dernière sauvegarde est ancienne.

## [0.6.1]

### Corrections

- Correctif interne des contrôles automatiques des licences (aucun changement visible).

## [0.6.0]

### Nouveautés

- « Dépenses » : le total du mois, le nombre d'achats et la répartition par enseigne, avec navigation de mois en mois.

## [0.5.0]

### Nouveautés

- Le détail d'un achat peut lister les articles : nom, quantité, prix, remise, éligibilité titre-restaurant, garantie de 2 ans et gain de fidélité.

## [0.4.0]

### Nouveautés

- L'historique des achats, du plus récent au plus ancien, avec des filtres (enseigne, période, montant), le détail, la modification et la suppression annulable.

## [0.3.0]

### Nouveautés

- Saisie d'un achat : enseigne (avec suggestions), date et heure, montant et plusieurs moyens de paiement.

## [0.2.0]

### Nouveautés

- Tes achats sont enregistrés sur ton appareil et restent disponibles sans réseau.

## [0.1.0]

### Nouveautés

- Application installable sur le téléphone, qui fonctionne hors ligne, avec un accueil, une navigation et un écran « Plus » qui indique la version.

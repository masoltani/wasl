# Wasl — Spécifications techniques

Version 0.2 — 06/12/2026
Statut : brouillon à valider

Ce document décrit **comment** Wasl est construit. Ce qu'il fait est dans `specifications-fonctionnelles.md`, l'ordre de réalisation dans `user-stories.md`, les décisions structurantes dans `adr/`.

---

## 1. Plateforme

### 1.1 .NET 10 (LTS) pour démarrer, .NET 11 plus tard

| | .NET 10 | .NET 11 |
|---|---|---|
| Statut | Support à long terme (LTS) | Support standard (STS), environ deux ans |
| Sortie | Novembre 2025 | Novembre 2026 (annoncé avec .NET Conf) |
| Choix pour Wasl | **Oui** | Non pour l'instant |

Raisons de rester sur .NET 10 :

- C'est la version à support long : pas de migration forcée avant l'arrivée de la prochaine version LTS.
- .NET 11 est sorti il y a moins d'un mois. Il apporte des changements qui touchent directement Wasl : le paquet `Microsoft.Maui.Controls.Compatibility` n'est plus livré, **CoreCLR devient le runtime par défaut de MAUI**, ASP.NET Core 11 génère des documents OpenAPI 3.2 par défaut (changement cassant) et EF Core 11 exige .NET 11.
- Wasl vise MAUI Blazor Hybrid plus tard : mieux vaut attendre que ces changements soient digérés par les bibliothèques tierces.
- La migration est peu coûteuse car la plateforme est centralisée : `TargetFramework` dans `Directory.Build.props`, `sdk.version` dans `global.json`, versions dans `Directory.Packages.props`.

À réévaluer au premier correctif de .NET 11 ou à la sortie de la prochaine LTS, selon le calendrier annuel de Microsoft.

### 1.2 SDK et outillage

- SDK épinglé dans `global.json` (`10.0.100`, `rollForward: latestFeature`).
- `Directory.Build.props` : `net10.0`, `Nullable` activé, `ImplicitUsings`, `AnalysisLevel` à `latest`, build déterministe.
- Versions des paquets centralisées (`ManagePackageVersionsCentrally`) dans `Directory.Packages.props`. Les versions actuelles sont reprises du dépôt AlFariq et **sont à aligner sur le dernier correctif de .NET 10 au premier build**.
- Fichier solution au format `.slnx`.

---

## 2. Architecture

### 2.1 Vue d'ensemble

```mermaid
flowchart TB
    subgraph Hotes["Hôtes (un par plateforme)"]
        Web["Wasl.Web<br/>PWA Blazor WebAssembly"]
        Maui["Wasl.Maui (plus tard)<br/>MAUI Blazor Hybrid : Windows, macOS, Android, iOS"]
    end
    UI["Wasl.UI<br/>Bibliothèque Razor : toute l'interface"]
    Client["Wasl.Client.Core<br/>Dépôts, migrations, synchronisation, appels à l'IA"]
    ClientWeb["Wasl.Client.Web<br/>IndexedDB, caméra, fichiers du navigateur"]
    App["Wasl.Application<br/>Cas d'usage et interfaces"]
    Dom["Wasl.Domain<br/>Entités, règles, algorithmes"]
    Web --> UI
    Web --> Client
    Web --> ClientWeb
    ClientWeb --> Client
    Maui --> UI
    Maui --> Client
    UI --> App
    Client --> App
    App --> Dom
```

Règles de dépendance :

- Le **domaine** n'a aucune dépendance (ni paquet, ni plateforme).
- L'**application** dépend du domaine. Elle définit les interfaces dont elle a besoin (`IRepository<T>`, extraction, synchronisation).
- Le **client** (`Wasl.Client.Core`) implémente ces interfaces sans rien supposer de la plateforme : dépôts, migrations, synchronisation. Il n'a pas d'interface graphique.
- Ce qui touche **le navigateur** (IndexedDB, plus tard caméra et fichiers) vit dans `Wasl.Client.Web`. Un hôte MAUI ne le référence pas et fournit ses propres implémentations.
- L'**interface** (`Wasl.UI`) dépend de l'application et du domaine, jamais d'un hôte.
- Un **hôte** compose les services et fournit ce qui dépend de la plateforme.

### 2.2 Projets

| Projet | Contenu | Réutilisable par |
|---|---|---|
| `Wasl.Domain` | `Entity`, `AppInfo`, puis achats, lignes, produits, alias, familles, règles (cohérence, normalisation), algorithmes (rapprochement flou, optimiseur de courses) | Tous |
| `Wasl.Application` | `IRepository<T>`, `IStorageInitializer`, `StorageStatus`, puis cas d'usage (saisir un achat, valider un brouillon, calculer des statistiques), interfaces `IReceiptExtractor`, `ISyncRemote`, `ISecretCipher` | Tous |
| `Wasl.Client.Core` | `InMemoryRepository<T>`, `DocumentRepository<T>` et `IDocumentStore`, migrations du schéma (`SchemaMigrations`), puis file d'envoi, synchronisation, adaptateurs des fournisseurs d'IA | Web, Desktop, MAUI |
| `Wasl.Client.Web` | `IndexedDbDocumentStore`, `IndexedDbConnection`, module `wasl-storage.js` | Web seulement |
| `Wasl.UI` | Pages, composants, mise en page, ressources de traduction, CSS | Web, MAUI Blazor Hybrid |
| `Wasl.Web` | `Program.cs`, `index.html`, manifeste, icônes, service worker | — |
| `Wasl.Maui` (à créer) | Hôte natif et implémentations propres à la plateforme | — |

### 2.3 Ce que chaque hôte fournit

Certains services dépendent de la plateforme. Ils sont définis comme interfaces dans `Wasl.Application` et implémentés par l'hôte.

| Interface | Web (PWA) | MAUI |
|---|---|---|
| `IDocumentStore` (stockage, sous `IRepository<T>`) | IndexedDB par interopérabilité JavaScript (`Wasl.Client.Web`) | SQLite |
| `ISecretCipher` (chiffrement de la clé d'IA) | WebCrypto, clé dérivée d'une phrase secrète | `SecureStorage` |
| `IFilePicker` | `<InputFile>` | `FilePicker` de MAUI |
| `ICameraService` | `<InputFile capture="environment">` | `MediaPicker` de MAUI |
| `IShareService` | API Web Share, repli par téléchargement | `Share` de MAUI |
| `IConnectivity` | `navigator.onLine` et événements | `Connectivity` de MAUI |

Tant qu'un seul hôte existe, seules les interfaces réellement utilisées sont créées : on ne les ajoute pas par avance.

---

## 3. Pile technique

| Besoin | Choix | Raison |
|---|---|---|
| Interface | Blazor WebAssembly, composants Razor | Un seul langage (C#), logique réutilisable sur tous les hôtes |
| PWA | Modèle PWA de Blazor : manifeste, service worker, `service-worker-assets.js` | Installation, hors ligne, mise à jour à la demande |
| Stockage local | IndexedDB derrière `IRepository<T>`, par un petit module JavaScript maison | Pas de dépendance tierce ; même approche que AlFariq |
| Sérialisation | `System.Text.Json` | Intégré, schéma JSON dérivé des types avec `JsonSchemaExporter` |
| Validation de l'extraction | `System.Text.Json` en mode strict (membres inconnus refusés, annotations de nullabilité respectées) puis règles du domaine | Aucune dépendance ; le schéma envoyé à l'IA et la validation viennent des mêmes types |
| Appels à l'IA | `HttpClient` et une interface `IReceiptExtractor` ; un adaptateur par famille d'API | Aucun fournisseur imposé |
| Chiffrement de la clé | WebCrypto par interopérabilité JavaScript (PBKDF2 puis AES-GCM) | Disponible dans tous les navigateurs ; pas de clé en clair au repos |
| Réduction d'image | `canvas` par interopérabilité JavaScript | Blazor ne manipule pas les images nativement |
| PDF | Envoi direct si le modèle le lit ; sinon rendu en images avec pdf.js chargé à la demande | N'alourdit pas le démarrage |
| Rapprochement flou | Algorithme maison dans le domaine (trigrammes ou Jaro-Winkler) | Quelques dizaines de lignes ; fonctionne hors ligne |
| Serveur distant | Supabase : Postgres, authentification, stockage de fichiers, règles d'accès par ligne | Offre gratuite au départ ; pas de serveur à maintenir |
| Accès à Supabase | `HttpClient` direct (REST) derrière `ISyncRemote` ; le client C# communautaire est à évaluer | Limite la dépendance à un paquet non officiel |
| Statistiques | Calcul local à partir des données locales | Quelques milliers de lignes par an : pas de vue serveur nécessaire |
| Graphiques | HTML et SVG générés en Razor au début ; bibliothèque seulement si le besoin le justifie | Pas de dépendance prématurée |

### 3.1 Outils de test

| Outil | Rôle | Remarque |
|---|---|---|
| xUnit 2 | Tests unitaires | Version 2.9.x, compatible avec `AutoFixture.Xunit2` |
| AutoFixture | Données de test | Pour les valeurs dont le contenu n'importe pas |
| **AwesomeAssertions** | Assertions `.Should()` | Voir ci-dessous |
| bUnit (plus tard) | Tests de composants Razor | À ajouter avec les premières pages riches |
| Playwright | Module IndexedDB dans un vrai navigateur (`tools/storage-browser-test`), plus tard hors ligne et installation | Hors CI pour l'instant ; outil de développement (Apache-2.0) |

**FluentAssertions ou AwesomeAssertions.** Tu as demandé FluentAssertions. Depuis la version 8, FluentAssertions est sous licence commerciale pour un usage professionnel. AwesomeAssertions en est un fork maintenu sous licence Apache 2.0, avec la même API (seul l'espace de noms change : `using AwesomeAssertions;`). Comme Wasl peut s'ouvrir à d'autres et que AlFariq l'utilise déjà, **la solution utilise AwesomeAssertions**. Passer à FluentAssertions demande de changer le paquet dans `Directory.Packages.props` et les `using` des tests ; les assertions restent identiques. À vérifier : les conditions de licence en vigueur de FluentAssertions pour ton cas.

### 3.2 Licences des dépendances

Wasl peut être commercialisé : seules les licences permissives sont acceptées (MIT, Apache-2.0, BSD-2-Clause, BSD-3-Clause, ISC). Un contrôle automatique (`tools/check-licenses.sh`, outil `nuget-license` épinglé) tourne dans la CI sur toutes les dépendances, transitives et de test comprises. Décision : `adr/0006-licences-des-dependances.md`.

Vérifié à la source le 07/12/2026 :

| Composant | Licence | Livré dans l'application ? |
|---|---|---|
| ASP.NET Core et Blazor | MIT | Oui |
| xUnit | Apache-2.0 | Non (tests) |
| AutoFixture | MIT | Non (tests) |
| AwesomeAssertions 9.4.0 | Apache-2.0 | Non (tests) |
| nuget-license 4.0.19 | Apache-2.0 | Non (outil de CI) |

Non vérifié à la source : `Microsoft.Extensions.*`, SDK de test, lanceur de tests xUnit (attendus MIT), Pillow (génération des icônes, non livré), pdf.js et MAUI (prévus, pas encore utilisés). Le contrôle de la CI les couvre tous sauf pdf.js, qui n'est pas un paquet NuGet.

Hors bibliothèques : les conditions de l'offre Supabase et celles des fournisseurs d'IA s'appliquent à l'exploitation commerciale et sont à lire avant toute vente.

### 3.3 Convention de test

Chaque test est découpé en trois blocs commentés, dans cet ordre, même quand un bloc est vide :

```csharp
[Fact]
public async Task UpdateAsync_changes_the_stored_values_and_the_modification_date_only()
{
    // Arrange
    var (repository, clock) = CreateSut();
    var sample = NewSample();
    await repository.AddAsync(sample);
    clock.Advance(TimeSpan.FromHours(1));
    var edited = new Sample { Id = sample.Id, Label = "Nouveau libellé" };

    // Act
    await repository.UpdateAsync(edited);
    var stored = await repository.GetAsync(sample.Id);

    // Assert
    stored!.Label.Should().Be("Nouveau libellé");
    stored.UpdatedAt.Should().Be(_start.AddHours(1));
}
```

Règles : un test vérifie un comportement ; l'horloge s'injecte (`TimeProvider`) ; pas de réseau ni d'ordre d'exécution imposé ; nom `Methode_ou_sujet_comportement_attendu`.

---

## 4. Extraction par l'IA

### 4.1 Pipeline

1. **Capture** : photo (`<InputFile capture>`) ou import. L'image est réduite à environ 1 600 px sur le grand côté avant envoi pour limiter le coût et le délai.
2. **PDF** : envoyé tel quel si le modèle déclare lire les PDF, sinon rendu en images page par page.
3. **Appel** à l'IA avec un prompt fixe et un schéma JSON strict.
4. **Validation** : lecture stricte du JSON, puis règles du domaine (RG-02 cohérence des totaux). En cas d'échec, **une seule relance** avec l'erreur renvoyée au modèle.
5. **Rapprochement** avec le catalogue (§ 6).
6. **Relecture** par l'utilisateur, enregistrement local, mise en file pour la synchronisation.

### 4.2 Aucun modèle imposé

L'utilisateur saisit le point d'accès, le nom du modèle et ses **capacités** :

```csharp
public sealed record ModelCapabilities(bool ReadsImages, bool ReadsPdf, bool StructuredOutput);
```

| Capacité absente | Comportement |
|---|---|
| Sortie structurée | Le schéma est donné dans le prompt, la réponse est extraite puis validée, avec une relance en cas d'échec |
| Lecture de PDF | Les pages sont rendues en images avant envoi |
| Lecture d'images | Le modèle ne convient pas tel quel (une reconnaissance de texte locale serait une option à étudier plus tard) |

Un test de configuration (US-011) vérifie ces capacités avec un ticket d'exemple. La qualité d'extraction varie d'un modèle à l'autre : le modèle et la version du prompt sont enregistrés sur chaque ticket.

### 4.3 Appels depuis le navigateur

L'appel part du navigateur vers le fournisseur choisi, avec la clé de l'utilisateur. Points à vérifier fournisseur par fournisseur : **CORS**, et l'éventuel en-tête exigé pour autoriser l'accès depuis un navigateur. Si un fournisseur refuse les appels navigateur, une **fonction Edge Supabase** peut relayer l'appel sans conserver la clé ; la clé transite alors par ce relais, ce qui doit être dit à l'utilisateur.

### 4.4 Format de sortie

Je retiens le **JSON avec schéma strict** : les tickets sont imbriqués (ticket, lignes, paiements), ce que les sorties structurées gèrent nativement et que CSV ou YAML représentent mal. Le schéma est écrit à la main (`ExtractionSchema`) plutôt que dérivé par `JsonSchemaExporter`, pour éviter la réflexion une fois l'application réduite à la publication ; un test vérifie qu'il décrit exactement les propriétés des types (un seul endroit à tenir à jour, avec garde-fou).

Conventions : montants en **centimes entiers**, dates en **ISO 8601**, quantités en décimal ; un champ illisible vaut `null` avec un score de confiance, jamais une valeur inventée.

```json
{
  "ticket": {
    "date_achat": "2026-12-05T17:42:00+01:00",
    "enseigne": "Carrefour",
    "ville": "Lyon",
    "total_ttc_cts": 4870,
    "total_ht_cts": 4365,
    "total_tva_cts": 505,
    "remise_totale_cts": 320,
    "solde_fidelite_cts": 1240
  },
  "lignes": [
    {
      "nom_technique": "LAIT XD2S 1L",
      "quantite": 6,
      "unite": "piece",
      "prix_unitaire_cts": 105,
      "remise_cts": 0,
      "gain_fidelite_cts": 12,
      "eligible_titre_resto": true,
      "garantie_2_ans": false,
      "confiance": 0.92
    }
  ],
  "paiements": [
    { "methode": "Carte bancaire", "montant_cts": 3870 },
    { "methode": "Titre-restaurant", "montant_cts": 1000 }
  ]
}
```

---

## 5. Modèle de données

Chaque entité hérite de `Entity` : identifiant GUID version 7 créé côté client (triable par date, définitif même hors ligne), `CreatedAt`, `UpdatedAt`, `DeletedAt` (suppression logique), tous en UTC.

| Table | Portée | Champs principaux | Remarque |
|---|---|---|---|
| `stores` | Commune | nom, code, ville | Distance et exclusion vont dans `user_store_prefs` |
| `products` | Commune | nom lisible, marque, unité de mesure, contenance, `family_id`, éligibilité par défaut, garantie par défaut, statut (proposé ou validé), `created_by` | Articles du catalogue |
| `product_families` | Commune | nom | Regroupement pour les moyennes |
| `product_aliases` | Commune | `store_id`, nom technique normalisé, `product_id`, nombre de confirmations, statut | Unique sur (`store_id`, nom normalisé) |
| `receipts` | Privée ou foyer | `buyer_id`, `household_id`, `store_id`, `purchased_at`, totaux HT, TVA et TTC, remise, solde de fidélité, source (ticket ou manuel), `image_path`, statut (à vérifier ou validé), `visibility` (privé ou foyer), `budget_scope` (foyer, personnel ou hors budget), modèle et version du prompt | Un enregistrement par achat |
| `receipt_items` | Suit le ticket | `receipt_id`, `alias_id`, `product_id`, nom brut, quantité, unité, prix unitaire, remise, gain de fidélité, éligibilité titre-restaurant, fin de garantie | `product_id` vide tant que l'article n'est pas identifié |
| `payments` | Suit le ticket | `receipt_id`, méthode, montant | Plusieurs par ticket |
| `households` | Foyer | nom | Un foyer par utilisateur au plus |
| `household_members` | Foyer | `household_id`, `user_id`, rôle | Invitations et départs |
| `shopping_lists`, `shopping_list_items` | Foyer ou privée | `owner_id`, `household_id` (vide si personnelle), `product_id` ou `family_id`, quantité, contraintes | Liste de courses en cours |
| `user_store_prefs` | Privée | `user_id`, `store_id`, distance, favori, exclu | Préférences par enseigne |
| `settings` | Privée | fournisseur, point d'accès, modèle, capacités, préférences | **La clé d'IA reste locale** |

**Dès la V1, chaque donnée privée porte `user_id` et, si elle peut être partagée, `household_id`** (vide au départ) : les ajouter plus tard imposerait une migration pénible.

**Schéma local versionné.** Chaque évolution passe par une **nouvelle migration** ; une migration déjà livrée n'est jamais modifiée.

---

## 6. Rapprochement des articles

1. **Normalisation** du nom technique : minuscules, accents et ponctuation retirés, espaces unifiés.
2. **Recherche exacte** sur (enseigne, nom normalisé) dans les alias.
3. **Recherche floue** en cas d'échec, dans le domaine (hors ligne).
4. Pour les articles encore inconnus, **un seul appel groupé** à l'IA par ticket (enseigne, ligne brute, prix) qui propose nom lisible, marque, unité et famille.
5. **L'utilisateur confirme ou corrige** : chaque confirmation crée un alias, donc le catalogue s'enrichit à chaque ticket.

---

## 7. Statistiques et optimiseur de courses

- Les statistiques se calculent **localement** à partir des données locales.
- Prix comparés : **prix normalisé** (€/kg, €/L, €/unité) net de remise, avec la date de l'observation.
- Pour chaque article de la liste, l'optimiseur prend le dernier prix normalisé observé dans chaque enseigne.
- **Mode une seule enseigne** : total de la liste par enseigne, puis classement.
- **Mode plusieurs enseignes** : prix le plus bas par article, avec un coût réglable par enseigne supplémentaire (distance, temps).
- Les **contraintes** (enseigne exclue, marque imposée, titre-restaurant, distance) filtrent les candidats avant le calcul. Avec quelques enseignes, un calcul exhaustif simple suffit.
- Le calcul vit dans le **domaine** : testable sans interface ni stockage.

---

## 8. Synchronisation

- **Local d'abord** : les écritures vont d'abord en local, puis dans une file d'envoi rejouée dès que le réseau revient.
- Lecture **incrémentale** par `updated_at`.
- Conflit entre deux modifications : **la plus récente l'emporte** (suffisant pour un utilisateur seul ; à revoir si plusieurs appareils écrivent en parallèle).
- Les suppressions sont **logiques** (`deleted_at`) pour se propager.
- Les **tables communes** se lisent de façon incrémentale et se mettent en cache local. Une écriture concurrente sur le catalogue commun passe par une **proposition validée**, pas par la dernière modification, pour qu'une erreur ne se propage pas à tous.
- Les images partent en différé vers un **bucket privé**, rangé par `user_id`.
- Reprise sans doublon après une coupure en cours d'envoi (identifiants créés côté client).

---

## 9. Sécurité et confidentialité

- **Clé d'IA** : stockée chiffrée (WebCrypto, phrase secrète) dans IndexedDB ; jamais envoyée à Supabase, jamais écrite dans les journaux.
- **Règles d'accès par ligne** (Postgres) selon la portée :
  - tables communes : lisibles par tout utilisateur connecté, écriture limitée aux ajouts et propositions ;
  - tables privées : limitées à `user_id = auth.uid()` ;
  - tables de foyer : lisibles par les membres du foyer.
  Un achat privé n'entre jamais dans les statistiques du foyer.
- **Politique de contenu stricte** (CSP), aucun script tiers, dépendances verrouillées : c'est la défense principale contre un vol de clé par injection de script.
- Les paramètres indiquent que **le ticket est envoyé au fournisseur d'IA choisi**. Un ticket peut révéler un numéro de carte de fidélité ou les derniers chiffres d'une carte bancaire.
- **Export et suppression complets** des données, locales et distantes.
- Compte : authentification par e-mail ; l'application reste utilisable sans compte.

---

## 10. PWA

- **Manifeste** : nom, couleurs, affichage autonome, icônes 192, 512 et maskable (un test les vérifie).
- **Service worker** :
  - en développement : vide, pour ne jamais servir de fichiers périmés ;
  - publié : met l'application en cache après la première visite, sert `index.html` pour toute navigation interne, ne met en cache que les requêtes de même origine (les appels à l'IA et à Supabase passent toujours par le réseau).
- **Mise à jour à la demande** : la nouvelle version attend que l'utilisateur accepte (`SKIP_WAITING`), pour ne pas s'activer pendant une saisie (US-010).
- **Sous-dossier** : adapter `<base href>` dans `index.html` **et** la constante `base` de `service-worker.published.js`. Le workflow `deploy.yml` le fait avant la publication (jamais après : le service worker vérifie l'empreinte de `index.html`) ; procédure complète dans `docs/deploiement.md`.
- **iOS** : le stockage d'un site non installé peut être purgé après une période d'inactivité (à vérifier sur la version ciblée). Installer l'application sur l'écran d'accueil, demander le stockage persistant et proposer l'export régulier (US-009). Les notifications exigent l'application installée.

---

## 11. Qualité et tests

| Niveau | Ce qui est testé | Où |
|---|---|---|
| Unitaire | Règles du domaine, dépôts, migrations, normalisation, optimiseur | `tests/Wasl.Domain.Tests`, `tests/Wasl.Client.Core.Tests` |
| Adaptateur | Appels vers le module JavaScript, conversion des erreurs (faux navigateur) | `tests/Wasl.Client.Web.Tests` |
| Statique | Manifeste, icônes, service worker, clés de traduction | `tests/Wasl.Web.Tests` |
| Composants | Pages et formulaires | bUnit, à ajouter |
| Navigateur | IndexedDB réel : ouverture, doublon, migration 1 → 2, base trop récente, ouverture bloquée, persistance | `node tools/storage-browser-test/run.mjs` (21 contrôles, Chromium). Hors ligne et installation : à ajouter |
| Qualité d'extraction | 20 à 30 tickets réels contre une saisie de référence | À la demande, hors CI : `dotnet run --project tools/Wasl.ExtractionBenchmark` (US-013, `docs/mesure-extraction.md`) ; la logique de comparaison est testée dans `tests/Wasl.Application.Tests` |
| Licences | Toutes les dépendances NuGet sont sous licence permissive | `tools/check-licenses.sh`, dans la CI |

**Jalon de faisabilité (US-013).** Mesures : lignes exactes, totaux exacts, tickets sans correction, durée et coût par ticket, pour deux ou trois modèles. Proposition de seuil, à confirmer : **90 % de lignes exactes et moins de 2 minutes par ticket**. Le coût par ticket est à mesurer avant de promettre quoi que ce soit.

CI (`.github/workflows/ci.yml`) : restauration, contrôle des licences, build en Release, tests, publication de la PWA, contrôle de la présence du manifeste et du service worker.

---

## 12. Risques

| Risque | Effet | Parade |
|---|---|---|
| Extraction imparfaite (abréviations, poids variables, remises sur ligne séparée, consignes, plusieurs TVA) | Statistiques fausses | Relecture obligatoire, contrôle de cohérence, confiance par ligne, jalon US-013 |
| Normalisation des articles | Partie la plus longue du produit | Catalogue construit par confirmations, alias par enseigne, file « à identifier » |
| « Meilleur prix » = meilleur prix payé, pas prix en rayon | Conseil vieillissant | Afficher la date de la dernière observation |
| Périmètre large (scan, catalogue, statistiques, courses) | Dispersion | Livraison par US indépendantes, points de contrôle |
| Clé d'IA dans le navigateur | Vol de clé | Chiffrement, CSP stricte, aucune dépendance tierce |
| Fournisseur qui refuse les appels navigateur | Extraction impossible | Relais Edge, ou autre fournisseur |
| Purge du stockage sur iOS | Perte de données | Installation, stockage persistant, export régulier, synchronisation |
| Ouverture à d'autres utilisateurs | Coût d'hébergement (images) | Compression, plafonds (US-060) |
| Catalogue commun | Doublons, erreurs, détournement | Statut proposé ou validé, historique, annulation |
| Règles d'accès par foyer | Fuite entre membres | Tests de cas précis (achat privé, hors budget, départ d'un membre) avant d'ouvrir le partage |
| Changements de .NET 11 pour MAUI | Migration difficile | Rester en .NET 10 LTS (§ 1.1) |

---

## 13. Points ouverts

- Client C# communautaire pour Supabase, ou `HttpClient` direct ?
- Bibliothèque de graphiques, ou SVG maison ?
- Détecter la capacité des modèles automatiquement, ou la laisser déclarer ?
- Lecture locale des tickets (reconnaissance de texte) pour les modèles sans lecture d'images ?
- Hébergement de la PWA (GitHub Pages, Azure Static Web Apps, Cloudflare Pages ou autre) et nom de domaine.
- Choix de la licence avant ouverture.

---

## 14. Sources

- [InfoQ — .NET 11 : sortie, support standard de deux ans, changements pour MAUI, ASP.NET Core et EF Core](https://infoq.com/news/2026/11/dotnet-11-release)
- Dépôt de référence : `github.com/masoltani/alfariq` (structure de la solution, fichiers PWA, CI).

---

## 15. Stockage local (US-004)

**Couches.**

```text
IRepository<T>                      Wasl.Application   contrat vu par les cas d'usage
  DocumentRepository<T>             Client.Core        règles : dates, suppression logique, doublons
    IDocumentStore                  Client.Core        get / list / add / put de documents JSON, par collection
      IndexedDbDocumentStore        Client.Web         traduit en appels JavaScript
        wasl-storage.js             Client.Web         IndexedDB (un magasin d'objets par collection, clé « id »)
```

`InMemoryRepository<T>` reste disponible : même contrat, aucun stockage. `AddDocumentRepository<T>("collection")` enregistre le dépôt persistant, `AddRepository<T>()` le dépôt en mémoire.

**Documents.** Un document est l'entité sérialisée en JSON (`StorageJson.Options`, noms en camelCase : `Id` devient `id`, la clé du magasin). Les dates sont en ISO 8601 UTC. Changer ce format demande une migration des données.

**Migrations.** Le schéma est décrit en données (`SchemaMigrations.All`) : une liste de migrations numérotées 1, 2, 3, chacune avec des opérations (`createCollection`, `addIndex`). La version d'IndexedDB est celle de la dernière migration. À l'ouverture, le module applique seulement les migrations dont la version dépasse celle de la base. Règles :

- Une migration livrée ne se modifie jamais. Pour changer le schéma, on ajoute une migration à la fin.
- `SchemaMigrations.Validate` refuse un historique avec un trou, une opération vide ou un type inconnu.
- Le test `Migration_1_is_frozen` fige le contenu de la migration 1 ; chaque migration suivante devra avoir son propre test de ce genre.
- Une migration qui transforme des données (renommer un champ, par exemple) demandera un type d'opération de plus, ajouté au module et à `MigrationKinds`, avec ses tests dans le navigateur.

**Démarrage.** `StorageGate` (dans `MainLayout`) appelle `IStorageInitializer.InitializeAsync` avant d'afficher une page :

1. charge le module, ouvre la base, applique les migrations ;
2. si l'ouverture réussit, demande le stockage persistant (`navigator.storage.persist()`). Un refus ou l'absence de l'API ne bloque rien : l'écran « Plus » indique la réponse ;
3. si l'ouverture échoue, l'écran affiche un message adapté à la cause avec un bouton « Réessayer », jamais un écran vide.

| Cause | Origine | Message |
|---|---|---|
| `Unsupported` | IndexedDB absent ou interdit (navigation privée de certains navigateurs) | Utiliser une fenêtre normale ou un autre navigateur |
| `SchemaTooNew` | Base créée par une version plus récente | Recharger pour obtenir la dernière version |
| `BlockedByOtherTab` | Un autre onglet garde une ancienne version ouverte | Fermer les autres onglets puis réessayer |
| `Unknown` | Toute autre erreur (module introuvable, quota, migration en échec) | Recharger ; vérifier l'espace disponible |

**Mise à jour de l'application.** Quand une nouvelle version livre une migration, le premier onglet qui s'ouvre met la base à jour ; les anciens onglets reçoivent `versionchange` et ferment leur connexion (leurs écritures échouent alors avec `StorageUnavailableException` jusqu'au rechargement).

**Hors ligne.** Le module est un fichier statique de la bibliothèque `Wasl.Client.Web` (`_content/Wasl.Client.Web/js/wasl-storage.js`). Le manifeste des ressources du service worker l'inclut, et son filtre accepte les `.js`.

**Limites connues.**

- Les écritures de plusieurs entités à la fois ne sont pas atomiques entre elles (une transaction par appel). Les cas d'usage qui en auront besoin (ticket et lignes) enregistreront le ticket comme un seul document.
- `ListAsync` charge toute la collection. Suffisant pour des milliers de tickets ; les index (migration `addIndex`) serviront quand les statistiques en auront besoin.
- Le navigateur peut refuser l'écriture (quota atteint) : l'erreur remonte en `StorageUnavailableException`, que l'interface affichera avec l'US qui écrit.

---

## 16. Saisie d'un achat (US-005)

- **Entité `Receipt`** (`Wasl.Domain`) : `StoreName` (texte libre pour l'instant), `PurchasedAt` (UTC), `TotalCents` (TTC, en centimes), `Source` (`Manual` ou `Scanned`), `Payments` (liste de `Payment(Method, AmountCents)`). Stockée dans la collection `receipts` créée par la migration 1, donc **sans nouvelle migration**. Les champs de l'achat issus de l'IA (HT, TVA, remise, fidélité) s'ajouteront avec l'US-012 ; ajouter une propriété à un document n'exige pas de migration, les anciens documents prennent la valeur par défaut.
- **Règles** (`ReceiptRules.Validate`, dans le domaine) : enseigne non vide ; date non future ; total entre 0,01 € et 1 000 000 € ; chaque paiement positif ; somme des paiements égale au total quand il y en a. Le domaine renvoie des codes (`ReceiptError`), l'interface les traduit.
- **Cas d'usage** (`PurchaseService`, `Wasl.Application`) : `RecordAsync` convertit l'heure locale saisie en UTC avec `TimeProvider.LocalTimeZone`, normalise l'enseigne (espaces), complète une ligne de paiement unique sans montant avec le total, ignore les lignes sans montant quand il y en a plusieurs, valide puis enregistre. En cas de refus, rien n'est écrit. `KnownStoresAsync` fournit les suggestions d'enseignes (les plus fréquentes d'abord, casse ignorée).
- **Format des documents** : les énumérations sont écrites en texte (`"manual"`, `"mealVoucher"`). Renommer une valeur d'énumération demande une migration de données.
- **Interface** : page `/achats/nouveau` (entrée « Ajouter » de la barre de navigation). Les montants se saisissent en euros (`<input type="number" step="0.01">`) et s'affichent avec `Money.Format`, qui ne dépend pas de la culture du navigateur.

---

## 17. Historique des achats (US-006)

- **Écrans** : `/achats` (liste et filtres), `/achats/{id}` (détail, suppression), `/achats/{id}/modifier`. Le formulaire de saisie est le composant `PurchaseForm`, partagé par la création et la modification.
- **Service** : `PurchaseService.ListAsync(PurchaseFilter)` renvoie les achats actifs du plus récent au plus ancien. Les jours du filtre sont des **jours locaux** : « du 10 au 12 » va du 10 à 00:00 au 13 à 00:00, heure de l'appareil, converti en UTC. Montants et jours sont inclus. Le texte d'enseigne se cherche en « contient », casse ignorée (les accents comptent).
- **Modification** : `UpdateAsync` valide d'abord un achat candidat, puis recopie ses champs sur l'achat stocké. Rien n'est écrit si la saisie est refusée, et ce que le formulaire ne propose pas (origine, futures données du ticket) ne change pas.
- **Suppression annulable** : suppression logique (`DeletedAt`), donc `IRepository<T>.RestoreAsync` la défait. Une fois la page quittée, il n'y a plus de bouton d'annulation (les données restent en base jusqu'à la synchronisation et au nettoyage prévu plus tard).
- **Performance** : le filtrage et le tri se font en mémoire sur la collection chargée (quelques milliers d'achats restent instantanés), l'affichage est limité à 50 lignes puis « Afficher plus ». Si la collection grossit beaucoup, on ajoutera un index IndexedDB sur la date par une nouvelle migration.

---

## 18. Articles d'un achat (US-007)

- **`ReceiptItem`** (`Wasl.Domain`) : nom, quantité décimale, prix unitaire et remise en centimes, `MealVoucherEligible`, `LoyaltyGainCents` (null = pas de gain), `TwoYearWarranty`. Le montant d'une ligne est `arrondi(quantité × prix unitaire) − remise`. Les lignes vivent dans `Receipt.Items`, donc **dans le même document** que l'achat : une écriture, une transaction, rien à recoller. Un achat stocké avant l'US-007 se relit avec une liste vide : **pas de migration**.
- **Règles** (`ReceiptRules.Validate`) : nom non vide ; quantité > 0 et ≤ 100 000 ; prix ≥ 0 et ≤ 1 000 000 € ; remise ≥ 0 et ≤ montant de la ligne ; gain ≥ 0. Chaque problème est signalé une fois, même s'il touche plusieurs lignes. Le total des lignes **ne doit pas** égaler le total de l'achat : `ReceiptRules.ItemsTotalCents` sert à afficher l'écart.
- **Formulaire** : `ItemInput` (euros, champs vides = null). Une ligne entièrement vide est ignorée ; une ligne avec seulement une case cochée ou un champ rempli est contrôlée. Le prix vide est refusé par le service (`ItemPriceMissing`) parce que le domaine le lit comme 0 (un article offert est légitime).
- **Limite connue** : à la modification, les lignes sont reconstruites depuis le formulaire. Les données que le formulaire ne montre pas (liens vers le catalogue, à partir de l'US-022) devront être conservées par la modification à ce moment-là.

---

## 19. Dépenses du mois (US-008)

- **Calcul** : `SpendingService.GetMonthAsync(année, mois)` (`Wasl.Application`) charge les achats actifs, garde ceux dont `PurchasedAt` tombe entre le 1er du mois à 00:00 **heure de l'appareil** (converti en UTC) et le 1er du mois suivant, puis totalise et regroupe par enseigne (casse ignorée, orthographe la plus récente affichée). Tri par montant décroissant, puis par nom.
- **Ce qui compte** : tous les achats actifs, saisis à la main ou scannés. Les notions de budget (foyer, personnel, hors budget) et de visibilité n'existent pas encore ; elles filtreront ce calcul quand le foyer arrivera (RG-17 et RG-18).
- **Performance** : parcours de toute la collection en mémoire, comme l'historique. Un index sur la date (migration `addIndex`) viendra si le volume le demande.
- **Interface** : page `/depenses`. Le nom du mois vient de `LocalTime.FormatMonth` (indépendant de la culture du navigateur). Le mois suivant est désactivé sur le mois courant.

---

## 20. Sauvegarde et restauration (US-009)

- **Fichier** : JSON indenté `{ format: "wasl-backup", formatVersion, appVersion, schemaVersion, exportedAt, collections: { receipts: [...] } }`. Les documents sont ceux du stockage, tels quels (lignes et paiements inclus), triés par identifiant, **suppressions logiques comprises**. `formatVersion` change si la forme du fichier change ; `schemaVersion` est la version des migrations qui a produit les données.
- **Classement des collections** : `BackupFormat.BackedUpCollections` (exportées) et `LocalOnlyCollections` (propres à l'appareil : `settings`, plus tard la clé d'IA). Un test exige que chaque collection créée par une migration soit dans l'une des deux, une seule fois.
- **Réglages locaux** : entité `AppSettings` (un document, identifiant fixe, collection `settings`, migration 2) : dernier export, délai du rappel, report. Jamais exportée ni synchronisée.
- **Aperçu puis application** : `PreviewImportAsync` lit le fichier sans rien écrire et renvoie les problèmes (`NotJson`, `NotAWaslBackup`, `FormatTooNew`, `SchemaTooNew`, `UnknownCollection`, `InvalidDocument`) ou les comptes (ajoutés, mis à jour, inchangés). Un seul document invalide refuse tout le fichier. `ApplyImportAsync` n'accepte qu'un aperçu sans problème, revérifie chaque document au moment d'écrire, ne supprime rien et peut être rejoué sans doublon.
- **Règle de fusion** : par identifiant ; le document du fichier remplace le local seulement si son `updatedAt` est **strictement** plus récent. Égalité : le local reste. Un identifiant répété dans le fichier : la version la plus récente est gardée. Les identifiants doivent être des GUID en minuscules (forme de la clé de stockage).
- **Limite connue** : la comparaison se fait sur l'horloge des appareils ; un appareil dont l'heure est fausse peut faire gagner une ancienne version. Acceptable pour un usage familial ; la synchronisation (US-031) pourra utiliser un autre critère.
- **Fichier remis à l'utilisateur** : `IFileSaver` (`Wasl.Application`), implémenté pour le navigateur par `BrowserFileSaver` + `wasl-files.js` : téléchargement (Blob et lien temporaire) ou menu de partage (Web Share API avec fichier) si disponible, avec repli sur le téléchargement. Un partage annulé n'est pas compté comme un export.
- **Rappel** : dû si le délai est > 0, s'il existe des documents à sauvegarder, si le délai est écoulé depuis le dernier export (ou depuis la création des réglages si aucun) et si le rappel n'est pas reporté. Affiché sur l'accueil.
- **Tests** : `BackupServiceTests`, `BrowserFileSaverTests`, contrôles statiques de `wasl-files.js`, et dans un vrai navigateur `node tools/files-browser-test/run.mjs` (12 contrôles).

---

## 21. Mise à jour de l'application (US-010)

- **Principe** : le service worker publié ne s'active jamais tout seul (pas de `skipWaiting` à l'installation, pas de `clients.claim`). Une nouvelle version est téléchargée puis **attend** ; elle ne prend la main qu'après le message `SKIP_WAITING` envoyé quand l'utilisateur clique sur « Recharger ». Un test statique interdit tout autre appel à `skipWaiting`.
- **Détection** (`wasl-updates.js`, appelé par `BrowserUpdateNotifier`, contrat `IUpdateNotifier` dans `Wasl.Application`) : version déjà en attente au démarrage, ou installation terminée pendant la session, **à condition qu'un service worker contrôle déjà la page** (sinon c'est la première installation, pas une mise à jour). Recherche d'une nouvelle version au retour sur l'application et toutes les heures (`registration.update()`).
- **Activation** : `apply()` envoie `SKIP_WAITING`, puis la page se recharge au `controllerchange` **seulement si c'est elle qui l'a demandé**. Une autre fenêtre qui active la mise à jour ne recharge pas celle-ci sans accord.
- **Bannière** : `UpdateBanner` dans `MainLayout`, hors `StorageGate`. « Plus tard » masque la bannière pour la session ; au prochain démarrage la version en attente est de nouveau détectée et la bannière revient.
- **Hôtes** : le contrat `IUpdateNotifier` est indépendant du navigateur ; un hôte MAUI fournira le sien (magasin d'applications) ou aucun.
- **Journal des nouveautés** : `CHANGELOG.md` est embarqué dans `Wasl.UI` (ressource `CHANGELOG.md`), lu par `ChangelogParser` (format Keep a Changelog : `## [version] - date`, `### Rubrique`, puces). Écrire les puces du journal pour l'utilisateur, pas pour le développeur : c'est ce qu'il lit.
- **Tests** : `ChangelogParserTests`, `BrowserUpdateNotifierTests`, contrôles statiques (service worker, ressource embarquée, exports JS), et dans Chromium avec un vrai service worker `node tools/updates-browser-test/run.mjs` (13 contrôles : première installation silencieuse, version en attente, activation sur demande, rechargement, absence de service worker).
- **Non couvert** : le cache de `service-worker.published.js` n'est testé qu'à la main sur une publication ; à automatiser avec Playwright (hors ligne et installation).

## 22. Ajout d'un achat (US-062)

- **Routes** : `/achats/nouveau` (accueil de l'ajout : saisir, scanner (US-017, `/achats/scanner`), importer (US-018, `/achats/importer`), trois derniers achats), `/achats/rapide` (saisie rapide), `/achats/complet` (formulaire complet, plusieurs moyens de paiement), `/achats/{id}/modifier` (même formulaire ; la page `/achats/{id}/articles` a disparu avec l'amélioration de l'interface, § 36).
- **Principe** : pas de brouillon. La saisie rapide enregistre l'achat (`RecordAsync`, un seul paiement sans montant, qui reçoit le total) puis, au choix, ouvre le détail ; le détail relit l'achat et l'enregistre par `UpdateAsync` en conservant enseigne, date, total et paiements.
- **`AmountEntry`** (`Wasl.Application`) : valeur immuable du pavé numérique. Deux décimales au plus, pas de zéro de tête, une seule virgule, refus au-delà de `Money.MaxTotalCents`. Le montant saisi reste en texte jusqu'au calcul des centimes : aucune erreur d'arrondi.
- **`TextSearch`** : normalisation (minuscules, accents français retirés à la main, espaces réduits) sans `string.Normalize`, car la globalisation invariante de Blazor WASM peut ne pas le prendre en charge. `ContainsAllWords` : tous les mots de la requête, dans n'importe quel ordre.
- **`PurchaseService.SuggestItemsAsync(requête, enseigne, max)`** : regroupe les lignes d'achats actifs par nom normalisé. Ordre : nom commençant par la requête, puis même enseigne, puis le plus acheté, puis le plus récent, puis le nom. Prix pris dans la même enseigne s'il y en a, sinon le plus récent ; titre-restaurant et garantie repris de la ligne la plus récente. Remplacé par le catalogue à partir de US-022.
- **Détail des articles** : lignes compactes dépliables en place, zone d'ajout collante en bas (liste de suggestions dans la page, pas de fenêtre), un compteur écarte les réponses de suggestion arrivées dans le désordre, le focus revient sur le nom après chaque ajout.
- **`ReceiptErrors`** : composant commun d'affichage des erreurs de validation (formulaire complet, achat sans ticket, saisie rapide, détail).
- **Tests** : `AmountEntryTests`, `TextSearchTests`, `ItemSuggestionTests`. Les écrans Razor ne sont pas testés automatiquement (pas de bUnit dans la solution).

## 23. Configuration de l'IA (US-011)

- **Réglages** : `AppSettings.Ai` (`AiSettings` : préréglage, protocole, adresse, modèle, trois capacités, clé chiffrée). Ils vivent dans la collection locale `settings` : jamais exportés ni synchronisés, donc la clé chiffrée ne quitte pas l'appareil. Pas de migration : les anciens documents reçoivent des valeurs par défaut.
- **Protocoles** (`AiProtocol`) : `OpenAiCompatible` (`POST {adresse}/chat/completions`, `Authorization: Bearer`) et `AnthropicMessages` (`POST {adresse}/v1/messages`, `x-api-key`, `anthropic-version`, `anthropic-dangerous-direct-browser-access`). Les préréglages (`AiPresets`) ne contiennent que protocole et adresse, **aucun modèle**.
- **Chiffrement** : contrat `ISecretCipher` (Application), implémenté pour le web par `BrowserSecretCipher` et `wasl-secrets.js` : PBKDF2-SHA-256 (600 000 itérations, sel de 16 octets) puis AES-256-GCM (vecteur de 12 octets), résultat JSON versionné. Un mauvais mot de passe, un contenu modifié ou une version inconnue donnent `null`, pas une exception. WebCrypto n'existe qu'en connexion sécurisée : sinon `SecretCipherException`. Le module n'a aucune dépendance, ne touche ni au réseau ni au stockage ni à la console (test statique). Un hôte MAUI fournira son propre `ISecretCipher` (`SecureStorage`).
- **`AiConfigService`** : `SaveAsync` (valide l'adresse, le modèle, et la phrase secrète de 8 caractères au moins quand une clé est saisie ; une clé vide garde l'ancienne), `UnlockAsync`, `Lock`, `DeleteKeyAsync`, `TestAsync`. La clé déchiffrée reste en mémoire pour la session (US-012 la lira là). Elle n'est jamais renvoyée à l'interface.
- **`AiConnectionTester`** : requête minimale, délai de 30 s, adresse https obligatoire (http seulement vers localhost). Résultat : `AiTestOutcome` et code HTTP, jamais de texte du fournisseur. Un appel qui n'aboutit pas est `Blocked` : réseau coupé **ou** CORS, indiscernables depuis un navigateur ; le relais prévu par l'ADR 0004 reste la réponse si un fournisseur refuse les appels directs. Le corps JSON est écrit avec `JsonObject` (sans réflexion, sûr après réduction du code à la publication). Le service worker ne touche jamais aux appels vers un autre domaine.
- **Écran** : `/plus/ia` (`AiConfig.razor`), lien depuis « Plus ». Les champs de clé et de phrase secrète sont vidés après enregistrement.
- **Tests** : `AiEndpointTests`, `AiConnectionTesterTests`, `AiConfigServiceTests`, `BrowserSecretCipherTests`, contrôles statiques du module, et dans Chromium `node tools/secrets-browser-test/run.mjs` (11 contrôles : aller-retour UTF-8, mauvaise phrase, contenu modifié, sel et vecteur aléatoires).
- **Non couvert** : les appels réels vers les fournisseurs (clé et quota nécessaires) ; à vérifier à la main avec chaque préréglage, en particulier l'accès depuis un navigateur.

## 24. Extraction d'un ticket (US-012)

- **Contrats** (`Wasl.Application`) : `IReceiptExtractor.ExtractAsync(ExtractionImage)` renvoie un `ExtractionResult` (statut, ticket lu, alertes, réponse brute, problèmes, cause réseau, modèle, version du prompt, nombre d'appels). `IImageResizer` est fourni par l'hôte (canvas du navigateur : `BrowserImageResizer` et `wasl-images.js`).
- **Types lus** : `ExtractedReceipt` (`ticket`, `lignes`, `paiements`), noms JSON français du § 4.4, tout champ nullable. `ExtractedItem.LineTotalCents` = quantité × prix unitaire arrondi − remise.
- **Prompt et schéma** (`ExtractionSchema`) : prompt fixe en français, schéma strict recopié dedans (tous les champs obligatoires, `null` autorisé, `additionalProperties: false`). `PromptVersion` est à incrémenter à chaque changement du prompt ou du schéma ; elle est renvoyée avec chaque résultat. Le contenu du ticket est déclaré donnée, jamais instruction.
- **Appel** (`AiReceiptExtractor`) : refus avant tout appel si l'IA n'est pas configurée, si le modèle ne lit pas les images, ou si la clé n'est pas déverrouillée. Compatible OpenAI : image en `image_url` (data URL) et, si déclaré, `response_format: json_schema` strict. Anthropic : image en bloc `image` base 64, `max_tokens` 8192, schéma par le prompt seulement. Délai de 120 s. Une erreur du fournisseur n'est jamais relancée.
- **Lecture** (`ExtractionParser`) : on isole l'objet entre la première `{` et la dernière `}` (tolère balise de code et phrase autour), puis `System.Text.Json` strict (`UnmappedMemberHandling.Disallow`, nombres stricts). Problèmes bloquants : JSON absent ou invalide, section manquante, date non ISO 8601, montant négatif, quantité nulle ou négative, confiance hors de 0 à 1. Alertes non bloquantes (`ExtractionWarning`) : total absent, aucune ligne, lignes ≠ total (remise globale admise, 2 centimes de tolérance, RG-02), paiements ≠ total, HT + TVA ≠ TTC, ligne incomplète.
- **Relance** : au plus une, avec la réponse invalide puis la liste des problèmes (l'image n'est pas renvoyée). Au-delà : `InvalidResponse` avec les problèmes et la réponse brute.
- **Image** : grand côté ramené à 1 600 px (jamais agrandi), JPEG qualité 0,85 sur fond blanc, orientation EXIF appliquée. Aucune image n'est conservée.
- **Écran** : `/plus/ia/extraction` (`ExtractionTrial.razor`), sans écriture dans l'historique.
- **Tests** : `ExtractionSchemaTests` (le schéma décrit exactement les types), `ExtractionParserTests`, `AiReceiptExtractorTests` (forme des requêtes, relance unique, erreurs, clé absente des corps), `BrowserImageResizerTests`, contrôles statiques, et dans Chromium `node tools/images-browser-test/run.mjs` (8 contrôles : réduction, hauteur, pas d'agrandissement, transparence, images illisibles).
- **Non couvert** : la qualité réelle de lecture, mesurée par US-013 sur de vrais tickets ; les PDF (US-018) ; le HEIC sur les navigateurs qui ne le décodent pas.

## 25. Mesure de la qualité d'extraction (US-013)

- **Outil** : `tools/Wasl.ExtractionBenchmark` (console, dans la solution pour être compilée par la CI, mais jamais exécutée par elle). Il construit pour chaque modèle un `AiConfigService` en mémoire (la clé vient d'une variable d'environnement, rien n'est écrit) et un `AiReceiptExtractor` : exactement le chemin de l'application. Tickets traités un par un ; le dossier des tickets doit être hors de tout dépôt Git (refus sinon).
- **Logique testée en CI** (`Wasl.Application`) : `ExtractionComparer` (comparaison à la saisie de référence), `ModelSummary` et `ModelPricing` (agrégation et coût), `BenchmarkReport` (rapport Markdown, format invariant). Les jetons viennent de `ExtractionResult.Usage` (`usage` de la réponse du fournisseur, tous appels cumulés).
- **Définitions** : ligne exacte = nom normalisé, quantité, prix unitaire et remise identiques (ordre indifférent, appariement un à un) ; taux de lignes exactes = lignes exactes / max(lignes attendues, lues) ; totaux exacts = TTC, HT, TVA, remise totale (absente = 0) et solde de fidélité identiques ; ticket sans correction = enseigne, date à la minute, totaux, montants des paiements et lignes tous exacts.
- **Seuil de décision (proposé, à confirmer après la première mesure)** : au moins **90 % de lignes exactes** et moins de **2 minutes par ticket** en moyenne (`BenchmarkThresholds`). Si aucun modèle n'atteint le seuil, on ne bâtit pas la suite sur l'extraction telle quelle : autre modèle ou autre prompt (`PromptVersion`), puis nouvelle mesure.
- **Résultat de la première mesure** : à noter ici une fois faite (modèles comparés, date, version du prompt, taux, durée, coût) ; le modèle conseillé par défaut s'en déduit.
- **Limites** : l'outil envoie les images telles quelles (à réduire à 1 600 px avant) ; les tarifs sont ceux que l'on saisit ; la qualité sur le jeu de test ne garantit pas celle sur tous les tickets.

## 26. Créer un achat à partir de l'extraction (US-014)

- **Brouillon** : `ReceiptDraft.From(ExtractedReceipt, modèle, version du prompt, horloge)` produit les valeurs du formulaire de saisie détaillée (euros). Champ illisible : vide ; date illisible : minute courante ; quantité illisible : 1 ; remise nulle ignorée ; heure = celle imprimée, sans conversion. `PaymentMethods.FromLabel` rapproche le libellé (accents et casse ignorés, par mots entiers) de titre-restaurant, espèces, carte ou autre. `ReceiptDraftStore` (singleton) garde le brouillon en mémoire : perdu au rechargement, jamais écrit en stockage (RG-14). La persistance du brouillon n'est pas faite.
- **Données** : `Receipt.Ticket` (`TicketDetails`, tous champs nullables) : adresse, ville, total HT, TVA, remise totale, solde de fidélité (centimes), modèle, version du prompt. Un achat avec `Ticket` est `ReceiptSource.Scanned` (« Avec ticket »). Le document `receipts` gagne le champ `ticket` : la sauvegarde le copie tel quel, sans changement de version de format ni migration (un ancien achat n'a simplement pas le champ).
- **Service** : `RecordPurchaseCommand` gagne `Ticket` et `CheckDuplicate`. Montant de ticket négatif ou supérieur à `Money.MaxTotalCents` : `TicketAmountInvalid`. À la modification, un `Ticket` nul conserve celui de l'achat et la source ne change pas.
- **Doublon (RG-01)** : `FindDuplicateAsync` cherche un achat actif d'identifiant différent, même enseigne normalisée, même total, à `DuplicateTimeTolerance` (une minute) près (§ 32). Avec `CheckDuplicate`, l'enregistrement renvoie `PossibleDuplicate` sans rien écrire ; l'écran propose de conserver quand même ou d'annuler (§ 32).
- **Écran** : `/achats/brouillon` (`ReceiptDraftPage`) héberge `PurchaseForm` avec le paramètre `Draft` ; « Abandonner » vide le brouillon.
- **Tests** : `ReceiptDraftTests`, `PurchaseServiceTicketTests`, `ReceiptRulesTests`.
- **Non couvert** : point d'entrée depuis Scanner et Importer (US-017, US-018), alertes d'incohérence dans le formulaire (US-015, US-016).

## 27. Ticket incohérent (US-015)

- **Calcul** : `TicketConsistency.Check(...)` (Domain) renvoie un `TicketCheck` : écart des lignes (TTC − somme des lignes, ou TTC − (lignes − remise totale) si cet écart est plus petit en valeur absolue) et écart HT/TVA (TTC − (HT + TVA)). Un écart est nul (non calculable) sans lignes ou sans HT ou TVA. `NeedsReview` : un écart dépasse `ToleranceCents` = 2 (RG-02).
- **Pas de stockage** : l'état est déduit à chaque affichage (`TicketConsistency.Check(Receipt)`), donc « à vérifier tant que l'écart n'est pas résolu » sans champ ni migration. Les achats sans `Ticket` ne sont jamais « à vérifier ».
- **Affichage** : composant `TicketCheckNotice` dans `PurchaseForm` (en direct, quand le formulaire porte des infos de ticket), `PurchaseDetail` et mention dans `Purchases`. Aucun blocage à l'enregistrement.
- **Tests** : `TicketConsistencyTests`.
- **Non couvert** : écart entre paiements et total (déjà signalé par l'extraction, § 24), score de confiance par ligne (US-016), filtre « à vérifier » dans l'historique.

## 28. Lignes douteuses (US-016)

- **Score** : `ExtractedItem.Confidence` (0 à 1, § 24) est recopié dans `ReceiptDraft.ItemConfidences` (même ordre que `Items`, null si absent).
- **Règle** : `LineDoubt.IsDoubtful(confiance, seuil)` : confiance strictement inférieure au seuil ; sans score, jamais signalée.
- **Seuil** : `AppSettings.ReviewConfidenceThreshold` (0,8 par défaut), lu et écrit par `ReviewSettingsService` (refus hors de 0 à 1). Réglages locaux : ni exportés, ni synchronisés.
- **Formulaire** : chaque ligne du brouillon garde son `Original` ; elle est signalée tant que `ToInput() == Original`, qu'elle n'est pas confirmée (« C'est bon ») et que sa confiance est sous le seuil. « Ligne douteuse suivante » utilise `ElementReference.FocusAsync()` (aucun JavaScript propre), en bouclant.
- **Tests** : `ReviewSettingsTests`, `ReceiptDraftTests`.
- **Non couvert** : un score par champ (le schéma n'en donne qu'un par ligne), la conservation du signalement après enregistrement.

## 29. Photo d'un ticket (US-017)

- **Écran** : `/achats/scanner` (`ScanTicket.razor`). Deux `InputFile` : l'un avec `capture="environment"` (ouvre l'appareil photo arrière sur mobile), l'autre sans (galerie ou fichiers). Aucune API caméra (`getUserMedia`) n'est utilisée : l'autorisation relève du système, et le second champ couvre le refus. Comportement exact selon l'appareil à confirmer à la première utilisation (Android Chrome, iOS Safari et PWA installée).
- **Photos** : au plus `MaxPhotos` = 4, chacune lue (20 Mo au plus) puis réduite par `IImageResizer` (§ 24). Conservées en mémoire dans la page seulement ; quitter l'écran les perd. Refaire retire la dernière photo.
- **Extraction** : `IReceiptExtractor.ExtractAsync(IReadOnlyList<ExtractionImage>)`, un seul appel avec toutes les images en tête du premier message (OpenAI : plusieurs `image_url` ; Anthropic : plusieurs blocs `image`), puis le texte. `ExtractionSchema.BuildPrompt(n)` ajoute, pour n ≥ 2, une phrase indiquant un seul ticket lu de haut en bas ; avec une seule image c'est exactement le prompt existant, donc `PromptVersion` restait « 1 » à ce moment (elle passe à « 2 » avec BUG-002, § 35). La relance éventuelle ne renvoie pas les images (§ 24).
- **Suite** : succès → `ReceiptDraftStore` puis `/achats/brouillon` (§ 26) ; échec → message (mêmes causes qu'à l'essai) et photos conservées.
- **Tests** : `AiReceiptExtractorTests` (plusieurs images, deux protocoles, liste vide, prompt à une image inchangé).
- **Non couvert** : test sur appareils réels, recadrage ou redressement, conservation de l'original (US-019), import de PDF (US-018), lecture hors ligne différée (US-021).

## 30. Import d'un PDF (US-018)

- **Écran** : `/achats/importer`. Les écrans de scan et d'import partagent le composant `TicketIntake` (paramètre `Import`). Un seul champ `InputFile` (`image/*,application/pdf`).
- **Type** : `IntakeFiles.Detect(contenu, type annoncé)` : PDF si le contenu commence par `%PDF-` ; image si le type annoncé est `image/*` (la lecture réelle peut échouer ensuite : « format non lisible ») ; sinon refus. Un PDF choisi sur l'écran de scan (images seulement) est refusé.
- **Chemin direct** : si `AiSettings.ReadsPdf`, le PDF devient un `ExtractionImage` de type `application/pdf` envoyé tel quel : partie `file` avec data URL (`file_data`) en protocole compatible OpenAI, bloc `document` base 64 chez Anthropic. `AiReceiptExtractor` refuse avant tout appel : `PdfNotSupported` (PDF sans `ReadsPdf`) ou `ImagesNotSupported` (image sans `ReadsImages`). Le format `file` n'est pas accepté par tous les services compatibles OpenAI : à confirmer par fournisseur.
- **Chemin par images** : sinon `IPdfRenderer.RenderPagesAsync(pdf, 1600, 8)`, implémenté par `BrowserPdfRenderer` et le module `wasl-pdf.js` (pdf.js, § `THIRD-PARTY-NOTICES.md`). Chaque page est rendue sur fond blanc puis encodée en JPEG 0,85. Échelle : grand côté à 1 600 px, mais une page étroite garde au moins 700 px de large, sans dépasser 3 200 px sur le grand côté (`scaleFor`). Plus de 8 pages : `TooManyPages` avec le vrai nombre ; fichier corrompu, tronqué ou protégé : `Unreadable`. Les pages s'envoient ensemble comme au § 29 (prompt « ticket unique du haut vers le bas »).
- **Hors ligne** : le service worker publié met en cache les `.mjs` (ajout du motif) ; la CI vérifie que le worker pdf.js est publié et listé dans `service-worker-assets.js`. Surcoût du premier chargement : environ 1,8 Mo.
- **Tests** : `IntakeFilesTests`, `AiReceiptExtractorTests` (formes PDF, refus), `BrowserPdfRendererTests`, `node tools/pdf-browser-test/run.mjs` (13 contrôles avec le vrai pdf.js dans Chromium : PDF de deux pages, tailles, pixels, limite, fichiers illisibles).
- **Non couvert** : polices standard, cmaps et wasm de pdf.js (non fournis) ; mot de passe de PDF ; texte extrait directement du PDF sans passer par l'IA ; test de l'import sur appareils réels.

## 31. Originaux des tickets (US-019)

- **Données** : `Receipt.Originals` (liste de `StoredOriginal` : id, nom, type, taille) ne contient que des références. Le contenu est rangé à part, un document par fichier, dans la collection `receiptOriginals` (migration 3), sous le même identifiant : `{ id, createdAt, updatedAt, deletedAt, receiptId, name, mimeType, sizeBytes, data (base 64) }`. Les achats restent donc légers à lister et à charger ; le contenu n'est lu qu'à l'affichage (`GetAsync`).
- **Service** : `IReceiptOriginals`, implémenté par `ReceiptOriginals` (Client.Core) sur `IDocumentStore` : `AttachAsync` (refuse un fichier vide, un achat inconnu, plus de 8 Mo par achat), `GetAsync`, `MarkDeletedAsync` / `RestoreAsync`, `PurgeDeletedAsync`, `GetUsageAsync` (somme des références des achats actifs : pas besoin de lire les contenus).
- **Suppression** : `PurchaseService.DeleteAsync` marque les originaux supprimés (`deletedAt`, contenu gardé) ; `RestoreAsync` les rétablit. `PurgeDeletedAsync` remplace le contenu des originaux supprimés depuis plus de 24 h (`OriginalLimits.DeletionGrace`) par un texte vide, en gardant le document (le magasin de documents ne sait pas supprimer ; la trace garde la suppression fusionnable dans une sauvegarde). Il est appelé à l'ouverture de la page Sauvegarde. `IReceiptOriginals` est un paramètre facultatif de `PurchaseService` : sans lui, rien ne change.
- **Taille** : images conservées telles qu'envoyées à l'IA (§ 24 : 1 600 px, JPEG 0,85) ; PDF conservé tel quel jusqu'à `OriginalLimits.MaxPdfBytes` = 3 Mo, sinon `ReceiptDraft.OriginalsSkipped` et le brouillon l'indique. Un PDF rendu en pages garde le PDF d'origine, pas les pages.
- **Sauvegarde** : `BackupFormat.OptionalCollections` = `receiptOriginals` : exportée seulement par `IBackupService.ExportAsync(includeOriginals: true)`, toujours importable ; la version du format de fichier reste 1 (une sauvegarde sans originaux est identique à avant). La taille maximale d'un fichier importé passe de 20 à 100 Mo. Les références restent dans les achats même sans originaux : l'écran affiche « original absent de cet appareil ».
- **Écrans** : case et indicateur sur `ReceiptDraftPage` ; section « Original du ticket » dans `PurchaseDetail` (image affichée, PDF en lien `download`, sans API de fichier supplémentaire) ; usage et case « Inclure les originaux » dans `Backup`.
- **Limites connues** : `PurgeDeletedAsync` et l'export avec originaux lisent tous les originaux en mémoire (acceptable pour quelques centaines de tickets ; à revoir avec un stockage de fichiers séparé, par exemple OPFS) ; l'indicateur compte nos fichiers, pas le quota du navigateur ; les originaux ne se synchronisent pas (US-031) ; pas de recadrage ni d'ajout d'un original après coup à un achat déjà enregistré.
- **Tests** : `ReceiptOriginalsTests`, `PurchaseServiceOriginalsTests`, `BackupServiceTests` (export avec ou sans originaux, restauration), `SchemaMigrationsTests` (migration 3 figée, classement des collections).

## 32. Doublons (US-020)

- **Règle** : `PurchaseService.FindDuplicateAsync(candidat)` : achat actif d'un autre identifiant, enseigne égale après `TextSearch.Normalize`, même `TotalCents`, et `|écart d'heure| <= DuplicateTimeTolerance` (1 min, bornes comprises, comparaison à la tick près sur l'instant UTC, donc sans effet de bord entre deux minutes civiles). Plusieurs candidats : le plus proche dans le temps. Les achats supprimés sont ignorés. L'heure d'un ticket n'ayant pas de secondes, 17:42 et 17:43 sont des doublons, pas 17:42 et 17:44.
- **Résultat** : `RecordPurchaseResult.Duplicate` porte l'achat existant avec `ReceiptError.PossibleDuplicate` ; rien n'est écrit.
- **Écran** : `ReceiptDraftPage` garde la saisie en attente (`_pending`). « Conserver quand même » l'enregistre avec `CheckDuplicate = false` puis suit le même chemin qu'un enregistrement normal (rattachement de l'original, § 31). « Annuler » efface seulement l'avertissement. Un nouvel « Enregistrer » revérifie.
- **Périmètre** : brouillons issus de l'extraction seulement ; la saisie manuelle et la modification n'envoient pas `CheckDuplicate`.
- **Tests** : `PurchaseServiceTicketTests` (tolérance ±1 min, au-delà, total différent, achat supprimé, accents et casse, plus proche, achat existant renvoyé).

## 33. BUG-001 : date et heure de saisie

- **Symptôme** : choisir une date ou une heure dans le sélecteur d'un achat ne change rien ; la valeur par défaut revient.
- **Cause** : les deux champs (`PurchaseForm`, `QuickPurchase`) utilisaient `@bind` avec `@bind:format="yyyy-MM-ddTHH:mm"` sur `type="datetime-local"`. Blazor relit alors le texte du navigateur avec ce format *et la culture courante* ; si la lecture échoue, la valeur précédente est conservée sans aucune erreur, ce qui reproduit exactement le symptôme. La documentation Blazor déconseille d'ailleurs un format personnalisé pour les champs de date. Cause déduite de la lecture du code, non reproduite (aucun SDK .NET dans l'environnement de développement) : à confirmer par l'utilisateur.
- **Correction** : `DateTimeLocalInput` (composant, `Value`/`ValueChanged`) écrit la valeur avec `LocalDateTimeInput.Format` et la relit avec `LocalDateTimeInput.TryParse` : formats HTML normalisés (avec ou sans secondes ni fraction), culture invariante, secondes ignorées. Un texte illisible conserve l'ancienne valeur et affiche le texte reçu (`When_Invalid`), pour ne plus échouer en silence.
- **Tests** : `LocalDateTimeInputTests` (formats acceptés, refus, indépendance de la culture, aller-retour).

## 34. File « à extraire » (US-021)

- **Données** : `PendingScan` (Domain, collection locale `pendingScans`, migration 4, classée « propre à l'appareil » dans `BackupFormat`). Fichiers à envoyer (`ScanFile`), PDF d'origine éventuel, état (`Waiting`, `Failed`, `Ready`), dernière cause (`FailureStatus`, `FailureTransport`, `FailureHttpStatus`, `FailureDetail`), tentatives, résultat lu (`ExtractedJson`, modèle, version du prompt).
- **Service** : `ScanQueue` (Application). `EnqueueAsync`, `ProcessAsync(includeFailed)` (série, un seul passage à la fois via un sémaphore, s'arrête sur un échec d'environnement), `ProcessOneAsync`, `OpenDraftAsync` (reconstruit le `ReceiptDraft` avec `ScanId`), `RemoveAsync` (vide les fichiers puis supprime logiquement : le stockage n'efface pas physiquement), `StartAsync`.
- **Échec d'environnement** (`IsEnvironmentFailure`) : clé verrouillée ou absente, IA non configurée, fournisseur injoignable (`Blocked`, `Timeout`) : le ticket reste `Waiting`. `navigator.onLine` n'est qu'un indice, c'est pourquoi une coupure réelle est aussi traitée ainsi.
- **Réseau** : `INetworkStatus` ; `BrowserNetworkStatus` + `wasl-network.js` (événements `online`/`offline`). `ScanQueueRunner` (dans la barrière de stockage) appelle `StartAsync` pour que la file se vide quelle que soit la page.
- **Écrans** : `ScanQueuePage` (`/achats/a-extraire`), `ScanQueueBanner` (accueil), lien dans `NewPurchase`, boutons « Extraire plus tard » / « Mettre en file » dans `TicketIntake` (scan et import), `ScanFailureText` pour les causes.
- **Tests** : `ScanQueueTests`, `BrowserNetworkStatusTests`, migration 4 figée ; navigateur : `tools/network-browser-test` (4/4).

## 35. BUG-002 : préfixe de rayon et bon de réduction

- **Constat** (ticket Carrefour réel) : chaque ligne commence par « 4* » (alimentaire) ou « 6* » (entretien, non alimentaire), les sous-totaux étant « Total Alimentaire », etc. La vraie quantité est dans la colonne « P.U x QTE » (« 9,39x4 »). Le ticket porte aussi un « Bon Réduction » (1,50 €) qui n'est lié à aucun article, et un « Total des avantages » (13,87 €) qui additionne remises de lignes et bon.
- **Cause 1** : le prompt version 1 ne disait pas où se lit la quantité ; le modèle a pris « 4* » pour un nombre d'unités. Les remises de lignes et le bon étaient aussi confondus (rien n'expliquait quoi mettre dans `remise_totale_cts`).
- **Cause 2** : `TicketConsistency` admettait la remise du ticket pour l'écart des lignes, pas pour l'écart HT + TVA. Or un bon de réduction se déduit après calcul de la TVA : lignes nettes 127,67 €, bon 1,50 €, à payer 126,17 €, bases de TVA 118,48 € + TVA 9,19 € = 127,67 €. L'écart de 1,50 € ressortait donc des deux côtés.
- **Correction** : prompt « 2 » (quantité lue seulement dans une mention de quantité, sinon 1 ; préfixe « chiffre* » = code de rayon, ni quantité ni nom ; remises de lignes dans `remise_cts` pour toute la ligne ; `remise_totale_cts` réservé aux remises sans ligne, jamais un total d'avantages) et `TicketConsistency.Check` qui admet la remise du ticket aussi pour la TVA (même règle « si elle explique mieux l'écart »).
- **Limites** : le code de rayon n'est pas conservé (aucun champ « catégorie » dans le modèle ; à envisager avec le catalogue, R2). Le prompt change : les mesures du benchmark US-013 sont à refaire avec la version « 2 ». Le comportement du modèle sur ce ticket n'a pas été vérifié ici (aucun appel d'IA possible) ; seule la règle de vérification est testée.
- **Tests** : `TicketConsistencyTests` (cas Carrefour chiffré, remise inutile côté TVA), `ExtractionSchemaTests` (règles du prompt).

## 36. Amélioration de l'interface (UI-001)

- **Règle des boutons** : une action (ou un accès à un écran de travail) est un bouton ; le retour est `BackLink` (« ← destination », en haut de page) ; les groupes de boutons sont des `div.actions` (ligne qui passe à la ligne, pleine largeur sous 480 px) au lieu de paragraphes. Les boutons des entrées de la file « à extraire » ne sont plus coincés dans la grille des listes (`.queue__item`).
- **Un seul formulaire** : `PurchaseForm` sert à créer, modifier et relire un brouillon. Ce n'est plus un `<form>` (Entrée n'enregistre plus par mégarde). Sections repliables (`details.section`) : paiements (ouverte s'il y en a), articles (ouverte s'il y en a ou en modification), ticket (ouverte pour un brouillon). Les articles sont édités par `ItemsEditor` (cartes repliées, ouvertes au toucher, saisie d'une ligne avec suggestions, lignes douteuses du § 28), repris de l'ancienne page « Articles » qui est supprimée. « Détailler » de la saisie rapide mène à `/achats/{id}/modifier`. `ItemRow` est la ligne en cours de saisie.
- **Accueil de l'ajout** : le mini-formulaire « sans ticket » (doublon de la saisie rapide) est retiré ; « Saisie complète » et « Tickets à extraire » sont des boutons.
- **Détail d'un achat** : carte résumé (enseigne, total, date et source, moyens de paiement en pastilles), actions, puis sections repliables : articles (une ligne compacte par article, ouverte), original, ticket, informations (création, modification, modèle d'IA). 
- **Limites** : rien n'a été vu à l'écran (aucun navigateur pour le .NET dans l'environnement) ; la ligne en cours dans la zone « nouvelle ligne » n'est pas enregistrée si on enregistre l'achat sans l'avoir ajoutée avec « + ».

## 37. Version et nouveautés (0.22.0)

- **Source unique** : `CHANGELOG.md`. `Directory.Build.props` calcule `Version` avec l'expression MSBuild `Regex.Match(ReadAllText(CHANGELOG.md), '(?m)^## \[(\d+\.\d+\.\d+)\]')` : la première version numérotée du fichier (le journal va du plus récent au plus ancien). Repli « 0.0.0 » si le fichier ou la version manque. `AppInfo.Version` lit l'assembly comme avant.
- **Règle** : chaque livraison ajoute une version en tête du journal (fonction : 0.X.0 ; correctif ou bug : 0.X.Y ; 1.0.0 à la première version publique). Historique reconstitué : 0.1.0 (coquille) à 0.22.0, une version par livraison.
- **Nouveautés** : `WhatsNew` affiche « Version X · jj/mm/aaaa » pour chaque version (la date est facultative), et « (installée) » pour celle de l'application. Le journal est rédigé pour l'utilisateur final, sans numéro d'US, de bug ni jargon ; le détail technique reste dans ce document.
- **Tests** : `ChangelogFileTests` (version de l'application = première version du journal, versions numérotées et strictement décroissantes, au moins une rubrique par version, aucun numéro d'US ou de bug dans les entrées). Limite : l'expression MSBuild n'a pas pu être exécutée ici (pas de SDK .NET) ; si elle échoue, la version vaut « 0.0.0 » et le premier test le signale.

## 38. Catalogue de produits (US-022, version 0.23.0)

- **Domaine** : `Product` (`Name`, `Brand?`, `Unit` parmi pièce/kg/g/L/cL/mL, `Content?`, `MealVoucherEligible`, `TwoYearWarranty`). `ReceiptItem` reçoit `Guid? ProductId` (dernier paramètre, facultatif : les anciens documents restent lisibles). Rien ne le renseigne avant l'US-023.
- **Stockage** : migration 5 (collection `products`, gelée par un test), déclarée « sauvegardée » dans `BackupFormat` ; dépôt `IRepository<Product>` enregistré dans `Program.cs`.
- **Service** : `ProductService` (`GetAsync`, `ListAsync(query)`, `CreateAsync`, `UpdateAsync`, `UsageAsync`, `DeleteAsync(id, replacementId?)`). Validation : nom obligatoire (150 max), marque 100 max, contenance dans ]0 ; 1 000 000]. Doublon = même (nom, marque) normalisés (accents, casse, espaces), hors le produit lui-même.
- **Recherche** : tous les mots saisis doivent figurer dans « nom marque » normalisé ; tri par nom normalisé.
- **Suppression** : produit utilisé par des achats actifs → `InUse` avec le décompte (achats, lignes) ; avec un produit de remplacement valide, les lignes sont reportées puis le produit est supprimé (suppression logique) ; remplacement inconnu ou identique → `ReplacementInvalid`, rien ne change. Les achats supprimés ne comptent pas.
- **Interface** : `Catalogue`, `ProductEdit`, `ProductText` ; entrée dans « Plus ». Les suggestions de saisie restent issues de l'historique jusqu'à l'US-024.
- **Limites** : rien n'a été compilé ni vu à l'écran (pas de SDK .NET ici) ; les modifications d'un achat reconstruisent les lignes depuis le formulaire, donc un `ProductId` serait perdu à la modification (à traiter en US-023).

# ADR 0006 — Dépendances : licences permissives uniquement, contrôlées par la CI

Statut : proposé — 07/12/2026

## Contexte

Wasl peut être commercialisé un jour. Une licence de dépendance qui change (FluentAssertions est passé de l'Apache 2.0 à une licence commerciale avec la version 8) ou qui interdit l'usage commercial peut bloquer ou renchérir ce projet après coup.

## Décision

- Seules les licences **MIT, Apache-2.0, BSD-2-Clause, BSD-3-Clause et ISC** sont acceptées pour les paquets NuGet, y compris les dépendances transitives et celles des tests.
- Le contrôle est automatique : `tools/check-licenses.sh` utilise l'outil `nuget-license` (version épinglée dans `.config/dotnet-tools.json`) et la CI échoue en cas d'écart.
- Le script vérifie lui-même que l'outil signale bien une licence non autorisée (autotest), pour ne pas donner une fausse assurance si son code de sortie n'est pas fiable.
- Ajouter une licence à la liste, ou ignorer un paquet, est une décision écrite ici ou dans le commentaire du script.
- Pour les tests, AwesomeAssertions (Apache-2.0) remplace FluentAssertions 8.

## Exception pour quatre paquets de test (26/12/2026)

Au premier passage de la CI, quatre dépendances transitives des **projets de test** ont été signalées « illisibles » parce qu'elles ne déclarent qu'une adresse de licence : `Fare` et `NETStandard.Library` 1.6.1 / `Microsoft.NETCore.Platforms` 1.1.0 (tirés par AutoFixture), `xunit.abstractions` (tiré par xUnit).

- Ils sont ignorés **par nom et uniquement sous `tests/`** (liste `TEST_ONLY_UNREADABLE` dans `tools/check-licenses.sh`). Le code livré (`src/`) n'a aucune exception : si l'un d'eux y apparaissait, la CI échouerait.
- Raison : ils servent à compiler et exécuter les tests, ne sont ni livrés ni redistribués, donc leur licence ne pèse pas sur une commercialisation.
- **Ce qui est vérifié et ce qui ne l'est pas.** `Fare` : indiqué MIT par une fiche de suivi de dépendances, fichier de licence non lu. `xunit.abstractions` : dépôt xUnit, fichier non lu. Les deux paquets Microsoft : l'adresse `fwlink/?LinkId=329770` a désigné la « Microsoft .NET Library License » (propriétaire gratuite, avec conditions de redistribution), puis, depuis 2024, une page qui précise n'être pas une licence ; Microsoft n'a pas tranché pour ces paquets. On ne les déclare donc **pas** MIT.
- À revoir si un de ces paquets quitte les tests, ou si AutoFixture et xUnit publient des versions qui ne les tirent plus (la liste pourra alors se vider).

## Composant JavaScript copié à la main : pdf.js (30/12/2026)

`pdf.js` (Mozilla, **Apache-2.0**, licence lue dans le paquet et en tête du fichier) est copié dans `wwwroot/js/pdfjs/` pour rendre les pages d'un PDF (US-018). Il n'est pas vu par `check-licenses.sh` : il est donc listé dans `THIRD-PARTY-NOTICES.md`, avec sa licence à côté des fichiers. Tout nouveau composant copié à la main doit y être ajouté.

## Conséquences

- Un ancien paquet qui ne déclare qu'une adresse de licence est signalé « illisible » : sa licence se lit à la main avant de l'ignorer.
- Le contrôle ne voit que les paquets NuGet : les scripts JavaScript, polices et images ajoutés à la main restent à vérifier à la main.
- Le contrôle ne remplace pas la lecture des conditions des services externes (hébergement, fournisseurs d'IA).
- Au premier passage de la CI, vérifier que l'autotest réussit ; sinon adapter le script avant de s'y fier.

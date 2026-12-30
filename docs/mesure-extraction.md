# Mesurer la qualité d'extraction (US-013)

Ce guide décrit comment décider, sur des tickets réels, si l'extraction par IA tient la route avant de construire la suite. L'outil se lance à la main : la CI ne l'exécute jamais (il demande des clés d'API et des tickets réels).

## 1. Constituer le jeu de test

- **20 à 30 tickets réels**, de trois ou quatre enseignes, avec des tickets longs, froissés, avec remises et plusieurs taux de TVA.
- **Dossier hors de tout dépôt Git**, par exemple `~/wasl-tickets-reels/`. Ces tickets contiennent des données personnelles : l'outil refuse de tourner si le dossier est dans un dépôt Git, et `.gitignore` écarte `tickets-reels/`, `*.verite.json`, `*.brouillon.json` et `resultats/` par précaution.
- Une image par ticket (`.jpg`, `.jpeg`, `.png` ou `.webp`), **déjà réduite à environ 1 600 px** sur le grand côté, comme le fait l'application avant l'envoi. L'outil envoie les fichiers tels quels. Nom libre : `carrefour-01.jpg`.
- Pour chaque image, la **saisie de référence** `carrefour-01.verite.json`, faite à la main d'après le ticket papier, au format du schéma d'extraction (voir § 4.4 des spécifications techniques). Les montants sont en centimes entiers, un champ absent du ticket vaut `null`.

### Gagner du temps : les brouillons

Plutôt que d'écrire chaque saisie de zéro, lance l'outil avec `--brouillons` : pour chaque image sans saisie de référence, il demande une extraction au **premier modèle** de la configuration et écrit `carrefour-01.brouillon.json`. **Corrige-le entièrement d'après le ticket papier** (ne fais pas confiance à l'IA), puis renomme-le en `.verite.json`. Un brouillon non corrigé fausserait la mesure en faveur du modèle qui l'a produit.

## 2. Configurer les modèles

Un fichier JSON, hors dépôt lui aussi. Les clés ne s'y écrivent **jamais** : on y nomme la variable d'environnement qui les contient.

```json
{
  "tickets": "/chemin/vers/wasl-tickets-reels",
  "models": [
    {
      "name": "Modèle A",
      "protocol": "OpenAiCompatible",
      "endpoint": "https://api.exemple.com/v1",
      "model": "nom-du-modele",
      "readsImages": true,
      "structuredOutput": true,
      "apiKeyVariable": "WASL_CLE_A",
      "inputPricePerMillion": 1.0,
      "outputPricePerMillion": 4.0,
      "currency": "EUR"
    },
    {
      "name": "Modèle B",
      "protocol": "AnthropicMessages",
      "endpoint": "https://api.anthropic.com",
      "model": "nom-du-modele",
      "readsImages": true,
      "apiKeyVariable": "WASL_CLE_B"
    }
  ]
}
```

- Deux ou trois modèles à comparer. Les tarifs (par million de jetons) sont facultatifs : **sans tarif, le coût n'est pas estimé**. Aucun prix n'est préenregistré, ils changent trop souvent ; relève-les chez le fournisseur le jour de la mesure.
- `protocol` : `OpenAiCompatible` ou `AnthropicMessages` (comme dans l'application).

## 3. Lancer

```bash
export WASL_CLE_A=...   # tes clés, dans l'environnement seulement
export WASL_CLE_B=...
dotnet run --project tools/Wasl.ExtractionBenchmark -- chemin/vers/mesure.json
```

Les tickets sont traités l'un après l'autre (pour ne pas dépasser les limites de débit). Un ticket coûte un appel, ou deux si la première réponse est invalide. Le rapport s'affiche et s'écrit dans `<dossier des tickets>/resultats/rapport-AAAAMMJJ-HHMM.md`, avec la réponse brute de chaque ticket dans `resultats/<modèle>/`.

## 4. Lire le rapport

| Mesure | Définition |
|---|---|
| Lus | Extractions qui ont donné un ticket exploitable (les autres : clé refusée, quota, réponse invalide après relance…). |
| Relancés | Tickets qui ont demandé un second appel. |
| Lignes exactes | Lignes identiques à la saisie (nom sans accent ni casse, quantité, prix unitaire, remise ; l'ordre ne compte pas) sur le plus grand du nombre de lignes attendues et lues : une ligne manquante et une ligne inventée coûtent autant. Un ticket non lu compte pour zéro. |
| Totaux exacts | Tickets dont TTC, HT, TVA, remise totale (absente = 0) et solde de fidélité sont identiques. |
| Sans correction | Tickets dont l'enseigne, la date (à la minute, heure imprimée), les totaux, les montants des paiements et toutes les lignes sont exacts : ce que l'utilisateur n'aurait pas eu à corriger. |
| Durée | Temps écoulé par ticket, relance comprise. |
| Coût par ticket | Jetons annoncés par le fournisseur × tarif saisi. |

## 5. Décider

**Seuil proposé, à confirmer : au moins 90 % de lignes exactes et moins de 2 minutes par ticket en moyenne.** Le rapport indique « atteint » ou « non atteint » pour chaque modèle. Le défaut de l'application est choisi sur ces mesures, puis le résultat est noté dans `docs/specifications-techniques.md` (§ 25).

Si aucun modèle n'atteint le seuil, ne pas construire la suite sur l'extraction telle quelle : changer de modèle ou de prompt (incrémenter `ExtractionSchema.PromptVersion`), puis mesurer de nouveau.

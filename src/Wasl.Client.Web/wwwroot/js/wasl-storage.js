// Stockage local de Wasl : documents JSON dans IndexedDB, un magasin d'objets par collection, clé = propriété "id".
// Le schéma est décrit par des migrations (données) envoyées par l'application : ce fichier ne connaît aucune collection.
// Aucune dépendance externe. Chargé à la demande par IndexedDbConnection.cs.

let db = null;

/**
 * Ouvre la base et applique les migrations manquantes. Ne lève jamais d'exception : renvoie { failure, detail }.
 * failure : null (succès) | "unsupported" | "schemaTooNew" | "blocked" | "unknown".
 */
export async function open(name, migrations) {
  if (typeof indexedDB === "undefined" || indexedDB === null) {
    return { failure: "unsupported", detail: "indexedDB absent" };
  }

  if (db) {
    return { failure: null, detail: null };
  }

  const version = migrations.reduce((highest, migration) => Math.max(highest, migration.version), 0);

  try {
    db = await new Promise((resolve, reject) => {
      let settled = false;
      const done = (action) => (value) => {
        if (settled) {
          // La demande aboutit après un échec déjà signalé (cas "blocked") : on ne garde pas la connexion.
          if (action === resolve && value && typeof value.close === "function") {
            value.close();
          }
          return;
        }
        settled = true;
        action(value);
      };

      let request;
      try {
        request = indexedDB.open(name, version);
      } catch (error) {
        reject(error);
        return;
      }

      request.onupgradeneeded = (event) => {
        const database = request.result;
        const transaction = request.transaction;
        for (const migration of migrations) {
          if (migration.version <= event.oldVersion || migration.version > version) {
            continue;
          }
          for (const operation of migration.operations) {
            applyOperation(database, transaction, operation);
          }
        }
      };
      request.onsuccess = () => done(resolve)(request.result);
      request.onerror = () => done(reject)(request.error);
      request.onblocked = () => done(reject)(new DOMException("Ouverture bloquée par un autre onglet.", "BlockedError"));
    });
  } catch (error) {
    return { failure: classify(error), detail: describe(error) };
  }

  // Une autre version de l'application demande à mettre la base à jour : on libère la connexion.
  db.onversionchange = () => {
    db.close();
    db = null;
  };
  return { failure: null, detail: null };
}

function applyOperation(database, transaction, operation) {
  switch (operation.kind) {
    case "createCollection":
      if (!database.objectStoreNames.contains(operation.collection)) {
        database.createObjectStore(operation.collection, { keyPath: "id" });
      }
      break;
    case "addIndex": {
      const store = transaction.objectStore(operation.collection);
      if (!store.indexNames.contains(operation.property)) {
        store.createIndex(operation.property, operation.property, { unique: !!operation.unique });
      }
      break;
    }
    default:
      throw new Error(`Opération de migration inconnue : ${operation.kind}`);
  }
}

function classify(error) {
  switch (error && error.name) {
    case "VersionError":
      return "schemaTooNew";
    case "BlockedError":
      return "blocked";
    case "SecurityError":
    case "InvalidStateError":
      return "unsupported";
    default:
      return "unknown";
  }
}

function describe(error) {
  return error ? `${error.name ?? "Error"}: ${error.message ?? ""}`.trim() : null;
}

function requireOpen() {
  if (!db) {
    throw new Error("Le stockage local n'est pas ouvert.");
  }
  return db;
}

/** Exécute work(store, setResult) dans une transaction et attend sa validation complète avant de répondre. */
function inTransaction(collection, mode, work) {
  return new Promise((resolve, reject) => {
    let transaction;
    try {
      transaction = requireOpen().transaction(collection, mode);
    } catch (error) {
      reject(error);
      return;
    }
    let result = null;
    transaction.oncomplete = () => resolve(result);
    transaction.onabort = () => reject(transaction.error ?? new Error("Transaction annulée."));
    work(transaction.objectStore(collection), (value) => { result = value; });
  });
}

/** Document JSON (texte) de la clé, ou null. */
export function get(collection, key) {
  return inTransaction(collection, "readonly", (store, setResult) => {
    const request = store.get(key);
    request.onsuccess = () => setResult(request.result === undefined ? null : JSON.stringify(request.result));
  });
}

/** Tous les documents JSON de la collection. */
export function getAll(collection) {
  return inTransaction(collection, "readonly", (store, setResult) => {
    const request = store.getAll();
    request.onsuccess = () => setResult(request.result.map((item) => JSON.stringify(item)));
  });
}

/** Ajoute le document. Renvoie false si la clé existe déjà (rien n'est écrit). */
export function add(collection, json) {
  return inTransaction(collection, "readwrite", (store, setResult) => {
    const request = store.add(JSON.parse(json));
    request.onsuccess = () => setResult(true);
    request.onerror = (event) => {
      if (request.error && request.error.name === "ConstraintError") {
        event.preventDefault(); // évite l'annulation de la transaction : le doublon est un résultat, pas une panne
        setResult(false);
      }
    };
  });
}

/** Remplace le document de même clé, ou le crée. */
export function put(collection, json) {
  return inTransaction(collection, "readwrite", (store, setResult) => {
    const request = store.put(JSON.parse(json));
    request.onsuccess = () => setResult(true);
  });
}

/** Demande au navigateur de ne pas effacer les données. Renvoie "granted", "denied" ou "unsupported". */
export async function requestPersistence() {
  const storage = typeof navigator === "undefined" ? undefined : navigator.storage;
  if (!storage || typeof storage.persist !== "function") {
    return "unsupported";
  }
  try {
    if (typeof storage.persisted === "function" && (await storage.persisted())) {
      return "granted";
    }
    return (await storage.persist()) ? "granted" : "denied";
  } catch {
    return "denied";
  }
}

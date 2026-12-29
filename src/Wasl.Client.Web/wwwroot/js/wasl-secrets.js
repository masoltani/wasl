// Chiffrement d'un secret (la clé d'IA) avec une phrase secrète, par WebCrypto. Aucune dépendance externe.
// PBKDF2-SHA-256 (sel aléatoire) pour dériver la clé, AES-256-GCM (vecteur aléatoire) pour chiffrer.
// Chargé à la demande par BrowserSecretCipher.cs. Le résultat est un texte JSON opaque, versionné.

const VERSION = 1;
const ITERATIONS = 600000;
const encoder = new TextEncoder();
const decoder = new TextDecoder();

function subtle() {
  const api = globalThis.crypto && globalThis.crypto.subtle;
  if (!api) {
    // WebCrypto n'existe qu'en connexion sécurisée (https ou localhost).
    throw new Error("WebCrypto indisponible");
  }

  return api;
}

function toBase64(bytes) {
  let binary = "";
  for (let i = 0; i < bytes.length; i++) {
    binary += String.fromCharCode(bytes[i]);
  }

  return btoa(binary);
}

function fromBase64(text) {
  const binary = atob(text);
  const bytes = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i++) {
    bytes[i] = binary.charCodeAt(i);
  }

  return bytes;
}

async function deriveKey(passphrase, salt, iterations) {
  const material = await subtle().importKey("raw", encoder.encode(passphrase), "PBKDF2", false, ["deriveKey"]);
  return subtle().deriveKey(
    { name: "PBKDF2", salt, iterations, hash: "SHA-256" },
    material,
    { name: "AES-GCM", length: 256 },
    false,
    ["encrypt", "decrypt"]);
}

/** Chiffre le texte. Renvoie un texte JSON opaque (version, itérations, sel, vecteur, données en base64). */
export async function encrypt(passphrase, plaintext) {
  const salt = crypto.getRandomValues(new Uint8Array(16));
  const iv = crypto.getRandomValues(new Uint8Array(12));
  const key = await deriveKey(passphrase, salt, ITERATIONS);
  const data = new Uint8Array(await subtle().encrypt({ name: "AES-GCM", iv }, key, encoder.encode(plaintext)));
  return JSON.stringify({ v: VERSION, i: ITERATIONS, s: toBase64(salt), n: toBase64(iv), d: toBase64(data) });
}

/** Déchiffre. Renvoie le texte, ou null si la phrase secrète est mauvaise ou si le contenu est illisible. */
export async function decrypt(passphrase, encrypted) {
  let blob;
  try {
    blob = JSON.parse(encrypted);
    if (blob.v !== VERSION || !Number.isInteger(blob.i) || blob.i < 1 || blob.i > 10000000) {
      return null;
    }
  } catch {
    return null;
  }

  try {
    const key = await deriveKey(passphrase, fromBase64(blob.s), blob.i);
    const data = await subtle().decrypt({ name: "AES-GCM", iv: fromBase64(blob.n) }, key, fromBase64(blob.d));
    return decoder.decode(data);
  } catch (error) {
    if (error && error.message === "WebCrypto indisponible") {
      throw error;
    }

    return null;
  }
}

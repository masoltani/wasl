// Mises à jour de la PWA : repère une nouvelle version du service worker qui attend, et l'active seulement sur demande.
// Aucune dépendance externe. Chargé à la demande par BrowserUpdateNotifier.cs.

const CHECK_EVERY_MS = 60 * 60 * 1000;

let registration = null;
let applying = false;

async function findRegistration() {
  if (typeof navigator === "undefined" || !("serviceWorker" in navigator)) {
    return null;
  }

  try {
    // index.html expose la promesse d'enregistrement ; à défaut on interroge le navigateur.
    return (await (window.waslSwReady ?? navigator.serviceWorker.getRegistration())) ?? null;
  } catch {
    return null;
  }
}

/**
 * Commence à surveiller. `listener` expose invokeMethodAsync("OnUpdateReady"), appelé quand une nouvelle version attend.
 * Une première installation (aucun service worker ne contrôle encore la page) n'est pas une mise à jour.
 * Renvoie false s'il n'y a pas de service worker.
 */
export async function watch(listener) {
  registration = await findRegistration();
  if (!registration) {
    return false;
  }

  const reg = registration;
  const notify = () => { listener.invokeMethodAsync("OnUpdateReady").catch(() => { }); };
  const isUpdate = () => !!navigator.serviceWorker.controller;

  if (reg.waiting && isUpdate()) {
    notify();
  }

  reg.addEventListener("updatefound", () => {
    const worker = reg.installing;
    if (!worker) {
      return;
    }

    worker.addEventListener("statechange", () => {
      if (worker.state === "installed" && isUpdate()) {
        notify();
      }
    });
  });

  // Recharge seulement quand c'est l'utilisateur qui a demandé l'activation depuis cette page. Si une autre fenêtre l'a
  // activée, on ne recharge pas sans accord : cette page garde ses données en cours de saisie.
  navigator.serviceWorker.addEventListener("controllerchange", () => {
    if (applying) {
      applying = false;
      location.reload();
    }
  });

  const check = () => { reg.update().catch(() => { }); };
  document.addEventListener("visibilitychange", () => { if (document.visibilityState === "visible") { check(); } });
  setInterval(check, CHECK_EVERY_MS);

  return true;
}

/** Demande au service worker en attente de s'activer ; la page se recharge quand il a pris la main. Renvoie false s'il n'y en a pas. */
export function apply() {
  const waiting = registration && registration.waiting;
  if (!waiting) {
    return false;
  }

  applying = true;
  waiting.postMessage({ type: "SKIP_WAITING" });
  return true;
}

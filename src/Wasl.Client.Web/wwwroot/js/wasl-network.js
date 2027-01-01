// État du réseau : indique si l'appareil se croit en ligne et prévient quand cela change. Aucune dépendance externe.
// Chargé à la demande par BrowserNetworkStatus.cs. navigator.onLine n'est qu'un indice (vrai derrière un portail captif, par exemple).

/** Commence à surveiller. `listener` expose invokeMethodAsync("OnChanged", online). Renvoie l'état actuel. */
export function watch(listener) {
  const push = () => { listener.invokeMethodAsync("OnChanged", navigator.onLine).catch(() => { }); };
  window.addEventListener("online", push);
  window.addEventListener("offline", push);
  return navigator.onLine;
}

"use strict";

// Écoute Tarkyz, qui dit quels sites sont bloqués, et montre bloque.html à leur place.
// Le vrai blocage est fait par Windows : sans cette extension, les sites restent bloqués.
// Rien n'est envoyé nulle part, pas même à Tarkyz.

// Firefox charge adresses.js avant ce fichier (manifest.json) ; Chrome et Edge, ici.
if (typeof importScripts === "function") importScripts("adresses.js");

const HOST = "com.tarkyz.navigateur";
const ABSENT = { link: "absent", sites: [] };

let state = null;
let port = null;

// Le navigateur endort l'extension quand il veut : son état survit dans storage.session.
const ready = chrome.storage.session.get("state").then((saved) => {
  state ??= saved.state ?? ABSENT;
});

function setState(next) {
  state = next;
  return chrome.storage.session.set({ state });
}

function connect() {
  if (port) return;
  const opened = chrome.runtime.connectNative(HOST);
  port = opened;
  opened.onMessage.addListener((message) => {
    chrome.alarms.clear("connect");
    setState({ ...message, link: message.service ? "ok" : "service" });
  });
  opened.onDisconnect.addListener(() => {
    void chrome.runtime.lastError; // lu, pour ne pas encombrer la console
    port = null;
    // Tarkyz désinstallé ou en pleine mise à jour : plus rien à montrer. On laisse passer
    // une minute avant d'essayer encore, pour ne pas gêner une installation.
    setState(ABSENT);
    chrome.alarms.create("connect", { delayInMinutes: 1 });
  });
}

async function onNavigation(details) {
  if (details.frameId !== 0 || details.tabId < 0) return;
  if (details.documentLifecycle === "prerender") return; // pas encore à l'écran
  await ready;
  if (!findSite(state.sites, details.url)) return;
  try {
    await chrome.tabs.update(details.tabId, { url: chrome.runtime.getURL("bloque.html") + "#" + encodeURIComponent(details.url) });
  } catch {
    // L'onglet vient d'être fermé.
  }
}

chrome.webNavigation.onBeforeNavigate.addListener(onNavigation);
chrome.webNavigation.onErrorOccurred.addListener(onNavigation);
chrome.alarms.onAlarm.addListener(connect);
chrome.runtime.onStartup.addListener(connect);
chrome.runtime.onInstalled.addListener(connect);
connect();

"use strict";

// Écoute Tarkyz, qui dit quels sites sont bloqués, et montre bloque.html à leur place.
// Le vrai blocage est fait par Windows : sans cette extension, les sites restent bloqués.
// Rien n'est envoyé nulle part, pas même à Tarkyz. Seul le nombre de tentatives par site
// est gardé, dans ce navigateur, une semaine.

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

const lastAttempt = new Map(); // onglet → la dernière adresse comptée, et quand
let counting = Promise.resolve();

/** Une tentative de plus sur ce site aujourd'hui. Une même ouverture, vue deux fois, compte une fois. */
function countAttempt(site, tabId, address) {
  const now = Date.now();
  const last = lastAttempt.get(tabId);
  lastAttempt.set(tabId, { address, at: now });
  if (last && last.address === address && now - last.at < 5000) return counting;

  // L'une après l'autre : deux onglets ouverts ensemble comptent bien pour deux.
  counting = counting.then(async () => {
    const { attempts = {} } = await chrome.storage.local.get("attempts");
    const day = (attempts[todayKey()] ??= {});
    day[site.name] = (day[site.name] ?? 0) + 1;
    for (const old of Object.keys(attempts).sort().slice(0, -KEEP_DAYS)) delete attempts[old];
    await chrome.storage.local.set({ attempts });
  }).catch(() => { /* compter n'est pas indispensable */ });
  return counting;
}

async function onNavigation(details) {
  if (details.frameId !== 0 || details.tabId < 0) return;
  if (details.documentLifecycle === "prerender") return; // pas encore à l'écran
  await ready;
  const site = findSite(state.sites, details.url);
  if (!site) return;
  await countAttempt(site, details.tabId, details.url);
  try {
    await chrome.tabs.update(details.tabId, { url: chrome.runtime.getURL("bloque.html") + "#" + encodeURIComponent(details.url) });
  } catch {
    // L'onglet vient d'être fermé.
  }
}

chrome.webNavigation.onBeforeNavigate.addListener(onNavigation);
chrome.webNavigation.onErrorOccurred.addListener(onNavigation);
chrome.tabs.onRemoved.addListener((tabId) => lastAttempt.delete(tabId));
chrome.alarms.onAlarm.addListener(connect);
chrome.runtime.onStartup.addListener(connect);
chrome.runtime.onInstalled.addListener(connect);
connect();

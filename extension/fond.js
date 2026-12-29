"use strict";

// Écoute Tarkyz, qui dit quels sites sont bloqués, et montre bloque.html à leur place.
// Le vrai blocage est fait par Windows : sans cette extension, les sites restent bloqués.
// Seul le nombre de tentatives, par site et par heure, est gardé, dans ce navigateur, une semaine. Et pour les
// sites qui ont une limite par jour, l'extension dit à Tarkyz le temps passé dessus. Elle lui dit aussi
// « une tentative de plus », sans dire où, pour le bilan de la semaine. Rien d'autre n'est envoyé, nulle part.

// Firefox charge adresses.js avant ce fichier (manifest.json) ; Chrome et Edge, ici.
if (typeof importScripts === "function") importScripts("adresses.js");

const HOST = "com.tarkyz.navigateur";
const ABSENT = { link: "absent", sites: [], limited: [], adult: null, exam: null };
const TICK = 5000;

let state = null;
let port = null;

// Le navigateur endort l'extension quand il veut : son état survit dans storage.session.
const ready = chrome.storage.session.get("state").then((saved) => {
  state ??= saved.state ?? ABSENT;
});

/** Ce qui est bloqué, en bref : quand ça change, les onglets déjà ouverts sont revus. */
const blockedKey = (s) => JSON.stringify([(s?.sites ?? []).map((site) => site.domain), Boolean(s?.adult), s?.exam?.allowed ?? null]);

function setState(next) {
  const changed = blockedKey(next) !== blockedKey(state);
  state = next;
  if (changed && (next.sites?.length || next.adult || next.exam)) void closeOpenPages();
  return chrome.storage.session.set({ state });
}

/** Ce que Tarkyz bloque à cette adresse : un site, ou l'examen en cours. */
const blocks = (address) => findBlocked(state, address) ?? (examBlocks(state.exam, address) ? state.exam : null);

const blockedPage = (address) => chrome.runtime.getURL("bloque.html") + toHash(address, isDiscreet(findBlocked(state, address), address));

/** Quand un blocage commence, les onglets déjà ouverts sur ses sites passent sur la page Tarkyz. */
async function closeOpenPages() {
  if (state.adult) await loadAdultList();
  try {
    for (const tab of await chrome.tabs.query({})) {
      if (tab.url && blocks(tab.url)) await chrome.tabs.update(tab.id, { url: blockedPage(tab.url) }).catch(() => {});
    }
  } catch {
    // Rien de grave : chaque onglet sera bloqué à sa prochaine page.
  }
}

/**
 * Dit à Tarkyz si cette extension tourne aussi en navigation privée. Sans elle, une fenêtre privée
 * échapperait à la liste blanche : pendant une liste blanche, Tarkyz ferme alors ce navigateur.
 */
async function reportPrivateBrowsing(opened) {
  let allowed = true; // le navigateur ne sait pas le dire : on ne le punit pas
  try {
    if (chrome.extension?.isAllowedIncognitoAccess) allowed = await chrome.extension.isAllowedIncognitoAccess();
  } catch {
    // idem
  }
  try {
    opened.postMessage({ incognito: allowed === true });
  } catch {
    // Déjà déconnecté.
  }
  await chrome.storage.session.set({ incognito: allowed === true });
}

function connect() {
  if (port) return;
  const opened = chrome.runtime.connectNative(HOST);
  port = opened;
  void reportPrivateBrowsing(opened);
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
  address = address.replace(/^http:/, "https:"); // le navigateur passe souvent de http à https tout seul
  const last = lastAttempt.get(tabId);
  lastAttempt.set(tabId, { address, at: now });
  if (last && last.address === address && now - last.at < 5000) return counting;

  try {
    port?.postMessage({ attempt: true }); // jamais le nom du site
  } catch {
    // Déjà déconnecté : cette tentative reste comptée ici.
  }

  // L'une après l'autre : deux onglets ouverts ensemble comptent bien pour deux.
  counting = counting.then(async () => {
    const { attempts = {}, hours = {} } = await chrome.storage.local.get(["attempts", "hours"]);
    const day = (attempts[todayKey()] ??= {});
    day[site.name] = (day[site.name] ?? 0) + 1;
    const byHour = (hours[todayKey()] ??= {}); // tous sites confondus
    const hour = new Date().getHours();
    byHour[hour] = (byHour[hour] ?? 0) + 1;
    const first = firstDayKept();
    for (const days of [attempts, hours]) for (const day of Object.keys(days)) if (day < first) delete days[day];
    await chrome.storage.local.set({ attempts, hours });
  }).catch(() => { /* compter n'est pas indispensable */ });
  return counting;
}

async function onNavigation(details) {
  if (details.frameId !== 0 || details.tabId < 0) return;
  if (details.documentLifecycle === "prerender") return; // pas encore à l'écran
  await ready;
  if (state.adult) await loadAdultList();
  const site = findBlocked(state, details.url);
  if (!site && !examBlocks(state.exam, details.url)) return;
  if (site) await countAttempt(site, details.tabId, details.url);
  try {
    await chrome.tabs.update(details.tabId, { url: blockedPage(details.url) });
  } catch {
    // L'onglet vient d'être fermé.
  }
}

/**
 * Le site d'un onglet compte s'il est devant toi (fenêtre active, et toi pas parti),
 * ou s'il fait du son : une vidéo regardée sans toucher la souris compte aussi.
 */
async function siteInFront() {
  const [audible, idle, window] = await Promise.all([
    chrome.tabs.query({ audible: true }),
    chrome.idle.queryState(60),
    chrome.windows.getLastFocused().catch(() => null)
  ]);
  if (window?.focused) {
    const [tab] = await chrome.tabs.query({ active: true, windowId: window.id });
    const site = tab && (idle === "active" || tab.audible) ? findSite(state.limited, tab.url) : null;
    if (site) return site;
  }
  for (const tab of audible) {
    const site = findSite(state.limited, tab.url);
    if (site) return site;
  }
  return null;
}

let lastTick = Date.now();

async function countTime() {
  const now = Date.now();
  const seconds = Math.min((now - lastTick) / 1000, 10); // l'ordinateur sortait de veille
  lastTick = now;
  if (!port || !state?.limited?.length) return;
  try {
    const site = await siteInFront();
    if (site && port) port.postMessage({ usage: site.domain, seconds: Math.round(seconds) });
  } catch {
    // Une fenêtre fermée pendant la lecture : on comptera au prochain tour.
  }
}

setInterval(countTime, TICK);
chrome.webNavigation.onBeforeNavigate.addListener(onNavigation);
chrome.webNavigation.onErrorOccurred.addListener(onNavigation);
// YouTube, Instagram… changent de page sans la recharger : on les voit quand même.
chrome.webNavigation.onHistoryStateUpdated.addListener(onNavigation);
chrome.tabs.onRemoved.addListener((tabId) => lastAttempt.delete(tabId));
chrome.alarms.onAlarm.addListener(connect);
chrome.runtime.onStartup.addListener(connect);
chrome.runtime.onInstalled.addListener(connect);
connect();

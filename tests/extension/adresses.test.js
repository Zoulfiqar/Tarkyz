"use strict";

// node --test tests/extension : l'extension reconnaît-elle tous les sous-domaines d'un site bloqué ?

const test = require("node:test");
const assert = require("node:assert");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
const { findSite, findSiteByHost, examBlocks } = require("../../extension/adresses.js");

const sites = [
  { domain: "youtube.com", name: "YouTube" },
  { domain: "music.youtube.com", name: "YouTube Music" },
  { domain: "reddit.com", name: "Reddit" },
];

test("le site lui-même et tous ses sous-domaines sont reconnus", () => {
  for (const address of [
    "https://reddit.com/", "https://www.reddit.com/r/x", "https://old.reddit.com/", "https://new.reddit.com/",
    "http://np.reddit.com", "https://a.b.c.reddit.com/", "https://OLD.Reddit.COM./r/x", "https://old.reddit.com:443/",
  ]) {
    assert.strictEqual(findSite(sites, address)?.domain, "reddit.com", address);
  }
});

test("le site le plus précis l'emporte", () => {
  assert.strictEqual(findSite(sites, "https://music.youtube.com/watch")?.name, "YouTube Music");
  assert.strictEqual(findSite(sites, "https://www.music.youtube.com/")?.name, "YouTube Music");
  assert.strictEqual(findSite(sites, "https://gaming.youtube.com/")?.name, "YouTube");
});

test("un nom qui finit pareil n'est pas un sous-domaine", () => {
  for (const address of ["https://notreddit.com/", "https://reddit.com.example.org/", "https://myyoutube.com/"]) {
    assert.strictEqual(findSite(sites, address), null, address);
  }
});

test("seules les pages web sont concernées", () => {
  for (const address of ["chrome://extensions", "file:///C:/reddit.com", "about:blank", "pas une adresse", ""]) {
    assert.strictEqual(findSite(sites, address), null, address);
  }
  assert.strictEqual(findSiteByHost(sites, ""), null);
  assert.strictEqual(findSiteByHost(undefined, "reddit.com"), null);
});

test("fond.js montre la page de Tarkyz pour un sous-domaine", async () => {
  const updates = [];
  const listeners = {};
  const event = (name) => ({ addListener: (fn) => { listeners[name] = fn; } });
  const chrome = {
    storage: {
      session: { get: async () => ({ state: { link: "ok", sites, limited: [] } }), set: async () => {} },
      local: { get: async () => ({}), set: async () => {} },
    },
    runtime: {
      connectNative: () => ({ onMessage: event("message"), onDisconnect: event("disconnect") }),
      getURL: (file) => "chrome-extension://tarkyz/" + file,
      onStartup: event("startup"), onInstalled: event("installed"),
    },
    alarms: { clear: () => {}, create: () => {}, onAlarm: event("alarm") },
    tabs: { update: async (tabId, change) => { updates.push([tabId, change.url]); }, onRemoved: event("removed") },
    webNavigation: { onBeforeNavigate: event("navigate"), onErrorOccurred: event("error") },
  };

  const folder = path.join(__dirname, "..", "..", "extension");
  const context = vm.createContext({
    chrome, URL, console, setInterval: () => 0,
    // Comme le service worker de Chrome : importScripts charge adresses.js.
    importScripts: (...files) => files.forEach((f) => vm.runInContext(fs.readFileSync(path.join(folder, f), "utf8"), context)),
  });
  vm.runInContext(fs.readFileSync(path.join(folder, "fond.js"), "utf8"), context);

  await listeners.navigate({ frameId: 0, tabId: 7, url: "https://old.reddit.com/r/x" });
  await listeners.navigate({ frameId: 0, tabId: 8, url: "https://wikipedia.org/" });
  assert.deepStrictEqual(updates, [[7, "chrome-extension://tarkyz/bloque.html#" + encodeURIComponent("https://old.reddit.com/r/x")]]);
});

test("fond.js compte le temps sur un site limité : devant toi, ou qui fait du son", async () => {
  const sent = [];
  const event = () => ({ addListener: () => {} });
  let clock = 1_000_000;
  let tick = null;
  let idle = "active";
  let focused = true;
  let active = [{ url: "https://music.youtube.com/watch", audible: false }];
  let audible = [];
  const chrome = {
    storage: {
      session: { get: async () => ({ state: { link: "ok", sites: [], limited: [{ domain: "youtube.com", name: "YouTube" }] } }), set: async () => {} },
      local: { get: async () => ({}), set: async () => {} },
    },
    runtime: {
      connectNative: () => ({ onMessage: event(), onDisconnect: event(), postMessage: (m) => sent.push(m) }),
      getURL: (file) => "chrome-extension://tarkyz/" + file,
      onStartup: event(), onInstalled: event(),
    },
    alarms: { clear: () => {}, create: () => {}, onAlarm: event() },
    tabs: { update: async () => {}, onRemoved: event(), query: async (q) => (q.audible ? audible : active) },
    idle: { queryState: async () => idle },
    windows: { getLastFocused: async () => ({ id: 1, focused }) },
    webNavigation: { onBeforeNavigate: event(), onErrorOccurred: event() },
  };
  const folder = path.join(__dirname, "..", "..", "extension");
  const context = vm.createContext({
    chrome, URL, console, Date: { now: () => clock },
    setInterval: (fn) => { tick = fn; },
    importScripts: (...files) => files.forEach((f) => vm.runInContext(fs.readFileSync(path.join(folder, f), "utf8"), context)),
  });
  vm.runInContext(fs.readFileSync(path.join(folder, "fond.js"), "utf8"), context);
  await new Promise((resolve) => setImmediate(resolve));
  const step = async () => { clock += 5000; await tick(); };

  await step(); // devant toi
  idle = "idle";
  await step(); // parti : rien
  audible = [{ url: "https://www.youtube.com/watch", audible: true }];
  await step(); // parti, mais une vidéo joue
  focused = false; audible = []; idle = "active";
  await step(); // dans une autre appli : rien
  focused = true; active = [{ url: "https://wikipedia.org/", audible: false }];
  await step(); // un site sans limite : rien
  clock += 3_600_000;
  active = [{ url: "https://youtube.com/", audible: false }];
  await tick(); // au réveil du PC : pas une heure d'un coup

  assert.deepStrictEqual(sent.map((m) => ({ ...m })), [
    { usage: "youtube.com", seconds: 5 },
    { usage: "youtube.com", seconds: 5 },
    { usage: "youtube.com", seconds: 10 },
  ]);
});

test("mode examen : seules les pages web hors de la liste sont bloquées", () => {
  const exam = { allowed: [{ domain: "moodle.org", name: "moodle.org" }, { domain: "wikipedia.org", name: "Wikipédia" }] };
  for (const address of ["https://youtube.com/", "http://exemple.fr/x", "https://moodle.org.evil.fr/", "https://notwikipedia.org/"]) {
    assert.strictEqual(examBlocks(exam, address), true, address);
  }
  for (const address of ["https://moodle.org/cours", "https://fr.wikipedia.org/wiki/X", "chrome://newtab", "edge://settings", "file:///C:/x.pdf", "pas une adresse"]) {
    assert.strictEqual(examBlocks(exam, address), false, address);
  }
  assert.strictEqual(examBlocks(null, "https://youtube.com/"), false);
});

test("fond.js : au début d'un examen, les onglets déjà ouverts ailleurs sont bloqués", async () => {
  const updates = [];
  const listeners = {};
  const event = (name) => ({ addListener: (fn) => { listeners[name] = fn; } });
  const chrome = {
    storage: {
      session: { get: async () => ({}), set: async () => {} },
      local: { get: async () => ({}), set: async () => {} },
    },
    runtime: {
      connectNative: () => ({ onMessage: event("message"), onDisconnect: event("disconnect"), postMessage: () => {} }),
      getURL: (file) => "chrome-extension://tarkyz/" + file,
      onStartup: event("startup"), onInstalled: event("installed"),
    },
    alarms: { clear: () => {}, create: () => {}, onAlarm: event("alarm") },
    tabs: {
      update: async (tabId, change) => { updates.push([tabId, change.url]); },
      onRemoved: event("removed"),
      query: async () => [{ id: 1, url: "https://youtube.com/" }, { id: 2, url: "https://fr.wikipedia.org/" }, { id: 3, url: "edge://newtab" }],
    },
    webNavigation: { onBeforeNavigate: event("navigate"), onErrorOccurred: event("error") },
  };
  const folder = path.join(__dirname, "..", "..", "extension");
  const context = vm.createContext({
    chrome, URL, console, setInterval: () => 0,
    importScripts: (...files) => files.forEach((f) => vm.runInContext(fs.readFileSync(path.join(folder, f), "utf8"), context)),
  });
  vm.runInContext(fs.readFileSync(path.join(folder, "fond.js"), "utf8"), context);
  await new Promise((resolve) => setImmediate(resolve));

  listeners.message({ service: true, sites: [], limited: [], exam: { rule: "Partiel", allowed: [{ domain: "wikipedia.org", name: "Wikipédia" }] } });
  await new Promise((resolve) => setImmediate(resolve));
  await listeners.navigate({ frameId: 0, tabId: 4, url: "https://reddit.com/" });
  await listeners.navigate({ frameId: 0, tabId: 5, url: "https://wikipedia.org/wiki/Examen" });
  const page = (address) => "chrome-extension://tarkyz/bloque.html#" + encodeURIComponent(address);
  assert.deepStrictEqual(updates, [[1, page("https://youtube.com/")], [4, page("https://reddit.com/")]]);
});

"use strict";

// node --test tests/extension : l'extension reconnaît-elle tous les sous-domaines d'un site bloqué ?

const test = require("node:test");
const assert = require("node:assert");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
const { findSite, findSiteByHost, findBlocked, adultHost, examBlocks, isDiscreet, toHash, fromHash, HIDDEN, firstDayKept, weekSummary, inList } = require("../../extension/adresses.js");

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
    webNavigation: { onBeforeNavigate: event("navigate"), onErrorOccurred: event("error"), onHistoryStateUpdated: event("history") },
  };

  const folder = path.join(__dirname, "..", "..", "extension");
  const context = vm.createContext({
    chrome, URL, btoa, console, setInterval: () => 0,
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
    webNavigation: { onBeforeNavigate: event(), onErrorOccurred: event(), onHistoryStateUpdated: event() },
  };
  const folder = path.join(__dirname, "..", "..", "extension");
  const context = vm.createContext({
    chrome, URL, btoa, console, Date: { now: () => clock },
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

  assert.deepStrictEqual(sent.filter((m) => "usage" in m).map((m) => ({ ...m })), [
    { usage: "youtube.com", seconds: 5 },
    { usage: "youtube.com", seconds: 5 },
    { usage: "youtube.com", seconds: 10 },
  ]);
});

test("les sites pour adultes sont reconnus à leur adresse, pas les autres", () => {
  for (const host of ["free-porno.example", "www.pornhub.com", "exemple.xxx", "fr.xhamster9.com", "HENTAI.example.", "truc.sex"]) {
    assert.strictEqual(adultHost(host), true, host);
  }
  for (const host of ["pornic.fr", "www.ville-pornichet.fr", "essex.ac.uk", "sussex.police.uk", "xxxlutz.de", "popcorn.app", "unicorn.org", "wikipedia.org"]) {
    assert.strictEqual(adultHost(host), false, host);
  }
});

test("la grande liste est complète, et laisse passer ce qui n'est pas pour adultes", () => {
  const bytes = new Uint8Array(fs.readFileSync(path.join(__dirname, "..", "..", "extension", "liste.bin")));
  const count = Buffer.from(bytes.buffer).readUInt32LE(65536 * 4);
  assert.strictEqual(bytes.length, 65537 * 4 + count * 3);
  assert.ok(count > 500000, `${count} sites`);
  for (const domain of ["fetlife.com", "chaturbate.com", "spankbang.com"]) assert.ok(inList(bytes, domain), domain);
  for (const domain of [
    "google.com", "wikipedia.org", "youtube.com", "blogspot.com", "tumblr.com", "cloudfront.net", "github.io", "co.uk", "tinder.com",
    "planning-familial.org", "plannedparenthood.org", "scarleteen.com", "thetrevorproject.org", "sos-homophobie.org", "aides.org",
    "sexaddict.com", "nofap.com", "na.org", "universalmusic.fr", "impots.gouv.fr", "archiveofourown.org",
  ]) assert.ok(!inList(bytes, domain), domain);
  assert.ok(!adultHost("www.yourbrainonporn.com"));
});

test("fond.js ne lit la grande liste que si une règle bloque les sites pour adultes", async () => {
  const read = [];
  const fetch = async (address) => {
    read.push(address);
    const file = fs.readFileSync(path.join(__dirname, "..", "..", "extension", path.basename(address)));
    return { arrayBuffer: async () => new Uint8Array(file).buffer };
  };
  const { listeners, updates } = await loadBackground({ fetch });
  listeners.message({ service: true, sites: [], limited: [], adult: null, exam: null });
  await listeners.navigate({ frameId: 0, tabId: 4, url: "https://fetlife.com/" });
  assert.deepStrictEqual([read.length, updates.length], [0, 0]);

  listeners.message({ service: true, sites: [], limited: [], adult: { name: HIDDEN, rule: "Net" }, exam: null });
  await listeners.navigate({ frameId: 0, tabId: 5, url: "https://www.fetlife.com/x" }); // un sous-domaine aussi
  await listeners.navigate({ frameId: 0, tabId: 6, url: "https://fr.wikipedia.org/" });
  assert.strictEqual(read.length, 1);
  assert.deepStrictEqual(updates.map(([tab]) => tab), [5]);
  assert.ok(!updates[0][1].includes("fetlife"));
});

test("le blocage des sites pour adultes ne vaut que si une règle le demande", () => {
  const adult = { name: HIDDEN, rule: "Net" };
  assert.strictEqual(findBlocked({ sites, adult }, "https://free-porno.example/x")?.name, HIDDEN);
  assert.strictEqual(findBlocked({ sites, adult }, "https://old.reddit.com/")?.name, "Reddit");
  assert.strictEqual(findBlocked({ sites, adult }, "https://wikipedia.org/wiki/Porno"), null); // l'adresse du site, pas la page
  assert.strictEqual(findBlocked({ sites, adult }, "file:///C:/porno.txt"), null);
  assert.strictEqual(findBlocked({ sites, adult: null }, "https://free-porno.example/"), null);
  assert.strictEqual(findBlocked({ sites }, "https://free-porno.example/"), null); // un Tarkyz plus ancien
});

test("l'adresse d'un site discret ne se lit pas, et se retrouve", () => {
  const address = "https://exemple.fr/é?q=a b#c";
  assert.ok(isDiscreet({ name: HIDDEN }, address));
  assert.ok(isDiscreet(null, "https://free-porno.example/")); // fermé par une liste blanche
  assert.ok(!isDiscreet({ name: "Reddit" }, "https://reddit.com/"));
  assert.ok(!isDiscreet(null, undefined));
  assert.ok(!toHash(address, true).includes("exemple"));
  assert.strictEqual(fromHash(toHash(address, true)), address);
  assert.strictEqual(fromHash(toHash(address, false)), address);
});

test("fond.js : un site discret n'est pas lisible dans l'adresse de la page de blocage", async () => {
  const { listeners, updates } = await loadBackground();
  listeners.message({ service: true, sites: [{ domain: "secret.example", name: HIDDEN }], limited: [], exam: null });
  await settle();
  await listeners.navigate({ frameId: 0, tabId: 4, url: "https://www.secret.example/x" });
  assert.strictEqual(updates.length, 1);
  assert.ok(!updates[0][1].includes("secret"));
  assert.strictEqual(fromHash(new URL(updates[0][1]).hash), "https://www.secret.example/x");
});

test("le bilan de la semaine compte tout, sans nommer les sites discrets", () => {
  const now = new Date(2027, 0, 3, 12);
  assert.strictEqual(firstDayKept(now), "2026-12-28");
  const attempts = {
    "2026-12-27": { YouTube: 50 }, // trop vieux
    "2026-12-28": { YouTube: 4, "18+": 1 },
    "2027-01-03": { YouTube: 3, Reddit: 8, [HIDDEN]: 2, "secret.example": 1, "free-porno.example": 1 },
  };
  const hours = { "2026-12-27": { 3: 50 }, "2026-12-28": { 22: 4, 9: 1 }, "2027-01-03": { 22: 6, 10: 3 } };
  assert.deepStrictEqual(weekSummary(attempts, hours, ["secret.example"], now),
    { total: 20, sites: [["Reddit", 8], ["YouTube", 7]], others: 5, peak: 22 });
  assert.deepStrictEqual(weekSummary(undefined, undefined, [], now), { total: 0, sites: [], others: 0, peak: null });
  assert.strictEqual(weekSummary({}, { "2027-01-03": { 1: 2, 5: 1 } }, [], now).peak, null); // trop peu pour conclure
  const many = weekSummary({ "2027-01-03": { a: 9, b: 8, c: 7, d: 6, e: 5, f: 2, g: 1 } }, {}, [], now);
  assert.strictEqual(many.sites.length, 5);
  assert.strictEqual(many.others, 3);
});

test("fond.js compte une tentative avec son heure, et oublie les vieux jours", async () => {
  const saved = [];
  const { listeners, posted } = await loadBackground({
    local: { get: async () => ({ attempts: { "2020-01-01": { YouTube: 9 } }, hours: { "2020-01-01": { 8: 9 } } }), set: async (v) => { saved.push(v); } },
  });
  listeners.message({ service: true, sites: [{ domain: "reddit.com", name: "Reddit" }], limited: [], exam: null });
  await settle();
  await listeners.navigate({ frameId: 0, tabId: 4, url: "https://reddit.com/" });
  await listeners.error({ frameId: 0, tabId: 4, url: "https://reddit.com/" }); // la même ouverture
  await listeners.navigate({ frameId: 0, tabId: 4, url: "http://reddit.com/" }); // la même, en http
  assert.strictEqual(saved.length, 1);
  // Tarkyz apprend qu'il y a eu une tentative, une seule fois, et pas sur quel site.
  assert.deepStrictEqual(posted.filter((m) => "attempt" in m).map((m) => ({ ...m })), [{ attempt: true }]);
  assert.deepStrictEqual(Object.values(saved[0].attempts).map((d) => ({ ...d })), [{ Reddit: 1 }]);
  assert.deepStrictEqual(Object.values(saved[0].hours).map((d) => Object.values(d)), [[1]]);
});

test("la série de jours tenus s'écrit bien, et se tait quand il n'y a rien à dire", () => {
  const code = fs.readFileSync(path.join(__dirname, "..", "..", "extension", "langue.js"), "utf8");
  const read = (language) => {
    const context = vm.createContext({ chrome: { i18n: { getUILanguage: () => language } }, navigator: { language }, document: { documentElement: {}, querySelectorAll: () => [] } });
    vm.runInContext(code, context);
    return (held) => vm.runInContext(`heldText(${JSON.stringify(held)})`, context);
  };
  const [fr, en] = [read("fr"), read("en")];
  assert.deepStrictEqual([fr(1), fr(12)], ["✿ 1 jour tenu", "✿ 12 jours tenus de suite"]);
  assert.deepStrictEqual([en(1), en(12)], ["✿ 1 day held", "✿ 12 days held in a row"]);
  for (const nothing of [0, null, undefined, -3, "12", 1.5]) assert.strictEqual(fr(nothing), ""); // undefined : un Tarkyz plus ancien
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


/** fond.js chargé avec un faux navigateur : trois onglets ouverts, l'extension autorisée ou non en privé. */
async function loadBackground({ incognito = true, local = { get: async () => ({}), set: async () => {} }, fetch } = {}) {
  const updates = [];
  const posted = [];
  const listeners = {};
  const event = (name) => ({ addListener: (fn) => { listeners[name] = fn; } });
  const chrome = {
    storage: {
      session: { get: async () => ({}), set: async () => {} },
      local,
    },
    extension: { isAllowedIncognitoAccess: async () => incognito },
    runtime: {
      connectNative: () => ({ onMessage: event("message"), onDisconnect: event("disconnect"), postMessage: (m) => posted.push(m) }),
      getURL: (file) => "chrome-extension://tarkyz/" + file,
      onStartup: event("startup"), onInstalled: event("installed"),
    },
    alarms: { clear: () => {}, create: () => {}, onAlarm: event("alarm") },
    tabs: {
      update: async (tabId, change) => { updates.push([tabId, change.url]); },
      onRemoved: event("removed"),
      query: async () => [{ id: 1, url: "https://youtube.com/" }, { id: 2, url: "https://fr.wikipedia.org/" }, { id: 3, url: "edge://newtab" }],
    },
    webNavigation: { onBeforeNavigate: event("navigate"), onErrorOccurred: event("error"), onHistoryStateUpdated: event("history") },
  };
  const folder = path.join(__dirname, "..", "..", "extension");
  const context = vm.createContext({
    fetch, chrome, URL, btoa, console, setInterval: () => 0,
    importScripts: (...files) => files.forEach((f) => vm.runInContext(fs.readFileSync(path.join(folder, f), "utf8"), context)),
  });
  vm.runInContext(fs.readFileSync(path.join(folder, "fond.js"), "utf8"), context);
  await new Promise((resolve) => setImmediate(resolve));
  return { listeners, updates, posted };
}

const settle = () => new Promise((resolve) => setImmediate(resolve));
const page = (address) => "chrome-extension://tarkyz/bloque.html#" + encodeURIComponent(address);

test("fond.js : au début d'un examen, les onglets déjà ouverts ailleurs sont bloqués", async () => {
  const { listeners, updates } = await loadBackground();
  listeners.message({ service: true, sites: [], limited: [], exam: { rule: "Partiel", allowed: [{ domain: "wikipedia.org", name: "Wikipédia" }] } });
  await settle();
  await listeners.navigate({ frameId: 0, tabId: 4, url: "https://reddit.com/" });
  await listeners.navigate({ frameId: 0, tabId: 5, url: "https://wikipedia.org/wiki/Examen" });
  assert.deepStrictEqual(updates, [[1, page("https://youtube.com/")], [4, page("https://reddit.com/")]]);
});

test("fond.js : quand un blocage commence, l'onglet déjà ouvert sur le site est bloqué, une seule fois", async () => {
  const { listeners, updates } = await loadBackground();
  const blocked = { service: true, sites: [{ domain: "youtube.com", name: "YouTube" }], limited: [], exam: null };
  listeners.message(blocked);
  await settle();
  listeners.message({ ...blocked }); // le même état, redit 2 s plus tard
  await settle();
  assert.deepStrictEqual(updates, [[1, page("https://youtube.com/")]]);
});

test("fond.js : un changement de page sans rechargement est vu aussi", async () => {
  const { listeners, updates } = await loadBackground();
  listeners.message({ service: true, sites: [{ domain: "youtube.com", name: "YouTube" }], limited: [], exam: null });
  await settle();
  updates.length = 0;
  await listeners.history({ frameId: 0, tabId: 7, url: "https://www.youtube.com/shorts/abc" });
  assert.deepStrictEqual(updates, [[7, page("https://www.youtube.com/shorts/abc")]]);
});

test("fond.js : dit à Tarkyz si elle tourne en navigation privée", async () => {
  assert.deepStrictEqual((await loadBackground({ incognito: false })).posted.map((m) => ({ ...m })), [{ incognito: false }]);
  assert.deepStrictEqual((await loadBackground({ incognito: true })).posted.map((m) => ({ ...m })), [{ incognito: true }]);
});
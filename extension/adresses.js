"use strict";

// Quel site bloqué une adresse ouvre. Partagé par fond.js et bloque.js.
// Le fichier hosts de Windows ne bloque que les sous-domaines courants (www., m., web.…) :
// ici, tous les sous-domaines d'un site bloqué le sont, music.youtube.com comme old.reddit.com.

/** « https://old.reddit.com/r/x » → le site « reddit.com » de la liste, ou null. */
function findSite(sites, address) {
  let url;
  try { url = new URL(address); } catch { return null; }
  if (url.protocol !== "http:" && url.protocol !== "https:") return null;
  return findSiteByHost(sites, url.hostname);
}

/** Le site le plus précis l'emporte : « music.youtube.com » plutôt que « youtube.com ». */
function findSiteByHost(sites, hostname) {
  const host = hostname.toLowerCase().replace(/\.$/, "");
  if (!host) return null;
  let best = null;
  for (const site of sites ?? []) {
    const domain = site.domain;
    if (host !== domain && !host.endsWith("." + domain)) continue;
    if (!best || domain.length > best.domain.length) best = site;
  }
  return best;
}

/**
 * Mode examen : une page web hors des sites autorisés est bloquée.
 * Renvoie false pour tout ce qui n'est pas une page web (pages du navigateur, fichiers…).
 */
function examBlocks(exam, address) {
  if (!exam?.allowed) return false;
  let url;
  try { url = new URL(address); } catch { return false; }
  if (url.protocol !== "http:" && url.protocol !== "https:") return false;
  return !findSiteByHost(exam.allowed, url.hostname);
}

/** Des mots qui ne trompent pas dans l'adresse d'un site, et les fins d'adresse réservées à ces sites. */
const ADULT_WORDS = /porn(?!ic)|xvideo|xnxx|xhamster|redtube|hentai|rule34|camgirl|sexcam/; // pas Pornic, ni Pornichet
const ADULT_ENDINGS = /\.(xxx|porn|sex|adult)$/;
/** Des sites qui aident à décrocher : le mot est dans leur nom, mais il ne faut surtout pas les fermer. */
const HELP = /(^|\.)(yourbrainonporn\.com|pornhelp\.org)$/;

/**
 * L'empreinte d'un domaine sur 40 bits : une case (16 bits) et un reste (24 bits). liste.bin ne contient
 * que ça, jamais un nom. Si ce calcul change, refaire la liste avec outils/liste-adultes.js.
 */
function fingerprint(domain) {
  let a = 0xdeadbeef;
  let b = 0x41c6ce57;
  for (let i = 0; i < domain.length; i++) {
    const c = domain.charCodeAt(i);
    a = Math.imul(a ^ c, 2654435761);
    b = Math.imul(b ^ c, 1597334677);
  }
  a = Math.imul(a ^ (a >>> 16), 2246822507) ^ Math.imul(b ^ (b >>> 13), 3266489909);
  b = Math.imul(b ^ (b >>> 16), 2246822507) ^ Math.imul(a ^ (a >>> 13), 3266489909);
  return [a >>> 16, b >>> 8];
}

/** Ce domaine exact est-il dans la liste ? (voir « pack » dans outils/liste-adultes.js) */
function inList(bytes, domain) {
  const [bucket, rest] = fingerprint(domain);
  const at = (i) => (bytes[i * 4] | (bytes[i * 4 + 1] << 8) | (bytes[i * 4 + 2] << 16) | (bytes[i * 4 + 3] << 24)) >>> 0;
  for (let i = at(bucket), end = at(bucket + 1); i < end; i++) {
    const p = 65537 * 4 + i * 3;
    if ((bytes[p] | (bytes[p + 1] << 8) | (bytes[p + 2] << 16)) === rest) return true;
  }
  return false;
}

let adultList = null; // les octets de liste.bin, une fois lus
let adultListLoading = null;

/** Lit la liste, une seule fois, et seulement si une règle en a besoin. Sans elle, il reste les mots. */
function loadAdultList() {
  return adultListLoading ??= (async () => {
    try {
      const response = await fetch(chrome.runtime.getURL("liste.bin"));
      const bytes = new Uint8Array(await response.arrayBuffer());
      if (bytes.length > 65537 * 4) adultList = bytes;
    } catch {
      adultListLoading = null; // on réessaiera
    }
  })();
}

/** Un site pour adultes : reconnu à son nom de domaine, ou présent dans la grande liste, lui ou un domaine au-dessus. */
function adultHost(hostname) {
  const host = hostname.toLowerCase().replace(/\.$/, "");
  if (HELP.test(host)) return false;
  if (ADULT_WORDS.test(host) || ADULT_ENDINGS.test(host)) return true;
  if (!adultList) return false;
  const parts = host.split(".");
  for (let i = 0; i < parts.length - 1; i++) if (inList(adultList, parts.slice(i).join("."))) return true;
  return false;
}

/** Le site bloqué à cette adresse : un de la liste, ou le blocage des sites pour adultes. */
function findBlocked(state, address) {
  const site = findSite(state?.sites, address);
  if (site || !state?.adult) return site;
  let url;
  try { url = new URL(address); } catch { return null; }
  if (url.protocol !== "http:" && url.protocol !== "https:") return null;
  return adultHost(url.hostname) ? state.adult : null;
}

/** Ce que Tarkyz écrit à la place du nom d'un site discret (HiddenName dans BlockedSite.cs). */
const HIDDEN = "•••";

/** Un site dont le nom ne doit apparaître nulle part : Tarkyz le dit, ou son adresse parle d'elle-même. */
function isDiscreet(site, address) {
  if (site?.name === HIDDEN) return true;
  try { return adultHost(new URL(address).hostname); } catch { return false; }
}

/** La fin de l'adresse de bloque.html. Pour un site discret, elle n'est pas lisible d'un coup d'œil. */
function toHash(address, discreet) {
  const text = encodeURIComponent(address);
  return discreet ? "#~" + btoa(text) : "#" + text;
}

/** L'inverse de toHash. */
function fromHash(hash) {
  return decodeURIComponent(hash.startsWith("#~") ? atob(hash.slice(2)) : hash.slice(1));
}

/** « 2026-12-11 », le jour sur ce PC. */
function todayKey(date = new Date()) {
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, "0")}-${String(date.getDate()).padStart(2, "0")}`;
}

/** Le nombre de tentatives est gardé sur ce PC seulement, et 7 jours au plus. */
const KEEP_DAYS = 7;

/** Le premier jour gardé : aujourd'hui et les 6 jours d'avant. */
const firstDayKept = (now = new Date()) =>
  todayKey(new Date(now.getFullYear(), now.getMonth(), now.getDate() - KEEP_DAYS + 1));

/**
 * Le bilan des 7 derniers jours : le total, les sites les plus tentés, et l'heure qui revient souvent
 * (null si aucune ne se détache). Les sites discrets sont comptés dans « others », sans leur nom.
 */
function weekSummary(attempts, hours, hiddenDomains = [], now = new Date()) {
  const recent = (days) => Object.entries(days ?? {}).filter(([day]) => day >= firstDayKept(now)).map(([, value]) => value);
  const counts = new Map();
  let total = 0;
  let others = 0;
  for (const day of recent(attempts)) {
    for (const [name, count] of Object.entries(day)) {
      total += count;
      // « 18+ » : le nom qu'écrivait Tarkyz 0.8.2.
      if (name === HIDDEN || name === "18+" || adultHost(name) || hiddenDomains.includes(name)) others += count;
      else counts.set(name, (counts.get(name) ?? 0) + count);
    }
  }
  const sites = [...counts].sort((a, b) => b[1] - a[1]);
  others += sites.splice(5).reduce((sum, [, count]) => sum + count, 0);

  const byHour = Array(24).fill(0);
  for (const day of recent(hours)) for (const [hour, count] of Object.entries(day)) byHour[hour] += count;
  const most = Math.max(...byHour);
  const peak = most >= 3 && most * 4 >= byHour.reduce((sum, n) => sum + n, 0) ? byHour.indexOf(most) : null;
  return { total, sites, others, peak };
}

if (typeof module !== "undefined") module.exports = { fingerprint, inList, loadAdultList, findSite, findSiteByHost, findBlocked, adultHost, examBlocks, isDiscreet, toHash, fromHash, HIDDEN, todayKey, firstDayKept, weekSummary };

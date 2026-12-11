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

/** « 2026-12-11 », le jour sur ce PC. */
function todayKey(date = new Date()) {
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, "0")}-${String(date.getDate()).padStart(2, "0")}`;
}

/** Le nombre de tentatives est gardé sur ce PC seulement, et 7 jours au plus. */
const KEEP_DAYS = 7;

if (typeof module !== "undefined") module.exports = { findSite, findSiteByHost, todayKey, KEEP_DAYS };

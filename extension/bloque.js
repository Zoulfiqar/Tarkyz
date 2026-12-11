"use strict";

const WORDS = [
  "Respire, tu t'en sors très bien.",
  "Cette envie va passer. Elles passent toutes.",
  "Tu t'étais promis du temps pour toi. Le voilà.",
  "Le site sera encore là plus tard. Ton temps, non.",
  "Bois un verre d'eau, étire-toi, et on repart.",
  "Encore un petit effort, l'herbe pousse."
];

const $ = (id) => document.getElementById(id);
const address = readAddress();
let site = null;
let block = null; // le site bloqué, ou l'examen en cours
let seen = null; // le nom du site, une fois vu bloqué
let attempts = {}; // aujourd'hui : site → tentatives

/** Seule une adresse web est acceptée : jamais de « javascript: » ou de fichier. */
function readAddress() {
  try {
    const url = new URL(decodeURIComponent(location.hash.slice(1)));
    return url.protocol === "http:" || url.protocol === "https:" ? url : null;
  } catch {
    return null;
  }
}

function show(id, text) {
  $(id).textContent = text;
  $(id).hidden = !text;
}

function remaining() {
  if (!block?.until) return "";
  const minutes = Math.ceil((block.until - Date.now()) / 60000);
  if (minutes <= 0) return "";
  const end = new Date(block.until);
  const clock = end.getHours() === 0 && end.getMinutes() === 0
    ? "minuit"
    : end.toLocaleTimeString("fr-FR", { hour: "2-digit", minute: "2-digit" });
  const left = minutes < 60 ? `${minutes} min`
    : `${Math.floor(minutes / 60)} h${minutes % 60 ? " " + String(minutes % 60).padStart(2, "0") : ""}`;
  return minutes < 18 * 60 ? `◷ encore ${left}, jusqu'à ${clock}` : `◷ encore ${left}`;
}

function render(state) {
  if (state.theme) document.documentElement.dataset.theme = state.theme;
  else delete document.documentElement.dataset.theme;
  document.documentElement.dataset.scene = state.scene ?? "grass";
  window.setScene(state.scene ?? "grass", isDark());

  const host = address?.hostname.replace(/\.$/, "") ?? "";
  const bare = host.replace(/^(www|m)\./, "");
  site = findSiteByHost(state.sites, host);
  const exam = !site && address && examBlocks(state.exam, address.href) ? state.exam : null;
  block = site ?? exam;
  const name = site?.name ?? seen ?? (bare || "Ce site");
  showAllowed(exam);

  if (site) {
    seen = name;
    document.title = `${name} est bloqué par Tarkyz`;
    show("titre", `${name} est bloqué par Tarkyz`);
    show("detail", `Règle « ${site.rule} »${site.limit ? ` · limite de ${site.limit} min atteinte` : ""}${site.strict ? " · [■] mode strict" : ""}`);
    show("reste", remaining());
    show("mot", WORDS[Math.floor(Date.now() / 600000) % WORDS.length]);
    show("objectif", state.goal ? `Ton objectif : ${state.goal}` : "");
    show("tentatives", attemptsText(name));
  } else if (exam) {
    seen = name;
    document.title = `${name} est fermé pendant l'examen`;
    show("titre", `${name} est fermé pendant l'examen`);
    show("detail", `Mode examen · règle « ${exam.rule} »${exam.strict ? " · [■] mode strict" : ""} · seuls ces sites sont ouverts :`);
    show("reste", remaining());
    show("mot", WORDS[Math.floor(Date.now() / 600000) % WORDS.length]);
    show("objectif", state.goal ? `Ton objectif : ${state.goal}` : "");
    show("tentatives", "");
  } else {
    document.title = `${name} est libre`;
    show("titre", `${name} est libre`);
    show("detail", state.link === "ok" ? "Plus rien ne le bloque en ce moment." : "Tarkyz ne répond plus pour l'instant.");
    show("reste", "");
    show("mot", seen && state.link === "ok" ? "Bravo, tu as tenu ! 🌻" : "");
    show("objectif", "");
    show("tentatives", "");
  }

  $("ouvrir").hidden = Boolean(block) || !address;
  if (address) $("ouvrir").href = address.href;
}

/** « 3ᵉ tentative aujourd'hui, et tu tiens bon 💪 » */
function attemptsText(name) {
  const count = attempts[name] ?? 0;
  if (count === 0) return "";
  const total = Object.values(attempts).reduce((sum, n) => sum + n, 0);
  const others = total > count ? ` · ${total} sur tous les sites` : "";
  return count === 1
    ? `1ʳᵉ tentative aujourd'hui${others}`
    : `${count}ᵉ tentative aujourd'hui, et tu tiens bon 💪${others}`;
}

/** Les sites ouverts pendant l'examen, à un clic. Un nom par site, même s'il a plusieurs adresses. */
function showAllowed(exam) {
  const list = $("autorises");
  const names = new Set();
  list.replaceChildren(...(exam?.allowed ?? [])
    .filter((site) => !names.has(site.name) && names.add(site.name))
    .slice(0, 12)
    .map((site) => {
      const item = document.createElement("li");
      const link = document.createElement("a");
      link.href = "https://" + site.domain + "/";
      link.textContent = site.name;
      item.append(link);
      return item;
    }));
  list.hidden = list.children.length === 0;
}

function isDark() {
  const theme = document.documentElement.dataset.theme;
  return theme ? theme === "dark" : matchMedia("(prefers-color-scheme: dark)").matches;
}

async function refresh() {
  const [{ state }, { attempts: all = {} }] = await Promise.all([
    chrome.storage.session.get("state"), chrome.storage.local.get("attempts")]);
  attempts = all[todayKey()] ?? {};
  render(state ?? { link: "absent", sites: [] });
}

$("fermer").addEventListener("click", async () => {
  const tab = await chrome.tabs.getCurrent();
  const others = await chrome.tabs.query({ currentWindow: true });
  // Fermer le seul onglet fermerait toute la fenêtre : on en ouvre un neuf avant.
  if (others.length < 2) await chrome.tabs.create({});
  chrome.tabs.remove(tab.id);
});

// Une autre adresse bloquée dans le même onglet ne change que la fin de l'adresse : on relit tout.
addEventListener("hashchange", () => location.reload());
chrome.storage.session.onChanged.addListener(refresh);
chrome.storage.local.onChanged.addListener(refresh);
matchMedia("(prefers-color-scheme: dark)").addEventListener("change", refresh);
setInterval(() => { if (block) show("reste", remaining()); }, 10000);
refresh();

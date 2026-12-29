"use strict";

const WORDS = FRENCH ? [
  "Respire, tu t'en sors très bien.",
  "Cette envie va passer. Elles passent toutes.",
  "Tu t'étais promis du temps pour toi. Le voilà.",
  "Le site sera encore là plus tard. Ton temps, non.",
  "Bois un verre d'eau, étire-toi, et on repart.",
  "Encore un petit effort, l'herbe pousse."
] : [
  "Breathe, you're doing great.",
  "This urge will pass. They all do.",
  "You promised yourself some time. Here it is.",
  "The site will still be there later. Your time won't.",
  "Drink a glass of water, stretch, and off we go.",
  "One more little effort, the grass is growing."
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
    const url = new URL(fromHash(location.hash));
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
    ? t("minuit", "midnight")
    : end.toLocaleTimeString(t("fr-FR", "en-GB"), { hour: "2-digit", minute: "2-digit" });
  const left = minutes < 60 ? `${minutes} min`
    : `${Math.floor(minutes / 60)} h${minutes % 60 ? " " + String(minutes % 60).padStart(2, "0") : ""}`;
  return minutes < 18 * 60 ? t(`◷ encore ${left}, jusqu'à ${clock}`, `◷ ${left} left, until ${clock}`) : t(`◷ encore ${left}`, `◷ ${left} left`);
}

function render(state) {
  if (state.theme) document.documentElement.dataset.theme = state.theme;
  else delete document.documentElement.dataset.theme;
  document.documentElement.dataset.scene = state.scene ?? "grass";
  window.setScene(state.scene ?? "grass", isDark());

  const host = address?.hostname.replace(/\.$/, "") ?? "";
  const bare = host.replace(/^(www|m)\./, "");
  site = address ? findBlocked(state, address.href) : null;
  const exam = !site && address && examBlocks(state.exam, address.href) ? state.exam : null;
  block = site ?? exam;
  // Un site discret le reste une fois libre : son adresse cachée s'en souvient.
  const discreet = location.hash.startsWith("#~") || isDiscreet(site, address?.href);
  const name = discreet ? t("Ce site", "This site") : site?.name ?? seen ?? (bare || t("Ce site", "This site"));
  showAllowed(exam);

  if (site) {
    seen = name;
    document.title = t(`${name} est bloqué par Tarkyz`, `${name} is blocked by Tarkyz`);
    show("titre", document.title);
    show("detail", [
      discreet ? "" : t(`Règle « ${site.rule} »`, `Rule “${site.rule}”`), // le nom de la règle peut en dire trop
      site.limit ? t(`limite de ${site.limit} min atteinte`, `${site.limit} min limit reached`) : "",
      site.strict ? t("[■] mode strict", "[■] strict mode") : ""
    ].filter(Boolean).join(" · "));
    show("reste", remaining());
    show("mot", WORDS[Math.floor(Date.now() / 600000) % WORDS.length]);
    show("objectif", state.goal ? t(`Ton objectif : ${state.goal}`, `Your goal: ${state.goal}`) : "");
    show("tentatives", attemptsText(site.name));
  } else if (exam) {
    seen = name;
    document.title = t(`${name} est fermé par ta liste blanche`, `${name} is closed by your allowlist`);
    show("titre", document.title);
    show("detail", t(`Liste blanche · règle « ${exam.rule} »`, `Allowlist · rule “${exam.rule}”`)
      + (exam.strict ? t(" · [■] mode strict", " · [■] strict mode") : "")
      + t(" · seuls ces sites sont ouverts :", " · only these sites are open:"));
    show("reste", remaining());
    show("mot", WORDS[Math.floor(Date.now() / 600000) % WORDS.length]);
    show("objectif", state.goal ? t(`Ton objectif : ${state.goal}`, `Your goal: ${state.goal}`) : "");
    show("tentatives", "");
  } else {
    document.title = t(`${name} est libre`, `${name} is free`);
    show("titre", document.title);
    show("detail", state.link === "ok" ? t("Plus rien ne le bloque en ce moment.", "Nothing blocks it right now.")
      : t("Tarkyz ne répond plus pour l'instant.", "Tarkyz isn't answering for now."));
    show("reste", "");
    show("mot", seen && state.link === "ok" ? t("Bravo, tu as tenu ! 🌻", "Well done, you held on! 🌻") : "");
    show("objectif", "");
    show("tentatives", "");
  }

  show("serie", block ? heldText(state.held) : "");
  $("ouvrir").hidden = Boolean(block) || !address;
  if (address) $("ouvrir").href = address.href;
}

/** « 3ᵉ tentative aujourd'hui, et tu tiens bon 💪 » */
function attemptsText(name) {
  const count = attempts[name] ?? 0;
  if (count === 0) return "";
  const total = Object.values(attempts).reduce((sum, n) => sum + n, 0);
  const others = total > count ? t(` · ${total} sur tous les sites`, ` · ${total} across all sites`) : "";
  if (!FRENCH) {
    return count === 1 ? `1st attempt today${others}` : `Attempt no. ${count} today, and you're holding on 💪${others}`;
  }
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
  if (state?.adult) await loadAdultList();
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
translatePage();
refresh();

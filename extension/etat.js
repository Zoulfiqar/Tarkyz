"use strict";

async function refresh() {
  const saved = await chrome.storage.session.get(["state", "incognito"]);
  const state = saved.state ?? { link: "absent", sites: [] };
  if (state.theme) document.documentElement.dataset.theme = state.theme;
  document.documentElement.dataset.scene = state.scene ?? "grass";

  // Les sites discrets sont comptés, jamais nommés.
  const all = [...new Set([...state.sites, ...(state.adult ? [state.adult] : [])].map((site) => site.name))];
  const names = all.filter((name) => name !== HIDDEN);
  const others = all.length > names.length ? t(" et d'autres", " and others") : "";
  const open = [...new Set((state.exam?.allowed ?? []).map((site) => site.name))];
  const [link, text] = {
    ok: [t("(●) reliée à Tarkyz", "(●) linked to Tarkyz"), state.exam
      ? t(`Liste blanche : seuls ${list(open, 6)} ${open.length === 1 ? "est ouvert" : "sont ouverts"}.`,
        `Allowlist: only ${list(open, 6)} ${open.length === 1 ? "is" : "are"} open.`)
      : names.length === 0 && others
      ? t("Des sites sont bloqués en ce moment.", "Some sites are blocked right now.")
      : names.length === 0
      ? t("Aucun site bloqué en ce moment. Profite !", "No site blocked right now. Enjoy!")
      : t(`${names.length === 1 ? "Bloqué" : "Bloqués"} en ce moment : ${list(names, 8)}${others}`, `Blocked right now: ${list(names, 8)}${others}`)],
    service: [t("(×) service injoignable", "(×) service unreachable"),
      t("Tarkyz est installé, mais son moteur ne répond pas.", "Tarkyz is installed, but its engine isn't answering.")],
    absent: [t("(×) Tarkyz introuvable", "(×) Tarkyz not found"),
      t("Cette extension accompagne l'appli Tarkyz pour Windows (0.4 ou plus récente).",
        "This extension goes with the Tarkyz app for Windows (0.4 or newer).")]
  }[state.link];

  document.getElementById("lien").textContent = link;
  document.getElementById("texte").textContent = text;
  document.getElementById("installer").hidden = state.link !== "absent";
  document.getElementById("prive").hidden = state.link !== "ok" || saved.incognito !== false;

  const held = state.link === "ok" ? heldText(state.held) : "";
  document.getElementById("serie").textContent = held;
  document.getElementById("serie").hidden = !held;

  // « ◔ YouTube : 12 min sur 30 aujourd'hui », pour les sites encore ouverts qui ont une limite.
  const limits = document.getElementById("limites");
  const seen = new Set();
  limits.replaceChildren(...(state.link === "ok" ? state.limited ?? [] : [])
    .filter((site) => !seen.has(site.name) && seen.add(site.name))
    .slice(0, 6)
    .map((site) => {
      const item = document.createElement("li");
      const name = site.name === HIDDEN ? t("Autres sites", "Other sites") : site.name;
      item.textContent = t(`◔ ${name} : ${Math.floor(site.used / 60)} min sur ${site.limit} aujourd'hui`,
        `◔ ${name}: ${Math.floor(site.used / 60)} of ${site.limit} min today`);
      return item;
    }));
  limits.hidden = limits.children.length === 0;
  await showWeek(state);
}

/** « 7 derniers jours : 31 tentatives, surtout vers 22 h », puis les sites les plus tentés. */
async function showWeek(state) {
  const { attempts, hours } = await chrome.storage.local.get(["attempts", "hours"]);
  const hidden = state.sites.filter((site) => site.name === HIDDEN).map((site) => site.domain);
  const week = weekSummary(attempts, hours, hidden);
  document.getElementById("bilan").hidden = week.total === 0;

  const clock = (hour) => `${hour % 12 || 12} ${hour < 12 ? "am" : "pm"}`;
  document.getElementById("bilan-titre").textContent = t(
    `7 derniers jours : ${week.total} ${week.total === 1 ? "tentative" : "tentatives"}${week.peak === null ? "" : `, surtout vers ${week.peak} h`}`,
    `Last 7 days: ${week.total} ${week.total === 1 ? "attempt" : "attempts"}${week.peak === null ? "" : `, mostly around ${clock(week.peak)}`}`);

  const rows = week.others > 0 ? [...week.sites, [t("Autres sites", "Other sites"), week.others]] : week.sites;
  document.getElementById("bilan-sites").replaceChildren(...rows.map(([name, count]) => {
    const item = document.createElement("li");
    item.textContent = t(`× ${name} : ${count} fois`, `× ${name}: ${count === 1 ? "once" : `${count} times`}`);
    return item;
  }));
}

/** Les premiers noms, puis « … » s'il y en a plus. */
function list(names, most) {
  return names.slice(0, most).join(", ") + (names.length > most ? "…" : "");
}

chrome.storage.session.onChanged.addListener(refresh);
chrome.storage.local.onChanged.addListener(refresh);
translatePage();
refresh();

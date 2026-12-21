"use strict";

async function refresh() {
  const saved = await chrome.storage.session.get(["state", "incognito"]);
  const state = saved.state ?? { link: "absent", sites: [] };
  if (state.theme) document.documentElement.dataset.theme = state.theme;
  document.documentElement.dataset.scene = state.scene ?? "grass";

  const names = [...new Set([...state.sites, ...(state.adult ? [state.adult] : [])].map((site) => site.name))];
  const open = [...new Set((state.exam?.allowed ?? []).map((site) => site.name))];
  const [link, text] = {
    ok: [t("(●) reliée à Tarkyz", "(●) linked to Tarkyz"), state.exam
      ? t(`Liste blanche : seuls ${list(open, 6)} ${open.length === 1 ? "est ouvert" : "sont ouverts"}.`,
        `Allowlist: only ${list(open, 6)} ${open.length === 1 ? "is" : "are"} open.`)
      : names.length === 0
      ? t("Aucun site bloqué en ce moment. Profite !", "No site blocked right now. Enjoy!")
      : t(`${names.length === 1 ? "Bloqué" : "Bloqués"} en ce moment : ${list(names, 8)}`, `Blocked right now: ${list(names, 8)}`)],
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

  // « ◔ YouTube : 12 min sur 30 aujourd'hui », pour les sites encore ouverts qui ont une limite.
  const limits = document.getElementById("limites");
  const seen = new Set();
  limits.replaceChildren(...(state.link === "ok" ? state.limited ?? [] : [])
    .filter((site) => !seen.has(site.name) && seen.add(site.name))
    .slice(0, 6)
    .map((site) => {
      const item = document.createElement("li");
      item.textContent = t(`◔ ${site.name} : ${Math.floor(site.used / 60)} min sur ${site.limit} aujourd'hui`,
        `◔ ${site.name}: ${Math.floor(site.used / 60)} of ${site.limit} min today`);
      return item;
    }));
  limits.hidden = limits.children.length === 0;
}

/** Les premiers noms, puis « … » s'il y en a plus. */
function list(names, most) {
  return names.slice(0, most).join(", ") + (names.length > most ? "…" : "");
}

chrome.storage.session.onChanged.addListener(refresh);
translatePage();
refresh();

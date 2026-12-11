"use strict";

async function refresh() {
  const state = (await chrome.storage.session.get("state")).state ?? { link: "absent", sites: [] };
  if (state.theme) document.documentElement.dataset.theme = state.theme;
  document.documentElement.dataset.scene = state.scene ?? "grass";

  const names = [...new Set(state.sites.map((site) => site.name))];
  const open = [...new Set((state.exam?.allowed ?? []).map((site) => site.name))];
  const [link, text] = {
    ok: ["(●) reliée à Tarkyz", state.exam
      ? `Mode examen : seuls ${open.slice(0, 6).join(", ")}${open.length > 6 ? "…" : ""} ${open.length === 1 ? "est ouvert" : "sont ouverts"}.`
      : names.length === 0
      ? "Aucun site bloqué en ce moment. Profite !"
      : `${names.length === 1 ? "Bloqué" : "Bloqués"} en ce moment : ${names.slice(0, 8).join(", ")}${names.length > 8 ? "…" : ""}`],
    service: ["(×) service injoignable", "Tarkyz est installé, mais son moteur ne répond pas."],
    absent: ["(×) Tarkyz introuvable", "Cette extension accompagne l'appli Tarkyz pour Windows (0.4 ou plus récente)."]
  }[state.link];

  document.getElementById("lien").textContent = link;
  document.getElementById("texte").textContent = text;
  document.getElementById("installer").hidden = state.link !== "absent";

  // « ◔ YouTube : 12 min sur 30 aujourd'hui », pour les sites encore ouverts qui ont une limite.
  const limits = document.getElementById("limites");
  const seen = new Set();
  limits.replaceChildren(...(state.link === "ok" ? state.limited ?? [] : [])
    .filter((site) => !seen.has(site.name) && seen.add(site.name))
    .slice(0, 6)
    .map((site) => {
      const item = document.createElement("li");
      item.textContent = `◔ ${site.name} : ${Math.floor(site.used / 60)} min sur ${site.limit} aujourd'hui`;
      return item;
    }));
  limits.hidden = limits.children.length === 0;
}

chrome.storage.session.onChanged.addListener(refresh);
refresh();

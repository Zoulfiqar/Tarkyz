"use strict";

async function refresh() {
  const state = (await chrome.storage.session.get("state")).state ?? { link: "absent", sites: [] };
  if (state.theme) document.documentElement.dataset.theme = state.theme;
  document.documentElement.dataset.scene = state.scene ?? "grass";

  const names = [...new Set(state.sites.map((site) => site.name))];
  const [link, text] = {
    ok: ["(●) reliée à Tarkyz", names.length === 0
      ? "Aucun site bloqué en ce moment. Profite !"
      : `${names.length === 1 ? "Bloqué" : "Bloqués"} en ce moment : ${names.slice(0, 8).join(", ")}${names.length > 8 ? "…" : ""}`],
    service: ["(×) service injoignable", "Tarkyz est installé, mais son moteur ne répond pas."],
    absent: ["(×) Tarkyz introuvable", "Cette extension accompagne l'appli Tarkyz pour Windows (0.4 ou plus récente)."]
  }[state.link];

  document.getElementById("lien").textContent = link;
  document.getElementById("texte").textContent = text;
  document.getElementById("installer").hidden = state.link !== "absent";
}

chrome.storage.session.onChanged.addListener(refresh);
refresh();

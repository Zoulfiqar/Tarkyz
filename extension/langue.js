"use strict";

// Les pages de l'extension parlent la langue du navigateur : français, ou anglais pour tous les autres.
const FRENCH = (navigator.language || "fr").toLowerCase().startsWith("fr");

/** Le texte dans la langue du navigateur. */
function t(french, english) {
  return FRENCH ? french : english;
}

/** « ✿ 5 jours tenus de suite », ou rien. Un Tarkyz plus ancien ne le dit pas. */
function heldText(held) {
  if (!Number.isInteger(held) || held < 1) return "";
  return held === 1 ? t("✿ 1 jour tenu", "✿ 1 day held") : t(`✿ ${held} jours tenus de suite`, `✿ ${held} days held in a row`);
}

/** Les textes écrits dans la page HTML : chacun porte sa version anglaise dans data-en. */
function translatePage() {
  document.documentElement.lang = FRENCH ? "fr" : "en";
  if (FRENCH) return;
  for (const element of document.querySelectorAll("[data-en]")) element.textContent = element.dataset.en;
}
"use strict";

// Les pages de l'extension parlent la langue du navigateur : français, ou anglais pour tous les autres.
const FRENCH = (navigator.language || "fr").toLowerCase().startsWith("fr");

/** Le texte dans la langue du navigateur. */
function t(french, english) {
  return FRENCH ? french : english;
}

/** Les textes écrits dans la page HTML : chacun porte sa version anglaise dans data-en. */
function translatePage() {
  document.documentElement.lang = FRENCH ? "fr" : "en";
  if (FRENCH) return;
  for (const element of document.querySelectorAll("[data-en]")) element.textContent = element.dataset.en;
}
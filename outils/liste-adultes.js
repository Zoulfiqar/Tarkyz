"use strict";

// Refait extension/liste.bin, la grande liste des sites pour adultes, à partir de listes publiques :
//   node outils/liste-adultes.js [dossier où garder les listes téléchargées]
// À relancer avant une sortie. Aucune adresse n'est écrite en clair : seulement une empreinte de chacune.
// Les sources et leurs licences sont citées dans extension/liste-sources.txt.

const fs = require("node:fs");
const os = require("node:os");
const path = require("node:path");
const { execFileSync } = require("node:child_process");
const { fingerprint, inList, adultHost } = require("../extension/adresses.js");

const RAW = "https://raw.githubusercontent.com/";
// StevenBlack reprend Sinfonietta et tiuxo : leurs trois listes ne comptent que pour une voix.
// 4skinSkywalker contient aussi des régies publicitaires : elle ne confirme jamais rien à elle seule.
const SOURCES = [
  { file: "stevenblack.txt", voice: "S", url: RAW + "StevenBlack/hosts/master/alternates/porn-only/hosts" },
  { file: "sinfonietta.txt", voice: "S", url: RAW + "Sinfonietta/hostfiles/master/pornography-hosts" },
  { file: "tiuxo.txt", voice: "S", url: RAW + "tiuxo/hosts/master/porn" },
  { file: "blocklistproject.txt", voice: "B", url: RAW + "blocklistproject/Lists/master/alt-version/porn-nl.txt" },
  { file: "shadowwhisperer.txt", voice: "W", url: RAW + "ShadowWhisperer/BlockLists/master/Lists/Adult" },
  { file: "4skinskywalker.txt", voice: "", url: RAW + "4skinSkywalker/Anti-Porn-HOSTS-File/master/HOSTS.txt" },
];
const POPULAR = { file: "tranco.zip", url: "https://tranco-list.eu/top-1m.csv.zip" };
const SUFFIXES = { file: "suffixes.dat", url: "https://publicsuffix.org/list/public_suffix_list.dat" };

/** Des mots assez clairs pour se passer d'une deuxième voix. */
const CLEAR = /porn(?!ic)|xvideo|xnxx|xhamster|(?<![a-z])xxx(?!lutz)|hentai|rule34|fuck|milf|bokep|nsfw|pussy|blowjob|creampie|bukkake|chudai|redtube|sex(cam|vid|tube|chat)/;

/** Des hébergeurs où chaque sous-domaine est le site de quelqu'un d'autre. */
const HOSTS = ["blogspot.com", "tumblr.com", "wordpress.com", "livejournal.com", "weebly.com", "wixsite.com", "over-blog.com", "canalblog.com", "skyrock.com"];

/** Relu à la main : confirmés par deux listes, et pourtant pas des sites pour adultes. */
const NOT_ADULT = new Set([
  "cafepress.com", "hmv.co.jp", "wnycstudios.org", "fark.com", "unex.es", "more.com", "pat.com", "marieclaire.it", "suruga-ya.jp",
  "cduniverse.com", "annsummers.com", "lovehoney.co.uk", "invisionfree.com", "dmhy.org", "xxlmag.com", "thechive.com", "chomikuj.pl",
  "grindr.com", "grindr.mobi", "quoka.de", "comics.guru", "iwankhd.com", "goldengate.hu", "modelmayhem.com", "girlswithmuscle.com",
  "astalavr.com", "mangago.me", "badoo.com", "knuddels.de", "dmm.com", "universalmusic.fr", "npns.fr", "animeaddicts.hu",
  // Éducation sexuelle, et aide pour décrocher.
  "scarleteen.com", "beducated.com", "sexaddict.com", "xxxchurch.com",
]);

const VALID = /^(?=.{4,253}$)([a-z0-9_]([a-z0-9_-]{0,61}[a-z0-9_])?\.)+[a-z][a-z0-9-]{1,62}$/;

function parentsOf(domain) {
  const parts = domain.split(".");
  return parts.slice(1, -1).map((_, i) => parts.slice(i + 1).join("."));
}

async function download({ file, url }, folder) {
  const target = path.join(folder, file);
  if (fs.existsSync(target)) return target;
  const response = await fetch(url, { signal: AbortSignal.timeout(90000) });
  if (!response.ok) throw new Error(`${url} : ${response.status}`);
  fs.writeFileSync(target, Buffer.from(await response.arrayBuffer()));
  return target;
}

/** Le fichier : 65 537 positions (uint32, petit-boutiste), puis 3 octets par site, rangés par case. */
function pack(domains) {
  const buckets = Array.from({ length: 65536 }, () => new Set());
  for (const domain of domains) {
    const [bucket, rest] = fingerprint(domain);
    buckets[bucket].add(rest);
  }
  const total = buckets.reduce((sum, b) => sum + b.size, 0);
  const bytes = Buffer.alloc(65537 * 4 + total * 3);
  let position = 0;
  buckets.forEach((bucket, i) => {
    bytes.writeUInt32LE(position, i * 4);
    for (const rest of [...bucket].sort((a, b) => a - b)) bytes.writeUIntLE(rest, 65537 * 4 + position++ * 3, 3);
  });
  bytes.writeUInt32LE(position, 65536 * 4);
  return bytes;
}

async function main() {
  const folder = process.argv[2] ?? fs.mkdtempSync(path.join(os.tmpdir(), "tarkyz-listes-"));
  await Promise.all([...SOURCES, POPULAR, SUFFIXES].map((source) => download(source, folder)));

  const voices = new Map(); // domaine → les voix qui le citent
  for (const { file, voice } of SOURCES) {
    let count = 0;
    for (const line of fs.readFileSync(path.join(folder, file), "utf8").split(/\r?\n/)) {
      const domain = line.replace(/[#!].*/, "").trim().toLowerCase().split(/\s+/).pop().replace(/^www\./, "");
      if (!VALID.test(domain)) continue;
      count++;
      const known = voices.get(domain) ?? "";
      if (!known.includes(voice) || !voices.has(domain)) voices.set(domain, known + voice);
    }
    console.log(`${file} : ${count}`);
    if (count === 0) throw new Error(`${file} est vide : la liste a changé de forme ou d'adresse.`);
  }

  execFileSync(path.join(process.env.SystemRoot ?? "C:\\Windows", "System32", "tar.exe"), ["-x", "-f", path.join(folder, POPULAR.file), "-C", folder]);
  const popular = new Map(fs.readFileSync(path.join(folder, "top-1m.csv"), "utf8").split(/\r?\n/).filter(Boolean)
    .map((line) => line.split(",")).map(([rank, domain]) => [domain, Number(rank)]));
  const suffixes = new Set(fs.readFileSync(path.join(folder, SUFFIXES.file), "utf8").split(/\r?\n/).map((l) => l.trim()).filter((l) => l && !l.startsWith("//")));

  const refused = [];
  const kept = new Set();
  for (const [domain, voice] of voices) {
    if (suffixes.has(domain) || NOT_ADULT.has(domain)) { refused.push(domain); continue; }
    const parents = parentsOf(domain);
    const wellKnown = popular.has(domain)
      || parents.some((p) => popular.get(p) <= 10000 && !HOSTS.includes(p) && !suffixes.has(p));
    const enough = voice.length >= (wellKnown ? 2 : 1) || CLEAR.test(domain);
    if (enough) kept.add(domain); else refused.push(domain);
  }

  // Un site gardé couvre ses sous-domaines, et l'extension reconnaît déjà seule les noms évidents.
  const final = [...kept].filter((domain) => !adultHost(domain) && !parentsOf(domain).some((p) => kept.has(p)));
  const bytes = pack(final);
  for (const domain of final) if (!inList(bytes, domain)) throw new Error("Absent du fichier : " + domain);

  fs.writeFileSync(path.join(__dirname, "..", "extension", "liste.bin"), bytes);
  const known = [...final].filter((d) => popular.has(d)).sort((a, b) => popular.get(a) - popular.get(b));
  console.log(`cités : ${voices.size}, refusés : ${refused.length}, reconnus à leur nom ou déjà couverts : ${kept.size - final.length}`);
  console.log(`gardés : ${final.length}, ${(bytes.length / 1048576).toFixed(1)} Mo`);
  fs.writeFileSync(path.join(folder, "gardes-connus.txt"), known.join("\n")); // à relire
  fs.writeFileSync(path.join(folder, "refuses.txt"), refused.join("\n"));
  console.log(`À relire : ${path.join(folder, "gardes-connus.txt")}`);
}

if (require.main === module) main().catch((error) => { console.error(error.message); process.exit(1); });

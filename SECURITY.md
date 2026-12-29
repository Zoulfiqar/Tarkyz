# 🔐 Sécurité

**Une prairie devant, un coffre-fort derrière.** 🌿

Tarkyz repose sur un principe : **l'interface n'a aucun pouvoir, et le service ne fait confiance à personne.** L'appli que tu vois demande. Un service Windows isolé vérifie, décide et applique.

## 🏗️ Trois pièces, chacune à sa place

| Pièce | Droits | Mission |
|---|---|---|
| 🌿 `Tarkyz.exe` | Utilisateur standard | L'interface. Elle demande, elle n'impose rien. |
| 🔒 `TarkyzService` | Système | Le cerveau. Il valide chaque requête avant d'agir. |
| 👀 `TarkyzWatchdog` | Système | Le gardien. Si le service s'arrête, il le relance. |

## 🛡️ Ce qu'on a prévu

| La menace | Notre réponse |
|---|---|
| 🎭 **Un programme se fait passer pour Tarkyz** | Le service identifie chaque processus qui lui parle et n'accepte que l'exécutable installé dans `Program Files`. Le réseau ? Porte fermée. |
| 🦠 **On détourne Tarkyz contre Windows** | Processus critiques, services, sites de Microsoft et des grands antivirus : intouchables. |
| 💉 **On injecte du code dans le fichier hosts** | Chaque domaine est validé caractère par caractère. Tarkyz n'écrit que dans sa section, et tes lignes restent les tiennes. |
| ✏️ **On modifie les règles en douce** | Leur dossier est réservé au système et aux administrateurs. Propriétaire vérifié à chaque démarrage, liens piégés refusés. |
| 🌊 **On noie le service sous les requêtes** | Connexions, taille et durée des échanges : tout est plafonné. |
| ⏰ **On ruse pour échapper au mode strict** | Horloge protégée, applis renommées démasquées, règles verrouillées avant l'heure. |
| ⚡ **Le courant saute en pleine écriture** | Écriture atomique, et la dernière version valide reprend le relais. |
| ⬆️ **On piège une mise à jour** | Téléchargée en HTTPS depuis ce dépôt uniquement, dans un dossier réservé aux administrateurs, et comparée à son empreinte SHA-256 avant d'être installée. Une signature faite hors de GitHub, avec une clé que seul l'auteur détient, est prête : dès qu'elle sera en place, une version sans signature valide sera refusée, même si quelqu'un la modifiait sur GitHub. |
| 📦 **Une dépendance a une faille** | Audit à chaque compilation : si c'est grave, rien ne sort. Chaque version est publiée avec son empreinte SHA-256. |
| 🔗 **On pirate un outil de compilation** | Chaque action GitHub est verrouillée sur un commit précis : personne ne peut la changer dans notre dos. Dependabot propose chaque mois les nouvelles versions, et chacune repasse par l'essai complet. |
| 🌐 **Une page web détourne l'extension** | La page de blocage n'ouvre que des adresses http et https, n'affiche que du texte, et aucun site ne peut l'afficher chez lui. Tarkyz n'écoute que son extension, qui peut seulement demander la liste des sites bloqués, et ajouter du temps passé ou une tentative, jamais en retirer. |

## 🤫 Ta vie privée

Zéro compte, zéro serveur, zéro télémétrie. Tarkyz ne va sur Internet que pour chercher une mise à jour, et seulement si tu le demandes. Le meilleur moyen de ne jamais perdre tes données, c'est de ne jamais les prendre.

**Et l'extension de navigateur ?** Elle compare l'adresse que tu ouvres à la liste des sites bloqués, dans ton navigateur, et l'oublie aussitôt. Elle garde seulement, dans ton navigateur, combien de fois tu as tenté d'ouvrir chaque site bloqué, et vers quelles heures, sur 7 jours. Elle ne lit pas le contenu des pages. Elle dit à Tarkyz le temps passé sur un site qui a une limite par jour, si elle a le droit de tourner en navigation privée, et « une tentative de plus », sans dire sur quel site : Tarkyz garde ce nombre par jour, sur ton PC, pendant 30 jours. Il n'accepte le temps passé que pour ces sites, jamais plus de temps qu'il ne s'en est écoulé, et ne peut que l'ajouter : au pire, un site est bloqué plus tôt, jamais débloqué. Pour le mode examen, Tarkyz note aussi quel navigateur lui parle, pour fermer les autres. Ce mode reste un coup de pouce : quelqu'un de très décidé peut le contourner, contrairement au blocage des sites par Windows.

## 🚪 La sortie reste ouverte

Un administrateur peut toujours arrêter et désinstaller Tarkyz. **C'est un choix** : on protège ta concentration, on ne prend pas ton PC en otage.

Deux cas dépassent notre rôle : un attaquant déjà administrateur de la machine, et un programme malveillant déjà actif dans ta session. Pour ceux-là, il y a l'antivirus, et Tarkyz veille à ne jamais le gêner.

## 🐛 Tu as trouvé une faille ?

Bien joué ! Raconte-nous ça en privé : onglet **Security**, puis **Report a vulnerability**. Donne la version, les étapes pour la reproduire et ce qu'elle permet, et garde le secret jusqu'au correctif.

Les correctifs de sécurité sortent toujours dans la dernière version : reste à jour. 🌱

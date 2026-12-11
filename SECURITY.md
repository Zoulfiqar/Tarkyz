# 🔐 Sécurité

## Signaler une faille

Merci de ne pas la raconter dans une Issue publique : passe par l'onglet **Security** du projet, puis **Report a vulnerability**. Le message reste privé, le temps de corriger.

## Ce que Tarkyz peut faire sur un PC, et ses garde-fous

Le service de Tarkyz a tous les droits sur le PC : il lui en faut pour fermer des applis et bloquer des sites. Il se méfie donc de tout ce qu'on lui demande.

| Risque | Garde-fou |
|---|---|
| Un autre programme donne des ordres au service | Il ne répond qu'à `Tarkyz.exe`, installé dans un dossier protégé par Windows. Rien n'est accessible depuis le réseau. |
| Tarkyz sert à bloquer l'antivirus ou les mises à jour | Les applis de Windows, les programmes lancés comme services, et les sites de Microsoft et des principaux antivirus ne peuvent pas être bloqués. |
| Une règle piégée écrit n'importe quoi dans le fichier hosts | Seules des adresses de site valables sont acceptées, et tes propres lignes ne sont jamais modifiées. |
| Les règles sont modifiées en douce | Leur dossier n'est ouvert qu'à Windows et aux administrateurs. |
| Une coupure de courant abîme les règles | La version précédente est gardée et reprise. |
| Une bibliothèque utilisée a une faille connue | La compilation s'arrête si la faille est grave. |

## Ce que Tarkyz n'empêche pas

Un administrateur du PC peut toujours l'arrêter et le désinstaller : c'est voulu. Un programme malveillant qui tourne déjà sous ton compte peut piloter les fenêtres ouvertes, celle de Tarkyz comme les autres.

# 🌻 Participer à Tarkyz

Un bug, une idée ? Ouvre une [Issue](../../issues/new/choose). Pour une faille de sécurité, passe plutôt par [le signalement privé](SECURITY.md).

## Proposer du code

1. Copie le projet (**Fork**), puis crée une branche.
2. Garde le style en place : code et commentaires en anglais. Tarkyz parle français et anglais :
   - dans le code, écris le texte en français dans `Lang.T("…")`, ou `Lang.Pick($"…", $"…")` s'il contient des variables ;
   - dans le XAML, écris-le simplement en français ;
   - ajoute sa version anglaise dans `src/Tarkyz.UI/Lang.En.cs` ;
   - dans l'extension, utilise `t("français", "english")` dans le code et l'attribut `data-en="…"` dans le HTML.
3. Vérifie que tout compile et que les tests passent. Un test échoue si un texte n'a pas sa version anglaise.

   ```powershell
   dotnet test
   node --test tests/extension/adresses.test.js
   ```

4. Ajoute une ligne au [journal des versions](CHANGELOG.md), sous « Prochaine version », si ton changement se voit.

5. Ouvre une **Pull request** en expliquant ce que ça change pour l'utilisateur.

Chaque proposition est relue avant d'être acceptée. GitHub la compile, lance les tests, puis installe et essaie Tarkyz sur une machine Windows toute neuve.

En participant, tu acceptes que ton code soit publié sous [licence MIT](LICENSE).

using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Tarkyz.Core.Strict;

/// <summary>
/// The emergency unlock with more effort: instead of the code, a sentence to copy out by hand. It
/// stings on purpose (the author's choice): it mocks the giving in, never the person's worth.
/// The code stays behind the scenes: the app sends it once the sentence is right.
/// </summary>
public static class UnlockPhrase
{
    private static readonly (string French, string English)[] Sentences =
    {
        ("J'ai verrouillé cette règle parce que je me connaissais, et me voilà à supplier mon propre ordinateur de me laisser craquer",
         "I locked this rule because I knew what I was like, and here I am begging my own computer to let me give in"),
        ("J'ai attendu quinze minutes devant un compte à rebours pour aller perdre mon temps, et je trouve ça normal",
         "I sat in front of a countdown for fifteen minutes just to go and waste my time, and I think that's normal"),
        ("Une appli a plus de volonté que moi, et je suis en train de le lui confirmer par écrit",
         "An app has more willpower than I do, and I am now confirming it in writing"),
        ("Mes grandes résolutions ont tenu moins longtemps qu'un yaourt ouvert, et je recopie cette phrase pour le prouver",
         "My big resolutions lasted less time than an open yoghurt, and I'm copying this sentence to prove it"),
        ("Je n'ai aucune urgence, juste une envie de scroller plus forte que ma parole",
         "I have no emergency, just an urge to scroll that is stronger than my word"),
        ("Je dirai demain que je n'ai pas eu le temps, et cette phrase prouvera que c'est un mensonge",
         "Tomorrow I'll say I didn't have the time, and this sentence will prove that it's a lie"),
        ("Des gens traversent des océans à la rame, et moi je capitule devant un écran, sans même quitter ma chaise",
         "Some people row across oceans, and I surrender to a screen while sitting on a chair"),
        ("Je me suis fait une promesse, je la casse pour trois fois rien, et je recommencerai à me croire dès demain",
         "I made myself a promise, I'm breaking it for next to nothing, and by tomorrow I'll believe myself all over again"),
        ("Mon attention est à vendre, le prix est ridicule, et je viens encore de faire une remise",
         "My attention is for sale, the price is ridiculous, and I've just given yet another discount"),
        ("Je tape cette phrase ridicule lettre par lettre, et même ça ne suffit pas à me faire renoncer",
         "I'm typing this ridiculous sentence letter by letter, and even that isn't enough to make me stop")
    };

    /// <summary>The sentence for this code: always the same one, so it does not change when the panel reopens.</summary>
    public static string For(string code, bool english)
    {
        var index = (int)((uint)code.Aggregate(17, (hash, c) => hash * 31 + c) % (uint)Sentences.Length);
        return english ? Sentences[index].English : Sentences[index].French;
    }
    /// <summary>Copied out right: case, spaces, apostrophes and accents typed or not do not count.</summary>
    public static bool Matches(string? typed, string expected) =>
        typed != null && Normalize(typed) == Normalize(expected);

    private static string Normalize(string text)
    {
        var plain = new StringBuilder();
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) plain.Append(char.ToLowerInvariant(c));
        }
        return plain.ToString();
    }
}

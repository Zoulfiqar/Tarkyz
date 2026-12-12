using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Tarkyz.Core.Strict;

/// <summary>
/// The emergency unlock with more effort: instead of the bare code, a sentence to copy out by
/// hand, the code at its end. Saying it in full is often enough to change one's mind.
/// </summary>
public static class UnlockPhrase
{
    private static readonly (string French, string English)[] Sentences =
    {
        ("Je préfère quelques minutes d'écran à la promesse que je me suis faite, et je l'assume",
         "I'd rather have a few minutes of screen than keep the promise I made myself, and I own it"),
        ("Mon moi de demain sera déçu, mais je débloque quand même",
         "Tomorrow's me will be disappointed, but I'm unlocking anyway"),
        ("Je savais que cette envie viendrait, et je la laisse gagner aujourd'hui",
         "I knew this urge would come, and I'm letting it win today"),
        ("Je lâche mon objectif pour un moment, en toute connaissance de cause",
         "I'm dropping my goal for a while, knowing full well what I'm doing"),
        ("Rien ne presse vraiment, mais je choisis de craquer maintenant",
         "Nothing is really urgent, but I choose to give in now")
    };

    /// <summary>The sentence for this code: always the same one, so it does not change when the panel reopens.</summary>
    public static string For(string code, bool english)
    {
        var index = (int)((uint)code.Aggregate(17, (hash, c) => hash * 31 + c) % (uint)Sentences.Length);
        var sentence = english ? Sentences[index].English : Sentences[index].French;
        return english ? $"{sentence}: {code}" : $"{sentence} : {code}";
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

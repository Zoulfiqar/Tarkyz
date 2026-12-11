using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace Tarkyz.Tests;

/// <summary>Every French text of the app must have its English version in Lang.En.cs.</summary>
public class TranslationTests
{
    private static readonly string Ui = Path.Combine(Root(), "src", "Tarkyz.UI");

    // Methods whose text arguments are shown as they are, after Lang.T.
    private static readonly string[] Shown =
    {
        "Lang.T", "ShowError", "ShowStatus", "Show", "Ask", "AskAsync", "Text", "Label", "Choice", "Make",
        "SetDecodeText", "SetTypeText", "Mark", "AddRule"
    };

    [Fact]
    public void EveryTextHasItsEnglishVersion()
    {
        var english = Keys();
        var missing = TextsOfTheWindows().Concat(TextsOfTheCode())
            .Where(text => !english.Contains(text))
            .Distinct()
            .ToList();

        Assert.True(missing.Count == 0, "Sans traduction anglaise :\n" + string.Join("\n", missing));
    }

    [Fact]
    public void EveryEnglishTextIsStillUsed()
    {
        var used = TextsOfTheWindows().Concat(TextsOfTheCode()).ToHashSet();
        var code = string.Concat(UiFiles("*.cs").Select(File.ReadAllText));
        // Some texts are looked up from data (a scene's name, a preset, a day): they appear as a literal anywhere.
        var unused = Keys().Where(k => !used.Contains(k) && !code.Contains("\"" + k + "\"")).ToList();

        Assert.True(unused.Count == 0, "Traductions qui ne servent plus :\n" + string.Join("\n", unused));
    }

    /// <summary>Keys as written in C#, escapes included.</summary>
    private static HashSet<string> Keys()
    {
        var source = File.ReadAllText(Path.Combine(Ui, "Lang.En.cs"));
        return Regex.Matches(source, @"\[""((?:[^""\\]|\\.)*)""\] = ")
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static IEnumerable<string> TextsOfTheWindows()
    {
        foreach (var file in UiFiles("*.xaml"))
        {
            var xaml = File.ReadAllText(file);
            xaml = Regex.Replace(xaml, "<!--.*?-->", string.Empty, RegexOptions.Singleline);
            foreach (Match m in Regex.Matches(xaml, @"(?<![\w.:])(?:Text|Content|ToolTip|Title|AutomationProperties\.Name|fx:AsciiFx\.DecodeText|fx:AsciiFx\.TypeText)=""([^""{][^""]*)"""))
            {
                var text = WebUtility.HtmlDecode(m.Groups[1].Value);
                if (Regex.IsMatch(text, @"\p{L}{2}"))
                    yield return text.Replace(@"\", @"\\").Replace("\"", "\\\"");
            }
        }
    }

    /// <summary>Plain text literals given directly to a method that shows them (not those in Lang.Pick,
    /// which carries its own English, nor names of styles).</summary>
    private static IEnumerable<string> TextsOfTheCode()
    {
        var call = new Regex(@"(?<![\w.])(?:" + string.Join("|", Shown.Select(Regex.Escape)) + @")\(");
        foreach (var file in UiFiles("*.cs").Where(f => !Path.GetFileName(f).StartsWith("Lang", StringComparison.Ordinal)))
        {
            var code = File.ReadAllText(file);
            foreach (Match m in call.Matches(code))
            {
                foreach (var text in Arguments(code, m.Index + m.Length))
                {
                    if (!Regex.IsMatch(text, @"\p{L}{2}") || Regex.IsMatch(text, @"^(Text|Btn)\.\w+$")) continue;
                    if (Regex.IsMatch(text, @"^([A-Z][a-z]+){2,}$")) continue; // a result code, never shown
                    yield return text;
                }
            }
        }
    }

    /// <summary>The string literals at the first level of a call's arguments.</summary>
    private static IEnumerable<string> Arguments(string code, int start)
    {
        var depth = 1;
        for (var i = start; i < code.Length && depth > 0; i++)
        {
            var c = code[i];
            if (c == '(') depth++;
            else if (c == ')') depth--;
            else if (c == '\'' )
            {
                i += code[i + 1] == '\\' ? 3 : 2;
            }
            else if (c == '"')
            {
                var interpolated = i > 0 && (code[i - 1] == '$' || code[i - 1] == '@');
                var text = new StringBuilder();
                for (i++; code[i] != '"'; i++)
                {
                    if (code[i] == '\\') text.Append(code[i++]);
                    text.Append(code[i]);
                }
                if (!interpolated && depth == 1) yield return text.ToString();
            }
        }
    }

    private static IEnumerable<string> UiFiles(string pattern) =>
        Directory.EnumerateFiles(Ui, pattern, SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Tarkyz.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Tarkyz.sln introuvable");
    }
}
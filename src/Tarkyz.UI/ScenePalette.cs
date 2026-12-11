using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using Tarkyz.UI.Controls;

namespace Tarkyz.UI;

/// <summary>
/// Colours that follow the scene. The grass uses Clairiere.xaml / SousBois.xaml as they
/// are; the other scenes replace their greens (and the matching neutrals) with their own
/// hue. Sun and Berry stay the same everywhere: warning colours must not change meaning.
/// </summary>
internal static class ScenePalette
{
    private sealed record Colors(
        string Name, string Paper, string Raised, string Ink, string InkMuted, string Line,
        string Accent, string AccentTint, string Deep, string Sidebar, string OnDeepMuted, string Field, string FieldTip);

    private static readonly Dictionary<(SceneKind, bool Dark), Colors> All = new()
    {
        [(SceneKind.Water, false)] = new("lagon", "EAF3F3", "F5FBFA", "12292F", "4A6268", "BCD0D2",
            "17697A", "D2E9EA", "0E3A47", "0E3A47", "B4CDD2", "4C8E99", "8CD3D6"),
        [(SceneKind.Water, true)] = new("abysses", "0B1519", "102026", "DDEBEA", "94ABB0", "26393F",
            "5FC0C4", "14343A", "17505C", "0E323B", "B3CCD0", "4F99A2", "9BE0DE"),
        [(SceneKind.Clouds, false)] = new("plein ciel", "EDF2F7", "F8FBFE", "1B2733", "526070", "C3D0DC",
            "2B639A", "D9E7F4", "1F4466", "1F4466", "BACBDB", "5F8DB8", "A5CDEE"),
        [(SceneKind.Clouds, true)] = new("clair de lune", "10141C", "181D28", "E1E6EE", "9CA6B6", "2E3644",
            "8FB4DE", "202E42", "2E4A6B", "1C2E45", "BAC6D6", "6688B0", "B3D0F0"),
        [(SceneKind.Stars, false)] = new("crépuscule", "F3EDF3", "FBF7FB", "2A2036", "625670", "D2C6D6",
            "6B4A94", "E6DBF0", "3A2A5C", "3A2A5C", "C8BCD8", "8468AE", "CDB4EC"),
        [(SceneKind.Stars, true)] = new("nuit étoilée", "0E0D18", "171626", "E8E4F0", "A39DB8", "302D45",
            "B39DE6", "2A2444", "463A78", "241D45", "C3BBD8", "7E6BB8", "CFBFF5")
    };

    public static string NameOf(SceneKind scene, bool dark) =>
        All.TryGetValue((scene, dark), out var colors) ? colors.Name : dark ? "sous-bois" : "clairière";

    public static void ApplyTo(ResourceDictionary theme, SceneKind scene, bool dark)
    {
        if (!All.TryGetValue((scene, dark), out var c)) return;

        void Set(string key, string rgb, string alpha = "FF")
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + alpha + rgb));
            brush.Freeze();
            theme[key] = brush;
        }

        Set("Paper", c.Paper);
        Set("PaperRaised", c.Raised);
        Set("Ink", c.Ink);
        Set("InkMuted", c.InkMuted);
        Set("Line", c.Line);
        Set("Moss", c.Accent);
        Set("MossTint", c.AccentTint);
        Set("Forest", c.Deep);
        Set("GlassTint", c.Raised, dark ? "A8" : "BC");
        Set("GlassTintStrong", c.Raised, dark ? "DC" : "E2");
        Set("GlassForest", c.Sidebar, dark ? "C8" : "D0");
        Set("Scrim", dark ? c.Paper : c.Ink, dark ? "8A" : "55");
        Set("OnForestMuted", c.OnDeepMuted);
        Set("FieldOnForest", c.Field);
        Set("FieldTipOnForest", c.FieldTip);
    }
}

using System;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using Tarkyz.UI.Controls;

namespace Tarkyz.UI;

/// <summary>
/// Switches between the two themes of the Tarkyz visual identity: « Clairière » (light)
/// and « Sous-bois » (dark). The first launch follows the Windows app theme; after that
/// the user's choice is remembered in %LocalAppData%\Tarkyz\ui-theme.txt (a per-user UI
/// preference, unrelated to the rules the service stores in ProgramData).
/// </summary>
public static class ThemeManager
{
    public const string Light = "Clairiere";
    public const string Dark = "SousBois";

    private static readonly string PreferencePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tarkyz", "ui-theme.txt");

    private static readonly string ScenePath = Path.Combine(
        Path.GetDirectoryName(PreferencePath)!, "ui-scene.txt");

    /// <summary>The background landscape; it also sets the accent colours.</summary>
    public static SceneKind Scene { get; private set; } = ReadScene();

    /// <summary>What the theme button shows: « clairière », « lagon », « nuit étoilée »…</summary>
    public static string DisplayName => ScenePalette.NameOf(Scene, IsDark);

    public static string Current { get; private set; } = Light;

    public static bool IsDark => Current == Dark;

    public static event Action? ThemeChanged;

    public static void ApplySavedOrSystemTheme()
    {
        Apply(ReadPreference() ?? (WindowsPrefersDark() ? Dark : Light), save: false);
    }

    public static void Toggle() => Apply(IsDark ? Light : Dark, save: true);

    public static void SetScene(SceneKind scene)
    {
        Scene = scene;
        Save(ScenePath, scene.ToString());
        Apply(Current, save: false);
    }

    public static void Apply(string theme, bool save)
    {
        var dictionary = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/Tarkyz;component/Themes/{theme}.xaml", UriKind.Absolute)
        };

        ScenePalette.ApplyTo(dictionary, Scene, dark: theme == Dark);

        var merged = Application.Current.Resources.MergedDictionaries;
        if (merged.Count > 0) merged[0] = dictionary;
        else merged.Insert(0, dictionary);

        Current = theme;
        if (save) Save(PreferencePath, theme);
        ThemeChanged?.Invoke();
    }

    internal static string? ReadPreference()
    {
        try
        {
            if (!File.Exists(PreferencePath)) return null;
            var value = File.ReadAllText(PreferencePath).Trim();
            return value is Light or Dark ? value : null;
        }
        catch
        {
            return null;
        }
    }

    internal static SceneKind ReadScene()
    {
        try
        {
            return File.Exists(ScenePath)
                   && Enum.TryParse<SceneKind>(File.ReadAllText(ScenePath).Trim(), out var scene)
                   && Enum.IsDefined(scene)
                ? scene
                : SceneKind.Grass;
        }
        catch
        {
            return SceneKind.Grass;
        }
    }

    private static void Save(string path, string value)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, value);
        }
        catch
        {
            // A lost preference only means the next launch starts with the default look.
        }
    }

    private static bool WindowsPrefersDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
        }
        catch
        {
            return false;
        }
    }
}

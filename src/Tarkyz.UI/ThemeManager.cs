using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;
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

    /// <summary>Written instead of a scene: the scene follows the time of day.</summary>
    private const string FollowClock = "Auto";

    /// <summary>The background landscape; it also sets the accent colours.</summary>
    public static SceneKind Scene { get; private set; } = ReadScene();

    /// <summary>Clouds in the morning, the meadow by day, water in the evening, stars at night.</summary>
    public static bool SceneFollowsClock { get; private set; } = ReadSceneText() == FollowClock;

    private static DispatcherTimer? _clock;

    public static SceneKind SceneAt(DateTime time) => time.Hour switch
    {
        >= 6 and < 11 => SceneKind.Clouds,
        >= 11 and < 17 => SceneKind.Grass,
        >= 17 and < 21 => SceneKind.Water,
        _ => SceneKind.Stars
    };

    /// <summary>What the theme button shows: « clairière », « lagon », « nuit étoilée »…</summary>
    public static string DisplayName => Lang.T(ScenePalette.NameOf(Scene, IsDark));

    public static string Current { get; private set; } = Light;

    public static bool IsDark => Current == Dark;

    public static event Action? ThemeChanged;

    public static void ApplySavedOrSystemTheme()
    {
        Apply(ReadPreference() ?? (WindowsPrefersDark() ? Dark : Light), save: false);
        _clock ??= StartClock();
    }

    /// <summary>Checked every minute, so the scene changes on the hour without a restart.</summary>
    private static DispatcherTimer StartClock()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        timer.Tick += (_, _) =>
        {
            if (!SceneFollowsClock || SceneAt(DateTime.Now) == Scene) return;
            Scene = SceneAt(DateTime.Now);
            Apply(Current, save: false);
        };
        timer.Start();
        return timer;
    }

    public static void Toggle() => Apply(IsDark ? Light : Dark, save: true);

    /// <summary>Null: the scene follows the time of day.</summary>
    public static void SetScene(SceneKind? scene)
    {
        SceneFollowsClock = scene == null;
        Scene = scene ?? SceneAt(DateTime.Now);
        Save(ScenePath, scene?.ToString() ?? FollowClock);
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
            var value = SharedFile.ReadAllText(PreferencePath).Trim();
            return value is Light or Dark ? value : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>The scene to show now, the time of day included.</summary>
    internal static SceneKind ReadScene()
    {
        var text = ReadSceneText();
        if (text == FollowClock) return SceneAt(DateTime.Now);
        return Enum.TryParse<SceneKind>(text, out var scene) && Enum.IsDefined(scene) && !int.TryParse(text, out _)
            ? scene
            : SceneKind.Grass;
    }

    private static string? ReadSceneText()
    {
        try
        {
            return File.Exists(ScenePath) ? SharedFile.ReadAllText(ScenePath).Trim() : null;
        }
        catch
        {
            return null;
        }
    }

    private static void Save(string path, string value)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            SharedFile.WriteAllText(path, value);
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

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;

namespace Tarkyz.UI;

/// <summary>
/// French or English. The text is written in French everywhere; in English, each sentence is
/// looked up in <see cref="En"/> (Lang.En.cs). The language follows Windows, unless chosen in the app.
/// </summary>
public static partial class Lang
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tarkyz", "ui-language.txt");

    public static bool English { get; private set; } = Load();

    public static CultureInfo Culture => CultureInfo.GetCultureInfo(English ? "en-GB" : "fr-FR");

    /// <summary>The sentence in the user's language (unchanged when it has no translation).</summary>
    public static string T(string french) =>
        English && french != null && En.TryGetValue(french, out var english) ? english : french!;

    /// <summary>For sentences built from numbers and names: both versions are written in place.</summary>
    public static string Pick(string french, string english) => English ? english : french;

    private static bool Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var saved = File.ReadAllText(FilePath).Trim();
                if (saved is "fr" or "en") return saved == "en";
            }
        }
        catch
        {
            // Unreadable: Windows decides.
        }
        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "fr";
    }

    /// <summary>Remembered for the next start: everything is written again in the other language.</summary>
    public static void Choose(bool english)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, english ? "en" : "fr");
        }
        catch
        {
            // Not saved: the app stays as it is.
        }
    }

    /// <summary>The texts written in the windows' XAML are translated as each element appears.</summary>
    public static void TranslateWindows()
    {
        Application.Current.Resources["SwitchOff"] = T("[ non ]");
        Application.Current.Resources["SwitchOn"] = T("[ oui ]");
        if (!English) return;
        EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.LoadedEvent,
            new RoutedEventHandler((sender, _) => Translate((FrameworkElement)sender)));
    }

    private static void Translate(FrameworkElement element)
    {
        switch (element)
        {
            case TextBlock block: Translate(block, TextBlock.TextProperty); break;
            case ContentControl control when control.Content is string: Translate(control, ContentControl.ContentProperty); break;
        }
        if (element.ToolTip is string) Translate(element, FrameworkElement.ToolTipProperty);
        if (element is Window window && window.Title.Length > 0) Translate(window, Window.TitleProperty);
        Translate(element, AutomationProperties.NameProperty);
    }

    /// <summary>Only text written as it is: never a name, a number or anything else that comes from data,
    /// and never a template's text that its triggers change (those use SwitchOff and SwitchOn).</summary>
    private static void Translate(DependencyObject element, DependencyProperty property)
    {
        if (element.GetValue(property) is not string text || text.Length == 0) return;
        if (BindingOperations.GetBindingExpressionBase(element, property) != null) return;
        var source = DependencyPropertyHelper.GetValueSource(element, property).BaseValueSource;
        if (source is not (BaseValueSource.Local or BaseValueSource.ParentTemplate)) return;
        if (En.TryGetValue(text, out var english)) element.SetValue(property, english);
    }
}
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

    /// <summary>The texts of the switches, which their template changes on its own.</summary>
    public static void TranslateWindows()
    {
        Application.Current.Resources["SwitchOff"] = T("[ non ]");
        Application.Current.Resources["SwitchOn"] = T("[ oui ]");
    }

    /// <summary>
    /// Translates the texts written in a window's XAML: every view calls it right after InitializeComponent.
    /// (WPF only tells an element it appears when that element listens, so a global hook misses most of them.)
    /// </summary>
    public static void Translate(DependencyObject root)
    {
        if (English) Walk(root, new HashSet<DependencyObject>());
    }

    /// <summary>For the inside of a DataTemplate, created later, each time an item appears:
    /// Lang.Translated="True" on the template's first element.</summary>
    public static readonly DependencyProperty TranslatedProperty = DependencyProperty.RegisterAttached(
        "Translated", typeof(bool), typeof(Lang), new PropertyMetadata(false, OnTranslatedChanged));

    public static bool GetTranslated(DependencyObject d) => (bool)d.GetValue(TranslatedProperty);
    public static void SetTranslated(DependencyObject d, bool value) => d.SetValue(TranslatedProperty, value);

    private static void OnTranslatedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element || e.NewValue is not true || !English) return;
        Translate(element);
        element.Loaded += (_, _) => Translate(element);
    }

    private static void Walk(DependencyObject node, HashSet<DependencyObject> seen)
    {
        if (!seen.Add(node)) return;
        if (node is FrameworkElement element) TranslateOne(element);
        foreach (var child in LogicalTreeHelper.GetChildren(node))
            if (child is DependencyObject d) Walk(d, seen);
        if (node is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D)
        {
            var count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(node);
            for (var i = 0; i < count; i++) Walk(System.Windows.Media.VisualTreeHelper.GetChild(node, i), seen);
        }
    }

    private static void TranslateOne(FrameworkElement element)
    {
        switch (element)
        {
            case TextBlock block: Translate(block, TextBlock.TextProperty); break;
            case ContentControl control when control.Content is string: Translate(control, ContentControl.ContentProperty); break;
        }
        if (element.ToolTip is string) Translate(element, FrameworkElement.ToolTipProperty);
        if (element is Window window && window.Title.Length > 0) Translate(window, Window.TitleProperty);
        Translate(element, AutomationProperties.NameProperty);
        // Titles that "decode" or type themselves: the effect starts again, in English.
        Translate(element, Controls.AsciiFx.DecodeTextProperty);
        Translate(element, Controls.AsciiFx.TypeTextProperty);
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
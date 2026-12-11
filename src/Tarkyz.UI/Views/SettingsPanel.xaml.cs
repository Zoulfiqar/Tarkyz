using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Tarkyz.Core.Updates;

namespace Tarkyz.UI.Views;

/// <summary>« paramètres »: the profile, the language and the updates, out of the way of the rules.</summary>
public partial class SettingsPanel : UserControl
{
    public event Action? Finished;
    public event Action? ProfileRequested;
    public event Action? UpdateRequested;

    public SettingsPanel()
    {
        InitializeComponent();
        Lang.Translate(this);

        // The language in use is the highlighted one; the other switches.
        (Lang.English ? EnglishButton : FrenchButton).SetResourceReference(StyleProperty, "Btn.Primary");

        var installed = Release.Name(Updates.Installed);
        if (Updates.Available is { } version)
        {
            var name = Release.Name(version);
            VersionText.Text = Lang.Pick($"Tu as la version {installed}. La {name} est disponible.", $"You have version {installed}. Version {name} is available.");
            UpdateButton.Content = Lang.Pick($"> installer la {name}", $"> install {name}");
            UpdateButton.SetResourceReference(StyleProperty, "Btn.Primary");
        }
        else
        {
            VersionText.Text = Lang.Pick($"Tu as la version {installed}.", $"You have version {installed}.");
            UpdateButton.Content = Lang.T("> chercher une mise à jour");
        }

        Loaded += (_, _) => CloseButton.Focus(); // so that Escape closes the panel
    }

    private void OnProfileClick(object sender, RoutedEventArgs e) => ProfileRequested?.Invoke();

    private void OnUpdateClick(object sender, RoutedEventArgs e) => UpdateRequested?.Invoke();

    private void OnFrenchClick(object sender, RoutedEventArgs e)
    {
        if (Lang.English) ((App)Application.Current).SwitchLanguage();
    }

    private void OnEnglishClick(object sender, RoutedEventArgs e)
    {
        if (!Lang.English) ((App)Application.Current).SwitchLanguage();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Finished?.Invoke();

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Finished?.Invoke();
    }
}
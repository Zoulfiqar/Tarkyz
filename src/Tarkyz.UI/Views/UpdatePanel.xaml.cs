using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Tarkyz.Core.Updates;

namespace Tarkyz.UI.Views;

/// <summary>« mise à jour »: looks for a new version as soon as it opens, and installs it.</summary>
public partial class UpdatePanel : UserControl
{
    public event Action? Finished;

    public UpdatePanel()
    {
        InitializeComponent();
        Lang.Translate(this);
        InstalledText.Text = Lang.Pick($"version {Release.Name(Updates.Installed)} installée", $"version {Release.Name(Updates.Installed)} installed");
        AutoBox.IsChecked = Updates.Auto;
        Loaded += async (_, _) =>
        {
            CloseButton.Focus(); // so that Escape closes the panel
            await CheckAsync();
        };
    }

    private async Task CheckAsync()
    {
        CheckButton.IsEnabled = false;
        Show("Je regarde…", string.Empty);
        var reached = await Updates.CheckAsync();
        CheckButton.IsEnabled = true;

        if (!reached)
        {
            Show("Impossible de vérifier", "GitHub ne répond pas. Vérifie ta connexion, puis réessaie.");
        }
        else if (Updates.Available is { } version)
        {
            Show(Lang.Pick($"Tarkyz {Release.Name(version)} est là", $"Tarkyz {Release.Name(version)} is here"),
                Updates.CanInstall
                    ? "Tes règles et ton temps d'écran sont gardés. Windows te demandera ton accord, puis Tarkyz se ferme et se rouvre tout seul."
                    : "Télécharge-la depuis la page de la version.");
            InstallButton.Visibility = Updates.CanInstall ? Visibility.Visible : Visibility.Collapsed;
            PageButton.Visibility = Visibility.Visible;
        }
        else
        {
            Show("Tu as la dernière version", "Rien à faire, tout est à jour.");
        }
    }

    private void Show(string title, string text)
    {
        StatusTitle.Text = Lang.T(title);
        StatusText.Text = Lang.T(text);
        InstallButton.Visibility = PageButton.Visibility = Visibility.Collapsed;
    }

    private async void OnCheckClick(object sender, RoutedEventArgs e) => await CheckAsync();

    private void OnInstallClick(object sender, RoutedEventArgs e)
    {
        StatusText.Text = Lang.T(Updates.Install()
            ? "Une fenêtre s'est ouverte et s'occupe de tout. Tarkyz se rouvrira à la fin."
            : "La mise à jour a été annulée. Rien n'a changé.");
    }

    private void OnPageClick(object sender, RoutedEventArgs e)
    {
        if (Updates.Available is { } version) Updates.OpenPage(version);
    }

    private void OnAutoClick(object sender, RoutedEventArgs e) => Updates.Auto = AutoBox.IsChecked == true;

    private void OnCloseClick(object sender, RoutedEventArgs e) => Finished?.Invoke();

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Finished?.Invoke();
    }
}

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

        ShowUnlock();
        ShowWidget();
        ShowSounds();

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

    private void OnWidgetOnClick(object sender, RoutedEventArgs e) => SetWidget(true);

    private void OnWidgetOffClick(object sender, RoutedEventArgs e) => SetWidget(false);

    private void SetWidget(bool on)
    {
        var profile = Profile.Current.Copy();
        profile.ClockWidget = on;
        Profile.Save(profile);
        ShowWidget();
    }

    private void ShowWidget()
    {
        var (chosen, other) = Profile.Current.ClockWidget ? (WidgetOnButton, WidgetOffButton) : (WidgetOffButton, WidgetOnButton);
        chosen.SetResourceReference(StyleProperty, "Btn.Primary");
        other.ClearValue(StyleProperty);
    }

    private void OnAmbienceClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag } || !Enum.TryParse<AmbienceMode>(tag, out var mode)) return;
        var profile = Profile.Current.Copy();
        profile.Ambience = mode;
        Profile.Save(profile);
        ShowSounds();
    }

    private void OnVolumeClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag } || !int.TryParse(tag, out var volume)) return;
        var profile = Profile.Current.Copy();
        profile.SoundVolume = volume;
        Profile.Save(profile);
        ShowSounds();
        Sounds.Ring(Tarkyz.Core.Sound.Chime.FocusDone); // to hear the new volume
    }

    /// <summary>The choices in use are highlighted.</summary>
    private void ShowSounds()
    {
        var mode = Profile.Current.Ambience;
        Highlight(AmbienceNeverButton, mode == AmbienceMode.Never);
        Highlight(AmbienceFocusButton, mode == AmbienceMode.Focus);
        Highlight(AmbienceScreenButton, mode == AmbienceMode.OnScreen);
        var volume = Profile.Current.SoundVolume;
        Highlight(VolumeLowButton, volume < 38);
        Highlight(VolumeMidButton, volume is >= 38 and < 65);
        Highlight(VolumeHighButton, volume >= 65);
    }

    private static void Highlight(Button button, bool chosen)
    {
        if (chosen) button.SetResourceReference(StyleProperty, "Btn.Primary");
        else button.ClearValue(StyleProperty);
    }

    private void OnCodeClick(object sender, RoutedEventArgs e) => SetUnlockPhrase(false);

    private void OnPhraseClick(object sender, RoutedEventArgs e) => SetUnlockPhrase(true);

    private void SetUnlockPhrase(bool phrase)
    {
        var profile = Profile.Current.Copy();
        profile.UnlockPhrase = phrase;
        Profile.Save(profile);
        ShowUnlock();
    }

    /// <summary>The choice in use is highlighted.</summary>
    private void ShowUnlock()
    {
        var phrase = Profile.Current.UnlockPhrase;
        var (chosen, other) = phrase ? (PhraseButton, CodeButton) : (CodeButton, PhraseButton);
        chosen.SetResourceReference(StyleProperty, "Btn.Primary");
        other.ClearValue(StyleProperty);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Finished?.Invoke();

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Finished?.Invoke();
    }
}
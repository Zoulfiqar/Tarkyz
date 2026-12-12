using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Tarkyz.Core.Ipc;
using Tarkyz.Core.Models;
using Tarkyz.Core.Strict;
using Tarkyz.UI.Controls;

namespace Tarkyz.UI.Views;

/// <summary>
/// The emergency flow, in three visible steps: request → wait (the meadow slowly lights up
/// in sun while the countdown runs) → type the revealed code back.
/// </summary>
public partial class EmergencyPanel : UserControl
{
    private readonly BlockRule _rule;
    private readonly DispatcherTimer _countdownTimer;
    private EmergencyUnlock? _pending;
    private bool _codeShown;
    private readonly bool _phrase = Profile.Current.UnlockPhrase;

    /// <summary>The panel should go away.</summary>
    public event Action? Finished;

    public EmergencyPanel(BlockRule rule)
    {
        InitializeComponent();
        Lang.Translate(this);
        _rule = rule;

        AsciiFx.SetDecodeText(HeaderText, Lang.Pick($"> débloquer « {rule.Name} » ?", $"> unlock “{rule.Name}”?"));
        RuleNameText.Text = Lang.T("Cette règle est en Mode Strict et active. Un seul déblocage est possible par 24 h : l'attente est là pour te laisser le temps d'y repenser.");
        SetStep(1);
        if (_phrase)
        {
            // Copied out by hand: pasting would take the effort away.
            DataObject.AddPastingHandler(CodeBox, (_, args) => args.CancelCommand());
            CodeBox.ContextMenu = null;
        }

        _countdownTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _countdownTimer.Tick += (_, _) => UpdateCountdown();
        Unloaded += (_, _) => _countdownTimer.Stop();

        Loaded += async (_, _) =>
        {
            Focus(); // so that Escape closes the panel
            await RefreshPendingAsync();
        };
    }

    private async Task RefreshPendingAsync()
    {
        var response = await App.ServiceClient.SendAsync(new IpcMessage
        {
            Command = IpcCommand.GetPendingEmergencyUnlock,
            RuleId = _rule.Id
        });

        if (!response.Success)
        {
            ShowStatus("Le service Tarkyz ne répond pas.");
            return;
        }

        _pending = response.EmergencyUnlock;
        if (_pending != null) StartWaiting();
    }

    private async void OnRequestClick(object sender, RoutedEventArgs e)
    {
        var response = await App.ServiceClient.SendAsync(new IpcMessage
        {
            Command = IpcCommand.RequestEmergencyUnlock,
            RuleId = _rule.Id
        });

        if (response is not { Success: true, EmergencyUnlock: not null })
        {
            ShowStatus(response?.ResultCode switch
            {
                "NotLocked" => "Cette règle n'est pas verrouillée en ce moment : tu peux la modifier directement.",
                "ServiceUnavailable" => "Le service Tarkyz ne répond pas.",
                "DailyLimitReached" => "Tu as déjà utilisé ton déblocage d'urgence ces dernières 24 h.",
                null => "Le service Tarkyz ne répond pas.",
                _ => "Impossible de lancer le déblocage d'urgence."
            });
            return;
        }

        _pending = response.EmergencyUnlock;
        StartWaiting();
    }

    private void StartWaiting()
    {
        RequestButton.Visibility = Visibility.Collapsed;
        SetStep(2);
        ShowStatus("Demande enregistrée. Tu peux fermer ce panneau : l'attente continue.");
        _countdownTimer.Start();
        UpdateCountdown();
    }

    private void UpdateCountdown()
    {
        if (_pending == null) return;

        var total = _pending.CodeAvailableUtc - _pending.RequestedUtc;
        var remaining = _pending.CodeAvailableUtc - DateTime.UtcNow;
        var progress = total.TotalSeconds <= 0 ? 1 : 1 - remaining.TotalSeconds / total.TotalSeconds;

        WaitField.Glow = Math.Clamp(progress, 0, 1);
        ProgressText.Text = AsciiFx.ProgressBar(progress, 20);

        if (remaining > TimeSpan.Zero)
        {
            CountdownText.Text = remaining.ToString(@"mm\:ss");
            return;
        }

        CountdownText.Text = "00:00";
        if (_codeShown) return;
        if (string.IsNullOrEmpty(_pending.Code))
        {
            _ = FetchCodeAsync(); // shown at the next second, once the service has given it
            return;
        }
        _countdownTimer.Stop();
        _codeShown = true;

        SetStep(3);
        WaitField.Particles = AsciiParticles.Fireflies;
        ShowStatus("L'attente est terminée.");
        if (_phrase)
        {
            CodeLabel.Text = Lang.T("ta phrase");
            CodeHint.Text = Lang.T("Recopie-la à la main, en entier, pour confirmer que tu veux vraiment débloquer cette règle.");
            RevealedCodeText.FontSize = 17;
            RevealedCodeText.Text = Phrase;
        }
        else AsciiFx.SetDecodeText(RevealedCodeText, _pending.Code);
        CodeEntryPanel.Visibility = Visibility.Visible;
        CodeBox.Focus();
    }

    private bool _fetching;

    private async Task FetchCodeAsync()
    {
        if (_fetching) return;
        _fetching = true;
        var response = await App.ServiceClient.SendAsync(new IpcMessage
        {
            Command = IpcCommand.GetPendingEmergencyUnlock,
            RuleId = _rule.Id
        });
        _fetching = false;

        if (response.EmergencyUnlock != null)
        {
            _pending = response.EmergencyUnlock;
        }
        else if (response.Success)
        {
            _countdownTimer.Stop();
            ShowStatus("Le code n'est plus valable. Ferme ce panneau et refais une demande.");
        }
    }

    private string Phrase => UnlockPhrase.For(_pending?.Code ?? string.Empty, Lang.English);

    private async void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        var typed = CodeBox.Text.Trim();
        if (_phrase)
        {
            if (!UnlockPhrase.Matches(typed, Phrase))
            {
                ShowStatus("Ce n'est pas tout à fait la phrase. Recopie-la en entier.");
                return;
            }
            typed = _pending?.Code ?? string.Empty;
        }

        var response = await App.ServiceClient.SendAsync(new IpcMessage
        {
            Command = IpcCommand.ConfirmEmergencyUnlock,
            RuleId = _rule.Id,
            Code = typed
        });

        if (response is { Success: true })
        {
            DaysHeld.RecordUnlock();
            Finished?.Invoke();
            return;
        }

        ShowStatus(response?.ResultCode switch
        {
            "WrongCode" => "Ce n'est pas le bon code. Retape-le exactement.",
            "NotReady" => "L'attente n'est pas encore terminée.",
            "AlreadyConsumed" => "Ce déblocage a déjà été utilisé.",
            "NoPendingRequest" => "Le code n'est plus valable : il ne sert que pendant une heure. Refais une demande.",
            null => "Le service Tarkyz ne répond pas.",
            _ => "Impossible de confirmer le déblocage."
        });
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Finished?.Invoke();

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Finished?.Invoke();
    }

    /// <summary>[x] done, [>] current, [ ] to come.</summary>
    private void SetStep(int current)
    {
        Mark(Step1, Lang.T("1. demander le déblocage"), 1, current);
        Mark(Step2, Lang.T("2. attendre"), 2, current);
        Mark(Step3, Lang.T(_phrase ? "3. recopier la phrase" : "3. retaper le code"), 3, current);
    }

    private static void Mark(TextBlock step, string label, int index, int current)
    {
        step.Text = (index < current ? "[x] " : index == current ? "[>] " : "[ ] ") + label;
        step.SetResourceReference(TextBlock.ForegroundProperty,
            index < current ? "Moss" : index == current ? "Ink" : "InkMuted");
    }

    private void ShowStatus(string message) => AsciiFx.SetTypeText(StatusText, message);
}

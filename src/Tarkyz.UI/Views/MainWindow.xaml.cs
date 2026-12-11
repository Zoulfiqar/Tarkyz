using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Tarkyz.Core.Ipc;
using Tarkyz.Core.Models;
using Tarkyz.UI.Controls;
using Tarkyz.UI.ViewModels;

namespace Tarkyz.UI.Views;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<RuleCardViewModel> _rules = new();
    private readonly DispatcherTimer _refreshTimer;
    private bool? _serviceReachable;
    private string? _lastSubtitle;
    private ClosingWarningWindow? _closingWarning;
    private string[] _warnedApps = Array.Empty<string>();
    private readonly System.Collections.Generic.HashSet<string> _dismissedApps = new(StringComparer.OrdinalIgnoreCase);

    public MainWindow()
    {
        InitializeComponent();
        RulesList.ItemsSource = _rules;
        UpdateThemeLabel();
        UpdateSceneLabel();
        Pomodoro.FindRule = id => _rules.FirstOrDefault(vm => vm.Rule.Id == id)?.Rule;
        Pomodoro.RulesTouched += async () => await LoadRulesAsync();
        Sidebar.SetRules(_rules);
        Sidebar.PomodoroStartRequested += StartPomodoro;
        Sidebar.PomodoroOptionsRequested += OpenPomodoroOptions;
        StateChanged += (_, _) => OnWindowStateChanged();
        GlassBackdrop.Attach(Scene);
        PreviewMouseMove += (_, e) => Meadow.Nudge(e.GetPosition(Meadow));
        ThemeManager.ThemeChanged += UpdateMeadow;
        UpdateMeadow();
        _ = AppCatalog.ScanAsync(); // warm up the app suggestions

        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _refreshTimer.Tick += async (_, _) => await LoadRulesAsync();
        _refreshTimer.Start();

        Profile.Changed += UpdateGreeting;
        UpdateGreeting();

        Loaded += async (_, _) =>
        {
            await LoadRulesAsync();
            if (Profile.IsFirstLaunch) OpenWelcome();
        };

        // Closing the window just hides it to the tray; "Quitter" in the tray menu exits.
        Closing += (_, e) =>
        {
            if (App.IsExiting) return;
            e.Cancel = true;
            Hide();
        };
    }

    private async Task LoadRulesAsync()
    {
        var response = await App.ServiceClient.SendAsync(new IpcMessage { Command = IpcCommand.GetRules });

        if (response == null || !response.Success)
        {
            SetServiceReachable(false);
            UpdateClosingWarning(new()); // nothing will be closed while the service is down
            return;
        }

        SetServiceReachable(true);
        MergeRules(response.Rules ?? Enumerable.Empty<BlockRule>().ToList());
        UpdateClosingWarning(response.Closing ?? new());
    }

    /// <summary>Shows, updates or hides the countdown before open apps get closed.</summary>
    private void UpdateClosingWarning(System.Collections.Generic.List<AppClosing> closing)
    {
        // Once an app is closed (or unblocked), a later warning about it must show again.
        _dismissedApps.IntersectWith(closing.Select(c => c.Exe));

        var toShow = closing.Where(c => !_dismissedApps.Contains(c.Exe)).ToList();
        if (toShow.Count == 0)
        {
            _closingWarning?.Hide();
            return;
        }

        if (_closingWarning == null)
        {
            _closingWarning = new ClosingWarningWindow();
            _closingWarning.Dismissed += () =>
            {
                foreach (var exe in _warnedApps) _dismissedApps.Add(exe);
                _closingWarning?.Hide();
            };
            _closingWarning.Closed += (_, _) => _closingWarning = null;
        }

        _warnedApps = toShow.Select(c => c.Exe).ToArray();
        _closingWarning.SetApps(toShow);
        _closingWarning.Show();
    }

    /// <summary>
    /// Updates the cards in place rather than rebuilding the list every 5 s, so the ASCII
    /// animations on each card keep running instead of restarting at every refresh.
    /// </summary>
    private void MergeRules(System.Collections.Generic.List<BlockRule> rules)
    {
        var byId = rules.ToDictionary(r => r.Id);

        for (var i = _rules.Count - 1; i >= 0; i--)
        {
            if (!byId.ContainsKey(_rules[i].Rule.Id)) _rules.RemoveAt(i);
        }

        for (var i = 0; i < rules.Count; i++)
        {
            var existing = _rules.FirstOrDefault(vm => vm.Rule.Id == rules[i].Id);
            if (existing == null)
            {
                _rules.Insert(Math.Min(i, _rules.Count), new RuleCardViewModel(rules[i]));
            }
            else
            {
                existing.Update(rules[i]);
                var from = _rules.IndexOf(existing);
                if (from != i && i < _rules.Count) _rules.Move(from, i);
            }
        }

        var active = _rules.Count(vm => vm.IsActiveNow);
        var subtitle = _rules.Count == 0
            ? "aucune règle pour l'instant"
            : active switch
            {
                0 => $"{_rules.Count} règle{(_rules.Count > 1 ? "s" : "")}, aucune active en ce moment",
                1 => "1 active en ce moment",
                _ => $"{active} actives en ce moment"
            };
        if (subtitle != _lastSubtitle)
        {
            _lastSubtitle = subtitle;
            AsciiFx.SetTypeText(SubtitleText, subtitle);
        }

        EmptyState.Visibility = _rules.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        WatchLimits();
        Sidebar.SetRules(_rules);
        UpdateGreeting(); // « bonjour » becomes « bonsoir » on its own

        // During a focus session the meadow calms down: the calm is visible.
        Meadow.Calm = _rules.Any(vm => vm.InFocusSession) ? 0.85 : 0;
    }

    private readonly System.Collections.Generic.HashSet<string> _limitNotices = new();

    /// <summary>Tells the counter which apps to follow, and warns five minutes before a limit.</summary>
    private void WatchLimits()
    {
        var limited = _rules.Where(vm => vm.Rule is { Enabled: true, DailyLimitMinutes: not null }).ToList();
        ScreenTime.LimitedExes = limited.SelectMany(vm => vm.Rule.BlockedApps)
            .Select(a => System.IO.Path.GetFileName(a))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var vm in limited)
        {
            var left = vm.Rule.DailyLimitMinutes!.Value - vm.Rule.UsedToday().TotalMinutes;
            if (vm.Rule.DailyLimitMinutes <= 5 || left is <= 0 or > 5 || vm.IsActiveNow) continue;
            if (_limitNotices.Add(vm.Rule.Id + BlockRule.TodayKey()))
                App.Notify(vm.Name, "Plus que 5 minutes aujourd'hui. Commence à finir ce que tu fais.");
        }
    }

    private void SetServiceReachable(bool reachable)
    {
        if (_serviceReachable == reachable) return;
        _serviceReachable = reachable;

        if (reachable)
        {
            ServiceBanner.Visibility = Visibility.Collapsed;
            ServiceGlyph.Text = "(●) service actif";
            ServiceGlyph.SetResourceReference(TextBlock.ForegroundProperty, "FieldTipOnForest");
        }
        else
        {
            ServiceBanner.Visibility = Visibility.Visible;
            AsciiFx.SetTypeText(ServiceStatusText,
                "Le service Tarkyz ne répond pas. Les blocages ne s'appliquent pas tant qu'il est arrêté. " +
                "Vérifie que TarkyzService est démarré.");
            ServiceGlyph.Text = "(×) service injoignable";
            ServiceGlyph.SetResourceReference(TextBlock.ForegroundProperty, "Sun");
            EmptyState.Visibility = Visibility.Collapsed;
        }
    }

    private void OnAddRuleClick(object sender, RoutedEventArgs e) => OpenEditor(null);

    /// <summary>The rule editor slides in over the list, inside this same window.</summary>
    private void OpenEditor(BlockRule? rule)
    {
        if (EditorHost.Content != null) return;

        var editor = new RuleEditor(rule);
        editor.Finished += async saved =>
        {
            HidePanel();
            if (saved) await LoadRulesAsync();
        };
        ShowPanel(editor);
    }

    private void HidePanel()
    {
        EditorLayer.Visibility = Visibility.Collapsed;
        EditorHost.Content = null;
    }

    private void ShowPanel(UIElement panel)
    {
        EditorHost.Content = panel;
        EditorLayer.Visibility = Visibility.Visible;

        if (!AsciiFx.MotionEnabled) return;
        var slide = new DoubleAnimation(48, 0, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        EditorSlide.BeginAnimation(TranslateTransform.XProperty, slide);
        EditorLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
    }

    /// <summary>Fireflies drift over the meadow at night (dark theme).</summary>
    private void UpdateMeadow() =>
        Meadow.Fireflies = ThemeManager.IsDark;

    private void OnEditRuleClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: RuleCardViewModel vm }) OpenEditor(vm.Rule);
    }

    private async void OnDeleteRuleClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: RuleCardViewModel vm }) return;

        var confirm = MessageBox.Show(this, $"Supprimer la règle « {vm.Name} » ?", "Tarkyz",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        var response = await App.ServiceClient.SendAsync(new IpcMessage
        {
            Command = IpcCommand.DeleteRule,
            RuleId = vm.Rule.Id
        });

        if (response is { Success: false, ResultCode: "DeniedStrictModeActive" })
        {
            await OpenEmergencyAsync(vm.Rule);
            return;
        }

        await LoadRulesAsync();
    }

    private async void OnEmergencyClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: RuleCardViewModel vm })
            await OpenEmergencyAsync(vm.Rule);
    }

    private async Task OpenEmergencyAsync(BlockRule rule)
    {
        var unlock = new EmergencyUnlockWindow(rule) { Owner = this };
        unlock.ShowDialog();
        await LoadRulesAsync();
    }

    private async void OnStartSessionClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: RuleCardViewModel vm }) await StartSessionAsync(vm, 60);
    }

    private void StartPomodoro()
    {
        // One click must not lock the user out by surprise.
        if (Pomodoro.Phase == PomodoroPhase.Idle && Pomodoro.Rule is { Enabled: true, StrictMode: true } rule)
        {
            var confirm = MessageBox.Show(this,
                $"« {rule.Name} » est en mode strict : pendant chaque focus de {Pomodoro.Settings.Focus} minutes, tu ne pourras pas arrêter le blocage, sauf urgence.\n\nDémarrer ?",
                "Tarkyz", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;
        }
        Pomodoro.Start();
    }

    private void OpenPomodoroOptions()
    {
        if (EditorHost.Content != null) return;
        var options = new PomodoroOptions(_rules.Select(vm => vm.Rule));
        options.Finished += HidePanel;
        ShowPanel(options);
    }

    // ---------- profile ----------

    private void OnProfileClick(object sender, RoutedEventArgs e) => OpenWelcome();

    private void OpenWelcome()
    {
        if (WelcomeHost.Content != null) return;

        var welcome = new Welcome(_rules.Select(vm => vm.Name));
        welcome.Finished += async () =>
        {
            WelcomeLayer.Visibility = Visibility.Collapsed;
            WelcomeHost.Content = null;
            await LoadRulesAsync();
        };
        WelcomeHost.Content = welcome;
        WelcomeLayer.Visibility = Visibility.Visible;
    }

    private void UpdateGreeting()
    {
        var greeting = Profile.Current.Greeting();
        if (AsciiFx.GetDecodeText(GreetingText) != greeting) AsciiFx.SetDecodeText(GreetingText, greeting);

        var goals = Profile.Current.GoalsText();
        TaglineText.Text = goals.Length == 0 ? "le calme, verrouillé" : goals;
    }

    private async Task StartSessionAsync(RuleCardViewModel vm, int minutes)
    {
        var response = await App.ServiceClient.SendAsync(new IpcMessage
        {
            Command = IpcCommand.StartManualSession,
            RuleId = vm.Rule.Id,
            DurationMinutes = minutes
        });

        if (response is { Success: true })
        {
            Meadow.Fireflies = true;
            var stop = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            stop.Tick += (_, _) =>
            {
                stop.Stop();
                UpdateMeadow();
            };
            stop.Start();
            await LoadRulesAsync();
        }
    }

    private async void OnRefreshClick(object sender, RoutedEventArgs e) => await LoadRulesAsync();

    // ---------- window buttons ----------

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void OnMaximizeClick(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnWindowStateChanged()
    {
        var maximized = WindowState == WindowState.Maximized;
        // Windows pushes a maximized window's border off screen; keep the content inside.
        Root.Margin = new Thickness(maximized ? 7 : 0);
        MaximizeButton.Content = maximized ? "❐" : "□";
        MaximizeButton.ToolTip = maximized ? "Restaurer" : "Agrandir";
        System.Windows.Automation.AutomationProperties.SetName(MaximizeButton, maximized ? "Restaurer" : "Agrandir");
    }

    // ---------- scene ----------

    private void OnNextSceneClick(object sender, RoutedEventArgs e)
    {
        ThemeManager.SetScene((SceneKind)(((int)ThemeManager.Scene + 1) % Enum.GetValues<SceneKind>().Length));
        UpdateSceneLabel();
        UpdateThemeLabel();
    }

    private void UpdateSceneLabel()
    {
        SceneButton.Content = ThemeManager.Scene switch
        {
            SceneKind.Water => "≈ décor : eau",
            SceneKind.Clouds => "░ décor : nuages",
            SceneKind.Stars => "* décor : étoiles",
            _ => "/ décor : prairie"
        };
    }

    // ---------- theme ----------

    private void OnToggleThemeClick(object sender, RoutedEventArgs e)
    {
        if (!AsciiFx.MotionEnabled)
        {
            ThemeManager.Toggle();
            UpdateThemeLabel();
            return;
        }

        // A short ░▒▓ veil covers the window, the theme flips at its densest, then it clears.
        var cols = (int)(ActualWidth / 7) + 2;
        var rows = (int)(ActualHeight / 14) + 2;
        var rng = new Random();
        var densities = new[] { 0.35, 0.75, 1.0, 0.75, 0.45, 0.2, 0.0 };
        var step = 0;
        ThemeVeil.Visibility = Visibility.Visible;

        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(45) };
        timer.Tick += (_, _) =>
        {
            if (step >= densities.Length)
            {
                timer.Stop();
                ThemeVeil.Visibility = Visibility.Collapsed;
                ThemeVeil.Text = string.Empty;
                return;
            }

            var density = densities[step];
            var sb = new StringBuilder(cols * rows + rows);
            for (var r = 0; r < rows; r++)
            {
                for (var c = 0; c < cols; c++)
                {
                    var roll = rng.NextDouble();
                    sb.Append(roll > density ? ' ' : roll > density * 0.66 ? '░' : roll > density * 0.33 ? '▒' : '▓');
                }
                sb.Append('\n');
            }
            ThemeVeil.Text = sb.ToString();

            if (step == 2)
            {
                ThemeManager.Toggle();
                UpdateThemeLabel();
            }
            step++;
        };
        timer.Start();
    }

    private void UpdateThemeLabel()
    {
        ThemeButton.Content = (ThemeManager.IsDark ? "◑" : "◐") + $" thème : {ThemeManager.DisplayName}";
    }
}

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
    private readonly ClockWidget _clockWidget = new();
    private FocusWindow? _focusWindow;
    private string[] _warnedApps = Array.Empty<string>();
    private readonly System.Collections.Generic.HashSet<string> _dismissedApps = new(StringComparer.OrdinalIgnoreCase);

    public MainWindow()
    {
        InitializeComponent();
        Lang.Translate(this);
        RulesList.ItemsSource = _rules;
        UpdateThemeLabel();
        UpdateSceneLabel();
        Pomodoro.FindRule = id => _rules.FirstOrDefault(vm => vm.Rule.Id == id)?.Rule;
        Pomodoro.RulesTouched += async () => await LoadRulesAsync();
        Pomodoro.Changed += ShowSeriesInMeadow;
        Sidebar.SetRules(_rules);
        Sidebar.PomodoroStartRequested += StartPomodoro;
        Sidebar.PomodoroOptionsRequested += OpenPomodoroOptions;
        Sidebar.GoalRequested += OpenGoal;
        Sidebar.GoalReached += () => Meadow.Sweep();
        Sidebar.WeekRequested += OpenWeek;
        Sidebar.FullScreenRequested += OpenFullScreen;
        _clockWidget.OpenRequested += () =>
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
        };
        StateChanged += (_, _) => OnWindowStateChanged();
        GlassBackdrop.Attach(Scene);
        PreviewMouseMove += (_, e) => Meadow.Nudge(e.GetPosition(Meadow));
        PreviewKeyDown += OnShortcutKey;
        KeyDown += OnEscapeKey;
        ThemeManager.ThemeChanged += UpdateMeadow;
        ThemeManager.ThemeChanged += UpdateThemeLabel; // the scene can change on its own, with the hour
        UpdateMeadow();
        _ = AppCatalog.ScanAsync(); // warm up the app suggestions

        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _refreshTimer.Tick += async (_, _) => await LoadRulesAsync();
        _refreshTimer.Start();

        Updates.Changed += ShowUpdate;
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
            ? Lang.T("aucune règle pour l'instant")
            : active switch
            {
                0 => Lang.Pick($"{_rules.Count} règle{(_rules.Count > 1 ? "s" : "")}, aucune active en ce moment",
                    $"{_rules.Count} rule{(_rules.Count > 1 ? "s" : "")}, none active right now"),
                1 => Lang.T("1 active en ce moment"),
                _ => Lang.Pick($"{active} actives en ce moment", $"{active} active right now")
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

        // A block that starts sends a gust of wind across the meadow (not at the first load).
        if (_lastActive >= 0 && active > _lastActive) Meadow.Sweep();
        _lastActive = active;

        ShowSeriesInMeadow();
        _clockWidget.Block = MainBlock();
        _clockWidget.Refresh();
    }

    private int _lastActive = -1;

    /// <summary>The block in progress that ends last (an open-ended one first), or null.</summary>
    private (string Name, DateTime? End)? MainBlock()
    {
        var main = _rules.Where(vm => vm.IsActiveNow)
            .OrderByDescending(vm => Tarkyz.Core.Strict.RuleEngine.ActiveUntil(vm.Rule) ?? DateTime.MaxValue)
            .FirstOrDefault();
        return main == null ? null : (main.Rule.Name, Tarkyz.Core.Strict.RuleEngine.ActiveUntil(main.Rule));
    }

    /// <summary>Full screen, nothing but the time.</summary>
    private void OpenFullScreen()
    {
        if (_focusWindow != null)
        {
            _focusWindow.Activate();
            return;
        }
        _focusWindow = new FocusWindow(MainBlock, Meadow.Growth, Meadow.Flowers, Meadow.Rewards);
        _focusWindow.StartRequested += () =>
        {
            // A strict start is confirmed in this window: the full screen would hide the question.
            if (Pomodoro.Phase == PomodoroPhase.Idle && Pomodoro.IsStrict)
            {
                _focusWindow?.Close();
                Show();
                Activate();
            }
            StartPomodoro();
        };
        _focusWindow.Closed += (_, _) => _focusWindow = null;
        _focusWindow.Show();
    }

    /// <summary>The grass grows with the series of days held: full height at two weeks,
    /// flowers from the seventh day on. Each focus finished this week adds a big flower, a duck…</summary>
    private void ShowSeriesInMeadow()
    {
        var days = DaysHeld.Current;
        Meadow.Growth = Math.Min(1, days / 14.0);
        Meadow.Flowers = days < 7 ? 0 : Math.Min(80, 8 + (days - 7) * 6);
        Meadow.Rewards = Pomodoro.DoneThisWeek;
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
                App.Notify(vm.Name, Lang.T("Plus que 5 minutes aujourd'hui. Commence à finir ce que tu fais."));
        }
    }

    private void SetServiceReachable(bool reachable)
    {
        if (_serviceReachable == reachable) return;
        _serviceReachable = reachable;

        if (reachable)
        {
            ServiceBanner.Visibility = Visibility.Collapsed;
            ServiceGlyph.Text = Lang.T("(●) service actif");
            ServiceGlyph.SetResourceReference(TextBlock.ForegroundProperty, "FieldTipOnForest");
        }
        else
        {
            ServiceBanner.Visibility = Visibility.Visible;
            AsciiFx.SetTypeText(ServiceStatusText,
                "Le service Tarkyz ne répond pas. Les blocages ne s'appliquent pas tant qu'il est arrêté. Vérifie que TarkyzService est démarré.");
            ServiceGlyph.Text = Lang.T("(×) service injoignable");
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

    /// <summary>Turns a rule back on, after an emergency for instance.</summary>
    private async void OnEnableRuleClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: RuleCardViewModel vm }) return;

        // A strict rule may lock at once, and the emergency exit only works once every 24 hours.
        if (vm.Rule.StrictMode && !await AskAsync(Lang.Pick($"Réactiver « {vm.Name} » ?", $"Turn “{vm.Name}” back on?"),
                "Cette règle est stricte : si c'est son heure, elle se verrouille tout de suite. Si tu viens d'utiliser ton déblocage d'urgence, il faudra attendre 24 h pour le prochain.",
                "> réactiver", danger: false)) return;

        await App.ServiceClient.SendAsync(new IpcMessage
        {
            Command = IpcCommand.SetEnabled,
            RuleId = vm.Rule.Id,
            Enabled = true
        });
        await LoadRulesAsync();
    }

    private async void OnDeleteRuleClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: RuleCardViewModel vm }) return;

        if (!await AskAsync(Lang.Pick($"Supprimer « {vm.Name} » ?", $"Delete “{vm.Name}”?"), "La règle disparaît, et ce qu'elle bloquait redevient libre.",
                "× supprimer", danger: true)) return;

        var response = await App.ServiceClient.SendAsync(new IpcMessage
        {
            Command = IpcCommand.DeleteRule,
            RuleId = vm.Rule.Id
        });

        if (response is { Success: false, ResultCode: "DeniedStrictModeActive" })
        {
            OpenEmergency(vm.Rule);
            return;
        }

        await LoadRulesAsync();
    }

    private void OnEmergencyClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: RuleCardViewModel vm })
            OpenEmergency(vm.Rule);
    }

    private void OpenEmergency(BlockRule rule)
    {
        if (EditorHost.Content != null) return;

        var panel = new EmergencyPanel(rule);
        panel.Finished += async () =>
        {
            HidePanel();
            await LoadRulesAsync();
        };
        ShowPanel(panel);
    }

    // ---------- yes / no question ----------

    private TaskCompletionSource<bool>? _question;

    /// <summary>Asks inside the window, and waits for the answer.</summary>
    private async Task<bool> AskAsync(string title, string text, string yes, bool danger)
    {
        if (_question != null) return false;

        ConfirmTitle.Text = Lang.T(title);
        ConfirmText.Text = Lang.T(text);
        ConfirmYes.Content = Lang.T(yes);
        ConfirmYes.SetResourceReference(StyleProperty, danger ? "Btn.Danger" : "Btn.Primary");
        _question = new TaskCompletionSource<bool>();
        ConfirmLayer.Visibility = Visibility.Visible;
        ConfirmLayer.UpdateLayout(); // a hidden button cannot take the focus
        ConfirmNo.Focus();

        var answer = await _question.Task;
        ConfirmLayer.Visibility = Visibility.Collapsed;
        _question = null;
        return answer;
    }

    private void OnConfirmYesClick(object sender, RoutedEventArgs e) => _question?.TrySetResult(true);

    private void OnConfirmNoClick(object sender, RoutedEventArgs e) => _question?.TrySetResult(false);

    private void OnConfirmKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Escape) return;
        e.Handled = true;
        _question?.TrySetResult(false);
    }

    // ---------- keyboard ----------

    /// <summary>Space starts or pauses the Pomodoro, F opens the full screen, N a new rule.
    /// Only on the main view, and never while typing.</summary>
    private void OnShortcutKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.IsRepeat || System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.None) return;
        if (EditorHost.Content != null || WelcomeHost.Content != null || _question != null) return;
        if (System.Windows.Input.Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase or PasswordBox or ComboBox) return;

        switch (e.Key)
        {
            case System.Windows.Input.Key.Space:
                if (!Pomodoro.Running) StartPomodoro();
                else if (Pomodoro.CanPause) Pomodoro.Pause();
                break;
            case System.Windows.Input.Key.F:
                OpenFullScreen();
                break;
            case System.Windows.Input.Key.N:
                OpenEditor(null);
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    /// <summary>Escape closes the question or the open panel, wherever the focus is.
    /// Reached only when nothing handled it on the way.</summary>
    private void OnEscapeKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Escape) return;
        if (_question != null)
        {
            _question.TrySetResult(false);
            e.Handled = true;
        }
        else if (EditorHost.Content is UIElement panel)
        {
            // Each panel knows how to close itself (the rule editor first closes its suggestions).
            panel.RaiseEvent(new System.Windows.Input.KeyEventArgs(e.KeyboardDevice, e.InputSource, e.Timestamp, e.Key)
            {
                RoutedEvent = PreviewKeyDownEvent
            });
            e.Handled = true;
        }
    }

    private async void OnStartSessionClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: RuleCardViewModel vm }) await StartSessionAsync(vm, 60);
    }

    private async void StartPomodoro()
    {
        // One click must not lock the user out by surprise.
        if (Pomodoro.Phase == PomodoroPhase.Idle && Pomodoro.Rule is { Enabled: true, StrictMode: true } rule)
        {
            if (!await AskAsync("Démarrer en mode strict ?",
                    Lang.Pick($"« {rule.Name} » est stricte : pendant chaque focus de {Pomodoro.Settings.Focus} minutes, tu ne pourras pas arrêter le blocage, sauf urgence.",
                        $"“{rule.Name}” is strict: during each {Pomodoro.Settings.Focus}-minute focus, you won't be able to stop the block, except through the emergency unlock."),
                    "> démarrer", danger: false)) return;
        }
        Pomodoro.Start();
    }

    private void OpenWeek()
    {
        if (EditorHost.Content != null) return;
        var report = new WeekReport();
        report.Finished += HidePanel;
        ShowPanel(report);
    }

    private void OpenPomodoroOptions()
    {
        if (EditorHost.Content != null) return;
        var options = new PomodoroOptions(_rules.Select(vm => vm.Rule));
        options.Finished += HidePanel;
        ShowPanel(options);
    }

    private void OpenGoal()
    {
        if (EditorHost.Content != null) return;
        var panel = new GoalPanel();
        panel.Finished += HidePanel;
        ShowPanel(panel);
    }

    // ---------- update ----------

    // ---------- settings: profile, language, updates ----------

    private void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        if (EditorHost.Content != null) return;
        var panel = new SettingsPanel();
        panel.Finished += HidePanel;
        panel.ProfileRequested += () =>
        {
            HidePanel();
            OpenWelcome();
        };
        panel.UpdateRequested += () =>
        {
            HidePanel();
            OpenUpdate();
        };
        ShowPanel(panel);
    }

    private void OpenUpdate()
    {
        if (EditorHost.Content != null) return;
        var panel = new UpdatePanel();
        panel.Finished += HidePanel;
        ShowPanel(panel);
    }

    /// <summary>A new version lights up the settings button, in sun.</summary>
    private void ShowUpdate()
    {
        var version = Updates.Available;
        SettingsButton.Content = version == null
            ? Lang.T("⚙ paramètres")
            : Lang.T("⚙ paramètres") + " · ↑ " + Tarkyz.Core.Updates.Release.Name(version);
        SettingsButton.SetResourceReference(ForegroundProperty, version == null ? "OnForestMuted" : "Sun");
    }

    // ---------- profile ----------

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
        TaglineText.Text = goals.Length == 0 ? Lang.T("le calme, verrouillé") : goals;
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
        MaximizeButton.ToolTip = Lang.T(maximized ? "Restaurer" : "Agrandir");
        System.Windows.Automation.AutomationProperties.SetName(MaximizeButton, Lang.T(maximized ? "Restaurer" : "Agrandir"));
    }

    // ---------- scene ----------

    private void OnNextSceneClick(object sender, RoutedEventArgs e)
    {
        // prairie → eau → nuages → étoiles → selon l'heure → prairie
        var count = Enum.GetValues<SceneKind>().Length;
        ThemeManager.SetScene(ThemeManager.SceneFollowsClock ? SceneKind.Grass
            : (int)ThemeManager.Scene == count - 1 ? null
            : (SceneKind)((int)ThemeManager.Scene + 1));
        UpdateSceneLabel();
        UpdateThemeLabel();
    }

    private void UpdateSceneLabel()
    {
        SceneButton.Content = Lang.T(ThemeManager.SceneFollowsClock ? "◷ décor : selon l'heure" : ThemeManager.Scene switch
        {
            SceneKind.Water => "≈ décor : eau",
            SceneKind.Clouds => "░ décor : nuages",
            SceneKind.Stars => "* décor : étoiles",
            _ => "/ décor : prairie"
        });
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
        ThemeButton.Content = (ThemeManager.IsDark ? "◑" : "◐") + Lang.T(" thème : ") + ThemeManager.DisplayName;
    }
}

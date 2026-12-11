using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using Tarkyz.Core.Blocking;
using Tarkyz.Core.Ipc;

namespace Tarkyz.UI.Views;

/// <summary>
/// Small always-on-top notice, bottom right, counting down before Tarkyz closes apps that
/// were already open. It never takes the keyboard away from the app being used.
/// </summary>
public partial class ClosingWarningWindow : Window
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private List<string> _names = new();
    private long _deadline;

    /// <summary>The user asked to hide the notice for the apps it lists.</summary>
    public event Action? Dismissed;

    public ClosingWarningWindow()
    {
        InitializeComponent();
        Lang.Translate(this);
        _timer.Tick += (_, _) => RefreshCountdown();
        IsVisibleChanged += (_, _) => _timer.IsEnabled = IsVisible;
        SizeChanged += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            Left = area.Right - ActualWidth - 16;
            Top = area.Bottom - ActualHeight - 16;
        };
    }

    public void SetApps(IReadOnlyCollection<AppClosing> apps)
    {
        _names = apps.Select(a => Path.GetFileNameWithoutExtension(a.Exe)).OrderBy(n => n).ToList();
        _deadline = Environment.TickCount64 + apps.Min(a => a.SecondsLeft) * 1000L;
        TitleText.Text = "[!] " + string.Join(", ", _names);
        RefreshCountdown();
    }

    private void RefreshCountdown()
    {
        var left = Math.Max(0, (int)Math.Ceiling((_deadline - Environment.TickCount64) / 1000.0));
        BodyText.Text = _names.Count > 1
            ? Lang.Pick($"Ces applis vont se fermer dans {left} s. Enregistre ton travail.", $"These apps will close in {left} s. Save your work.")
            : Lang.Pick($"Cette appli va se fermer dans {left} s. Enregistre ton travail.", $"This app will close in {left} s. Save your work.");

        const int cells = 30;
        var full = Math.Clamp((int)Math.Round(cells * left / ProcessWatcher.WarningDelay.TotalSeconds), 0, cells);
        BarText.Text = "[" + new string('#', full) + new string('.', cells - full) + "]";
    }

    private void OnDismissClick(object sender, RoutedEventArgs e) => Dismissed?.Invoke();

    /// <summary>Asks the apps to close normally, so they can still offer to save.</summary>
    private void OnCloseNowClick(object sender, RoutedEventArgs e)
    {
        using var self = Process.GetCurrentProcess();
        foreach (var process in _names.SelectMany(Process.GetProcessesByName))
        {
            using (process)
            {
                try
                {
                    if (process.SessionId == self.SessionId) process.CloseMainWindow();
                }
                catch
                {
                    // Already gone, or elevated: the service closes it at the end of the delay.
                }
            }
        }
        Dismissed?.Invoke();
    }
}

using System;
using System.Windows;
using Tarkyz.Core.Ipc;
using Tarkyz.Core.Models;
using Tarkyz.UI.Views;
using WinForms = System.Windows.Forms;

namespace Tarkyz.UI;

public partial class App : Application
{
    /// <summary>Single shared pipe client used by every window to talk to TarkyzService.</summary>
    public static PipeClient ServiceClient { get; } = new(new AppSettings().PipeName);

    private WinForms.NotifyIcon? _trayIcon;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ThemeManager.ApplySavedOrSystemTheme();
        SetupTrayIcon();
        Profile.Load();
        ScreenTime.Start();
        ScreenTime.MinutePassed += CheckDailyTarget;
        Pomodoro.Announced += Notify;
    }

    public static void Notify(string title, string text) =>
        (Current as App)?._trayIcon?.ShowBalloonTip(6000, title, text, WinForms.ToolTipIcon.None);

    /// <summary>Says once a day that the time the user set for themself is used up.</summary>
    private void CheckDailyTarget()
    {
        var profile = Profile.Current;
        var today = DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        if (profile.TargetHours <= 0 || profile.NoticeDay == today
            || ScreenTime.TotalOn(DateTime.Today).TotalHours < profile.TargetHours) return;

        profile.NoticeDay = today;
        Profile.Save(profile);
        var name = profile.Name.Length > 0 ? $", {profile.Name}" : string.Empty;
        Notify($"{profile.TargetHours:0} h aujourd'hui{name}",
            "Tu as atteint la limite que tu t'es fixée. Une pause ?");
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        ScreenTime.Save();
        base.OnSessionEnding(e);
    }

    /// <summary>
    /// A small tray icon lets the user confirm Tarkyz/TarkyzService is running without
    /// keeping the main window open, and gives a quick way to reopen it. The real
    /// enforcement keeps running via the Windows Service regardless of whether this
    /// tray icon or the main window are open at all.
    /// </summary>
    private void SetupTrayIcon()
    {
        _trayIcon = new WinForms.NotifyIcon
        {
            Icon = LoadIcon(),
            Visible = true,
            Text = "Tarkyz"
        };

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("Ouvrir Tarkyz", null, (_, _) => ShowMainWindow());
        menu.Items.Add("Quitter l'appli (le service continue de tourner)", null, (_, _) => ExitApp());
        _trayIcon.ContextMenuStrip = menu;

        _trayIcon.DoubleClick += (_, _) => ShowMainWindow();
    }

    /// <summary>The app's own icon, embedded in Tarkyz.exe.</summary>
    private static System.Drawing.Icon LoadIcon()
    {
        try
        {
            return System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Shield;
        }
        catch
        {
            return System.Drawing.SystemIcons.Shield;
        }
    }

    /// <summary>Set when the user really quits, so MainWindow stops hiding itself on close.</summary>
    public static bool IsExiting { get; private set; }

    private void ShowMainWindow()
    {
        if (MainWindow is { } existing)
        {
            existing.Show();
            existing.WindowState = WindowState.Normal;
            existing.Activate();
        }
        else
        {
            var created = new Views.MainWindow();
            MainWindow = created;
            created.Show();
        }
    }

    private void ExitApp()
    {
        IsExiting = true;
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        ScreenTime.Save();
        _trayIcon?.Dispose();
        base.OnExit(e);
    }
}

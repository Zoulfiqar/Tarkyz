using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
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
    private EventWaitHandle? _showRequest;
    private RegisteredWaitHandle? _showWait;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Already running (near the clock, usually): show that one instead of opening a second.
        _showRequest = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Tarkyz.UI.Show", out var isFirst);
        if (!isFirst)
        {
            _showRequest.Set();
            Shutdown();
            return;
        }
        _showWait = ThreadPool.RegisterWaitForSingleObject(_showRequest,
            (_, _) => Dispatcher.BeginInvoke(new Action(ShowMainWindow)), null, Timeout.Infinite, executeOnlyOnce: false);

        DispatcherUnhandledException += OnUnexpectedError;

        ThemeManager.ApplySavedOrSystemTheme();
        Lang.TranslateWindows();
        SetupTrayIcon();
        Profile.Load();
        ScreenTime.Start();
        ScreenTime.MinutePassed += CheckDailyTarget;
        Pomodoro.Announced += Notify;
        if (e.Args.Contains("--relance")) Pomodoro.ResumeAfterRestart();
        Updates.Start();
        Sounds.Start();

        // The window exists from the start, as it watches the rules; started with Windows,
        // it stays hidden near the clock.
        MainWindow = new MainWindow();
        if (Profile.IsFirstLaunch || !e.Args.Contains("--demarrage")) MainWindow.Show();
        _started = true;
    }

    /// <summary>A detail going wrong must not close the app. What happened is noted in a file on this PC.</summary>
    private void OnUnexpectedError(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try
        {
            var file = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tarkyz", "erreurs.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            if (!File.Exists(file) || new FileInfo(file).Length < 200_000)
                File.AppendAllText(file, $"{DateTime.Now:s}{Environment.NewLine}{e.Exception}{Environment.NewLine}{Environment.NewLine}");
        }
        catch
        {
            // Nowhere to write it.
        }

        e.Handled = true;
        if (MainWindow is { IsLoaded: true } || _started) return;

        // It could not even start.
        MessageBox.Show(Lang.T("Tarkyz n'a pas pu s'ouvrir. Le détail est dans %LocalAppData%\\Tarkyz\\erreurs.txt."), "Tarkyz");
        ExitApp();
    }

    private bool _started;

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
        Notify(Lang.Pick($"{profile.TargetHours:0} h aujourd'hui{name}", $"{profile.TargetHours:0} h today{name}"),
            Lang.T("Tu as atteint la limite que tu t'es fixée. Une pause ?"));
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
        menu.Items.Add(Lang.T("Ouvrir Tarkyz"), null, (_, _) => ShowMainWindow());
        menu.Items.Add(Lang.T("Quitter l'appli (le service continue de tourner)"), null, (_, _) => ExitApp());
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

    /// <summary>Opens Tarkyz again in the other language: every text is written once, at the start.</summary>
    public void SwitchLanguage()
    {
        if (Environment.ProcessPath is not { } exe) return;
        Lang.Choose(!Lang.English);
        Pomodoro.SaveForRestart(); // the focus under way goes on in the new app
        _showWait?.Unregister(null); // the new one must not find this one still running
        _showRequest?.Dispose();
        _showRequest = null;
        try
        {
            System.Diagnostics.Process.Start(exe, "--relance");
        }
        catch
        {
            // Could not restart: this app stays, in its language, and still the only one.
            Lang.Choose(Lang.English); // English is the language shown, still unchanged
            Pomodoro.ForgetRestart();
            _showRequest = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Tarkyz.UI.Show");
            _showWait = ThreadPool.RegisterWaitForSingleObject(_showRequest,
                (_, _) => Dispatcher.BeginInvoke(new Action(ShowMainWindow)), null, Timeout.Infinite, executeOnlyOnce: false);
            return;
        }
        ExitApp();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        ScreenTime.Save();
        _trayIcon?.Dispose();
        base.OnExit(e);
    }
}

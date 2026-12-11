using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Tarkyz.UI;

public sealed record AppSuggestion(string Name, string Exe, string Hint, ImageSource? Icon);

/// <summary>
/// Applications offered while typing in the rule editor: Start menu shortcuts, apps that
/// are open right now, then a few well-known apps. Everything is read locally.
/// </summary>
public static class AppCatalog
{
    private static Task<List<AppSuggestion>>? _latest;

    // Blocking these would break Windows or Tarkyz itself, so they are never suggested.
    private static readonly HashSet<string> Hidden = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer.exe", "tarkyz.exe", "tarkyzservice.exe", "tarkyzwatchdog.exe", "svchost.exe",
        "applicationframehost.exe", "textinputhost.exe", "systemsettings.exe", "lockapp.exe",
        "shellexperiencehost.exe", "searchhost.exe", "startmenuexperiencehost.exe", "taskmgr.exe",
        "rundll32.exe", "msiexec.exe", "control.exe", "mmc.exe", "cmd.exe", "powershell.exe",
        "windowsterminal.exe", "chrome_proxy.exe", "msedge_proxy.exe", "update.exe"
    };

    private static readonly (string Name, string Exe)[] WellKnown =
    {
        ("Steam", "steam.exe"), ("Discord", "discord.exe"), ("Spotify", "spotify.exe"),
        ("Google Chrome", "chrome.exe"), ("Mozilla Firefox", "firefox.exe"), ("Microsoft Edge", "msedge.exe"),
        ("Brave", "brave.exe"), ("Opera", "opera.exe"), ("Epic Games", "EpicGamesLauncher.exe"),
        ("League of Legends", "LeagueClient.exe"), ("Valorant", "VALORANT-Win64-Shipping.exe"),
        ("Roblox", "RobloxPlayerBeta.exe"), ("Minecraft Launcher", "MinecraftLauncher.exe"),
        ("Battle.net", "Battle.net.exe"), ("Telegram", "Telegram.exe"), ("WhatsApp", "WhatsApp.exe"),
        ("Netflix", "Netflix.exe"), ("VLC", "vlc.exe"), ("Bloc-notes", "notepad.exe"), ("Paint", "mspaint.exe")
    };

    /// <summary>Starts a fresh scan on a background thread (about a second) and returns it.</summary>
    public static Task<List<AppSuggestion>> ScanAsync()
    {
        if (_latest is { IsCompleted: false }) return _latest;

        var done = new TaskCompletionSource<List<AppSuggestion>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { done.SetResult(Scan()); }
            catch { done.SetResult(WellKnown.Select(a => new AppSuggestion(a.Name, a.Exe, Lang.T("courante"), null)).ToList()); }
        })
        { IsBackground = true, Name = "Tarkyz app scan" };
        thread.SetApartmentState(ApartmentState.STA); // shortcuts are read through a COM object
        thread.Start();
        return _latest = done.Task;
    }

    /// <summary>Best matches first: names starting with the query, then names containing it.</summary>
    public static List<AppSuggestion> Match(IEnumerable<AppSuggestion> apps, string query, IEnumerable<string> exclude, int max = 6)
    {
        query = query.Trim();
        if (query.Length == 0) return new List<AppSuggestion>();

        var taken = exclude.Select(a => Path.GetFileName(a)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return apps
            .Where(a => !taken.Contains(a.Exe))
            .Select(a => (App: a, Rank: Rank(a, query)))
            .Where(x => x.Rank < int.MaxValue)
            .OrderBy(x => x.Rank) // stable sort: installed and open apps stay ahead of the well-known list
            .Take(max)
            .Select(x => x.App)
            .ToList();
    }

    private static int Rank(AppSuggestion app, string query)
    {
        var compare = CultureInfo.CurrentCulture.CompareInfo;
        const CompareOptions loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        var inName = compare.IndexOf(app.Name, query, loose);
        var inExe = compare.IndexOf(app.Exe, query, loose);
        if (inName == 0 || inExe == 0) return 0;
        if (inName > 0 && app.Name[inName - 1] == ' ') return 1;
        return inName > 0 || inExe > 0 ? 2 : int.MaxValue;
    }

    private static List<AppSuggestion> Scan()
    {
        var found = new Dictionary<string, AppSuggestion>(StringComparer.OrdinalIgnoreCase);

        void Add(string name, string exe, string hint, string? iconPath)
        {
            if (Hidden.Contains(exe) || found.ContainsKey(exe)) return;
            if (Regex.IsMatch(name + " " + exe, @"uninst|d[ée]sinstall", RegexOptions.IgnoreCase)) return;
            found[exe] = new AppSuggestion(name, exe, hint, LoadIcon(iconPath));
        }

        ReadStartMenu(Add);
        ReadOpenApps(Add);
        foreach (var (name, exe) in WellKnown) Add(name, exe, Lang.T("courante"), null);

        return found.Values.ToList();
    }

    private static void ReadStartMenu(Action<string, string, string, string?> add)
    {
        var type = Type.GetTypeFromProgID("WScript.Shell");
        if (type == null || Activator.CreateInstance(type) is not { } instance) return;

        dynamic shell = instance;
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        try
        {
            foreach (var folder in new[] { Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.Programs })
            {
                var root = Environment.GetFolderPath(folder);
                if (!Directory.Exists(root)) continue;

                foreach (var link in Directory.EnumerateFiles(root, "*.lnk", options))
                {
                    try
                    {
                        dynamic shortcut = shell.CreateShortcut(link);
                        string target = shortcut.TargetPath ?? string.Empty;
                        string arguments = shortcut.Arguments ?? string.Empty;
                        if (!target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;

                        // Discord & co. start through « Update.exe --processStart Discord.exe »:
                        // the process to block is the second one.
                        var started = Regex.Match(arguments, @"--processStart[ =]+""?([^""\s]+\.exe)", RegexOptions.IgnoreCase);
                        var exe = started.Success ? Path.GetFileName(started.Groups[1].Value) : Path.GetFileName(target);
                        add(Path.GetFileNameWithoutExtension(link), exe, Lang.T("installée"), target);
                    }
                    catch
                    {
                        // A broken shortcut is simply not suggested.
                    }
                }
            }
        }
        finally
        {
            Marshal.FinalReleaseComObject(instance);
        }
    }

    private static void ReadOpenApps(Action<string, string, string, string?> add)
    {
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.MainWindowHandle == IntPtr.Zero) continue;
                    string? path = null;
                    var name = process.ProcessName;
                    try
                    {
                        path = process.MainModule?.FileName;
                        var description = path == null ? null : FileVersionInfo.GetVersionInfo(path).FileDescription;
                        if (!string.IsNullOrWhiteSpace(description)) name = description;
                    }
                    catch
                    {
                        // Elevated processes hide their path; the process name is enough.
                    }
                    add(name, process.ProcessName + ".exe", Lang.T("ouverte"), path);
                }
                catch
                {
                    // The process ended while it was being read.
                }
            }
        }
    }

    private static ImageSource? LoadIcon(string? path)
    {
        if (path == null) return null;
        try
        {
            if (!File.Exists(path)) return null;
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon == null) return null;
            var image = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze(); // built on the scan thread, shown on the UI thread
            return image;
        }
        catch
        {
            return null;
        }
    }
}

using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Threading;
using Tarkyz.Core.Updates;

namespace Tarkyz.UI;

/// <summary>
/// Looks for a newer Tarkyz on GitHub: when the user asks, or once a day if they turned that
/// on. Nothing about the user or the PC is sent. Installing is left to a script that Windows
/// protects, next to the app: see installer\mise-a-jour.ps1.
/// </summary>
public static class Updates
{
    public sealed class Options
    {
        public bool Auto { get; set; }
        public DateTime LastCheckUtc { get; set; }
        /// <summary>Version the user has already been told about.</summary>
        public string? Announced { get; set; }
    }

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tarkyz", "updates.json");

    private static readonly string Script = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "mise-a-jour.ps1"));

    private static readonly HttpClient Http = CreateClient();
    private static readonly Options Saved = Load();
    private static DispatcherTimer? _timer;

    public static Version Installed { get; } =
        Release.Simplify(Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0));

    /// <summary>A newer version, when there is one.</summary>
    public static Version? Available { get; private set; }

    public static event Action? Changed;

    /// <summary>False when run from a development folder.</summary>
    public static bool CanInstall => File.Exists(Script);

    public static bool Auto
    {
        get => Saved.Auto;
        set
        {
            Saved.Auto = value;
            Save();
        }
    }

    public static void Start()
    {
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(30) };
        _timer.Tick += async (_, _) => await CheckDailyAsync();
        _timer.Start();
    }

    /// <summary>Returns false when GitHub could not be reached.</summary>
    public static async Task<bool> CheckAsync()
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, Release.LatestUrl);
            using var response = await Http.SendAsync(request);
            if (Release.FromRedirect(response.Headers.Location) is not { } latest) return false;

            Available = latest > Installed ? latest : null;
            Saved.LastCheckUtc = DateTime.UtcNow;
            Save();
            Changed?.Invoke();
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            return false; // no Internet, most likely
        }
    }

    private static async Task CheckDailyAsync()
    {
        if (!Saved.Auto || (DateTime.UtcNow - Saved.LastCheckUtc).Duration() < TimeSpan.FromDays(1)) return;
        if (!await CheckAsync() || Available is not { } version || Saved.Announced == Release.Name(version)) return;

        Saved.Announced = Release.Name(version);
        Save();
        App.Notify(Lang.Pick($"Tarkyz {Release.Name(version)} est là", $"Tarkyz {Release.Name(version)} is here"), Lang.T("Ouvre ⚙ paramètres dans Tarkyz, puis « mise à jour », pour l'installer."));
    }

    /// <summary>Windows asks for the administrator's agreement first. Returns false if it was refused.</summary>
    public static bool Install()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{Script}\"",
                UseShellExecute = true,
                Verb = "runas"
            });
            return process != null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    public static void OpenPage(Version version)
    {
        try
        {
            Process.Start(new ProcessStartInfo(Release.PageOf(version)) { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // No browser.
        }
    }

    private static HttpClient CreateClient()
    {
        // The redirection itself is the answer: it names the latest version.
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Tarkyz");
        return client;
    }

    private static Options Load()
    {
        try
        {
            if (File.Exists(FilePath)) return JsonSerializer.Deserialize<Options>(File.ReadAllText(FilePath)) ?? new Options();
        }
        catch
        {
            // Unreadable: back to the defaults.
        }
        return new Options();
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Saved));
        }
        catch
        {
            // Not saved: asked again next time.
        }
    }
}

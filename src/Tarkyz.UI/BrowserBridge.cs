using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Tarkyz.Core.Blocking;
using Tarkyz.Core.Ipc;
using Tarkyz.Core.Models;

namespace Tarkyz.UI;

/// <summary>
/// Tells the browser extension which sites are blocked ("native messaging": the browser starts
/// Tarkyz.exe and reads what it writes). The extension can say little back: « 5 more seconds
/// on youtube.com », for a site with a daily limit, and « one more attempt », without saying
/// where. Both can only be added, so nothing in a browser can lift a block; anything else it
/// sends is ignored.
/// </summary>
public static class BrowserBridge
{
    public const string FirefoxManifest = "firefox.json";

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(2);
    /// <summary>Browsers put a silent extension to sleep after 30 seconds.</summary>
    private static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(20);
    /// <summary>How often the series of days held is read again: it changes once a day, or after an unlock.</summary>
    private static readonly TimeSpan SeriesEvery = TimeSpan.FromMinutes(1);
    /// <summary>Browsers refuse messages over 1 MB.</summary>
    private const int MaxSites = 3000;
    /// <summary>« {"usage":"youtube.com","seconds":5} » is far shorter.</summary>
    private const int MaxIncoming = 1024;

    /// <summary>The sites whose time the extension may report, as last told by the service.</summary>
    private static volatile HashSet<string> _limited = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The extension said it does not run in private windows: this browser is then not
    /// named to the service, which closes it during an allowlist, as it does a browser without the
    /// extension. Until the extension says, it is believed to.</summary>
    private static volatile bool _privateLeftOut;

    /// <summary>Edge and Chrome give the extension's address first, Firefox the path of the manifest.</summary>
    public static bool IsRequested(string[] args) =>
        args.Length > 0 && (args[0].StartsWith("chrome-extension://", StringComparison.Ordinal)
                            || string.Equals(Path.GetFileName(args[0]), FirefoxManifest, StringComparison.OrdinalIgnoreCase));

    public static int Run()
    {
        new Thread(ExitWithBrowser) { IsBackground = true }.Start();
        try
        {
            SendAsync(Console.OpenStandardOutput()).GetAwaiter().GetResult();
        }
        catch (IOException)
        {
            // The browser was closed.
        }
        return 0;
    }

    /// <summary>Reads what the extension sends, until the browser closes this end (when it, or the
    /// extension, stops).</summary>
    private static void ExitWithBrowser()
    {
        try
        {
            using var input = Console.OpenStandardInput();
            var client = new PipeClient(new AppSettings().PipeName);
            while (ReadMessage(input) is { } message)
            {
                if (ReadPrivateBrowsing(message) is { } allowed) _privateLeftOut = !allowed;
                else if (IsAttempt(message)) Attempts.RecordOne();
                else if (ReadUsage(message) is { } usage)
                {
                    client.SendAsync(new IpcMessage { Command = IpcCommand.ReportSiteUsage, Domain = usage.Domain, Seconds = usage.Seconds })
                        .GetAwaiter().GetResult();
                }
            }
        }
        catch (Exception)
        {
            // Closed, or not the browser talking: either way, stop here.
        }
        Environment.Exit(0);
    }

    /// <summary>One message: its length in 4 bytes, then the JSON. Null at the end, or when too long.</summary>
    private static byte[]? ReadMessage(Stream input)
    {
        var header = ReadExactly(input, 4);
        if (header == null) return null;
        var length = BitConverter.ToInt32(header, 0);
        return length is > 0 and <= MaxIncoming ? ReadExactly(input, length) : null;
    }

    private static byte[]? ReadExactly(Stream input, int count)
    {
        var buffer = new byte[count];
        var at = 0;
        while (at < count)
        {
            var read = input.Read(buffer, at, count - at);
            if (read <= 0) return null;
            at += read;
        }
        return buffer;
    }

    /// <summary>« {"incognito":false} »: whether the extension also runs in private windows.</summary>
    internal static bool? ReadPrivateBrowsing(byte[] message)
    {
        try
        {
            using var json = JsonDocument.Parse(message);
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("incognito", out var value)) return null;
            return value.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => null
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>« {"attempt":true} »: a blocked site was tried. Which one is not said.</summary>
    internal static bool IsAttempt(byte[] message)
    {
        try
        {
            using var json = JsonDocument.Parse(message);
            var root = json.RootElement;
            return root.ValueKind == JsonValueKind.Object && root.TryGetProperty("attempt", out var value) && value.ValueKind == JsonValueKind.True;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>Only a limited site, and never more than 10 seconds at a time (the service checks again).</summary>
    internal static (string Domain, double Seconds)? ReadUsage(byte[] message)
    {
        try
        {
            using var json = JsonDocument.Parse(message);
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("usage", out var domain) || domain.ValueKind != JsonValueKind.String
                || !root.TryGetProperty("seconds", out var seconds) || !seconds.TryGetDouble(out var value))
                return null;
            var name = domain.GetString()!;
            if (!_limited.Contains(name) || double.IsNaN(value) || value <= 0) return null;
            return (name, Math.Min(value, 10));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static async Task SendAsync(Stream output)
    {
        var client = new PipeClient(new AppSettings().PipeName);
        var browser = FindBrowser();
        var last = Array.Empty<byte>();
        var lastSent = 0L;
        var failures = 0;
        while (true)
        {
            var response = await client.SendAsync(new IpcMessage { Command = IpcCommand.GetBlockedSites, Exe = _privateLeftOut ? null : browser });
            failures = response.Success ? 0 : failures + 1;
            if (response.Success)
                _limited = new HashSet<string>((response.Limited ?? new()).Select(site => site.Domain), StringComparer.OrdinalIgnoreCase);

            // The service may only be restarting: wait a little before saying it is gone.
            if (response.Success || failures >= 3)
            {
                var message = Describe(response);
                if (!message.AsSpan().SequenceEqual(last) || Environment.TickCount64 - lastSent >= KeepAlive.TotalMilliseconds)
                {
                    output.Write(BitConverter.GetBytes(message.Length));
                    output.Write(message);
                    output.Flush();
                    last = message;
                    lastSent = Environment.TickCount64;
                }
            }
            await Task.Delay(Every);
        }
    }

    /// <summary>The browser that started this bridge: Chrome and Edge go through cmd.exe, Firefox not.</summary>
    private static string? FindBrowser()
    {
        try
        {
            var id = Environment.ProcessId;
            for (var depth = 0; depth < 4; depth++)
            {
                id = ParentOf(id);
                if (id <= 0) return null;
                using var parent = Process.GetProcessById(id);
                var exe = parent.ProcessName + ".exe";
                if (ExamMode.Browsers.Contains(exe)) return exe.ToLowerInvariant();
            }
        }
        catch
        {
            // Gone already, or not allowed to look: the bridge still works, without a name.
        }
        return null;
    }

    private static int ParentOf(int processId)
    {
        using var process = Process.GetProcessById(processId);
        var info = new ProcessBasicInformation();
        return NtQueryInformationProcess(process.Handle, 0, ref info, Marshal.SizeOf<ProcessBasicInformation>(), out _) == 0
            ? (int)info.InheritedFromUniqueProcessId
            : -1;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessBasicInformation
    {
        public IntPtr ExitStatus;
        public IntPtr PebBaseAddress;
        public IntPtr AffinityMask;
        public IntPtr BasePriority;
        public IntPtr UniqueProcessId;
        public IntPtr InheritedFromUniqueProcessId;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(IntPtr process, int infoClass, ref ProcessBasicInformation info, int size, out int returned);

    private static long _seriesRead = long.MinValue;

    /// <summary>Days held in a row, for the block page. Read from what the app saved.</summary>
    private static int DaysInARow()
    {
        if (_seriesRead == long.MinValue || Environment.TickCount64 - _seriesRead >= SeriesEvery.TotalMilliseconds)
        {
            _seriesRead = Environment.TickCount64;
            ScreenTime.Reload();
            DaysHeld.Reload();
        }
        return DaysHeld.Current;
    }

    private static byte[] Describe(IpcMessage response)
    {
        Profile.Load();
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            service = response.Success,
            theme = ThemeManager.ReadPreference() switch
            {
                ThemeManager.Dark => "dark",
                ThemeManager.Light => "light",
                _ => null // never chosen: the browser's own
            },
            scene = ThemeManager.ReadScene().ToString().ToLowerInvariant(),
            goal = Profile.Current.GoalsText(),
            held = DaysInARow(),
            sites = (response.Sites ?? new()).Take(MaxSites).Select(site => new
            {
                domain = site.Domain,
                name = site.Name,
                rule = site.Rule,
                strict = site.Strict,
                until = site.UntilUtc is { } end ? new DateTimeOffset(end).ToUnixTimeMilliseconds() : (long?)null,
                limit = site.LimitMinutes
            }),
            adult = response.Adult is { } adult ? new
            {
                name = adult.Name,
                rule = adult.Rule,
                strict = adult.Strict,
                until = adult.UntilUtc is { } adultEnd ? new DateTimeOffset(adultEnd).ToUnixTimeMilliseconds() : (long?)null,
                limit = adult.LimitMinutes
            } : null,
            exam = response.Exam is { } exam ? new
            {
                rule = exam.Rule,
                strict = exam.Strict,
                until = exam.UntilUtc is { } examEnd ? new DateTimeOffset(examEnd).ToUnixTimeMilliseconds() : (long?)null,
                allowed = exam.Allowed.Take(MaxSites).Select(domain => new { domain, name = SiteCatalog.NameOf(domain) })
            } : null,
            limited = (response.Limited ?? new()).Take(MaxSites).Select(site => new
            {
                domain = site.Domain,
                name = site.Name,
                rule = site.Rule,
                limit = site.LimitMinutes,
                used = site.UsedSeconds
            })
        });
    }
}

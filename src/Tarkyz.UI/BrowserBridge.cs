using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Tarkyz.Core.Blocking;
using Tarkyz.Core.Ipc;
using Tarkyz.Core.Models;

namespace Tarkyz.UI;

/// <summary>
/// Tells the browser extension which sites are blocked ("native messaging": the browser starts
/// Tarkyz.exe and reads what it writes). One way only: whatever the extension sends is ignored,
/// so nothing in a browser can change a rule.
/// </summary>
public static class BrowserBridge
{
    public const string FirefoxManifest = "firefox.json";

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(2);
    /// <summary>Browsers put a silent extension to sleep after 30 seconds.</summary>
    private static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(20);
    /// <summary>Browsers refuse messages over 1 MB.</summary>
    private const int MaxSites = 3000;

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

    /// <summary>The browser closes this end when it, or the extension, stops.</summary>
    private static void ExitWithBrowser()
    {
        try
        {
            using var input = Console.OpenStandardInput();
            var ignored = new byte[4096];
            while (input.Read(ignored, 0, ignored.Length) > 0) { }
        }
        catch (IOException)
        {
            // Closed as well.
        }
        Environment.Exit(0);
    }

    private static async Task SendAsync(Stream output)
    {
        var client = new PipeClient(new AppSettings().PipeName);
        var last = Array.Empty<byte>();
        var lastSent = 0L;
        var failures = 0;
        while (true)
        {
            var response = await client.SendAsync(new IpcMessage { Command = IpcCommand.GetBlockedSites });
            failures = response.Success ? 0 : failures + 1;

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
            sites = (response.Sites ?? new()).Take(MaxSites).Select(site => new
            {
                domain = site.Domain,
                name = site.Name,
                rule = site.Rule,
                strict = site.Strict,
                until = site.UntilUtc is { } end ? new DateTimeOffset(end).ToUnixTimeMilliseconds() : (long?)null
            })
        });
    }
}

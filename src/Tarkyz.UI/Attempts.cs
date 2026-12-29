using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using Tarkyz.Core.Stats;

namespace Tarkyz.UI;

/// <summary>
/// The attempts the browser extension counted, for « ma semaine ». Written by the browser bridges
/// and read by the app, in %LocalAppData%\Tarkyz\tentatives.json: a number per day, never a site.
/// </summary>
public static class Attempts
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tarkyz", "tentatives.json");

    /// <summary>One more today. Two browsers may say so at once: each waits for its turn.</summary>
    public static void RecordOne()
    {
        try
        {
            using var turn = new Mutex(false, @"Local\Tarkyz.Tentatives");
            var mine = false;
            try
            {
                try { mine = turn.WaitOne(TimeSpan.FromSeconds(2)); }
                catch (AbandonedMutexException) { mine = true; } // the other browser was closed midway
                if (!mine) return;

                var days = Read() ?? new();
                AttemptLog.Add(days, DateTime.Today);
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                SharedFile.WriteAllText(FilePath, JsonSerializer.Serialize(days));
            }
            finally
            {
                if (mine) turn.ReleaseMutex();
            }
        }
        catch
        {
            // This one is not counted: nothing worse.
        }
    }

    /// <summary>Attempts over these days; null when the extension never reported any.</summary>
    public static int? Over(IEnumerable<DateTime> days) => Read() is { } saved ? AttemptLog.Sum(saved, days) : null;

    private static Dictionary<string, int>? Read()
    {
        try
        {
            return File.Exists(FilePath) ? JsonSerializer.Deserialize<Dictionary<string, int>>(SharedFile.ReadAllText(FilePath)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }
}

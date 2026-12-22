using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Tarkyz.Core.Models;

namespace Tarkyz.UI;

/// <summary>
/// What the user answered at the first launch. Kept in %LocalAppData%\Tarkyz\profile.json,
/// on this PC only.
/// </summary>
public sealed class Profile
{
    public string Name { get; set; } = string.Empty;
    /// <summary>Keys from <see cref="AllGoals"/>.</summary>
    public List<string> Goals { get; set; } = new();
    /// <summary>The user's own guess of the hours spent on the PC each day; 0 = not answered.</summary>
    public double GuessedHours { get; set; }
    /// <summary>Hours a day not to exceed; 0 = no limit.</summary>
    public double TargetHours { get; set; }
    /// <summary>Keys from <see cref="AllDistractions"/>.</summary>
    public List<string> Distractions { get; set; } = new();
    /// <summary>A positive goal: time each day for what matters (« lecture », « code »…). Empty = none.</summary>
    public string GoalName { get; set; } = string.Empty;
    public int GoalMinutes { get; set; }
    /// <summary>Apps whose time counts toward the goal, as the screen time names them.</summary>
    public List<string> GoalApps { get; set; } = new();
    /// <summary>Finished Pomodoro focus periods count too.</summary>
    public bool GoalFocus { get; set; }

    public bool HasGoal => GoalMinutes > 0 && (GoalApps.Count > 0 || GoalFocus);

    /// <summary>Time given to the goal on that day.</summary>
    public TimeSpan GoalDoneOn(DateTime day) =>
        ScreenTime.TimeOn(day, GoalApps) + (GoalFocus ? TimeSpan.FromMinutes(Pomodoro.MinutesOn(day)) : TimeSpan.Zero);
    /// <summary>A small counter above the clock while a Pomodoro or a block runs.</summary>
    public bool ClockWidget { get; set; }
    /// <summary>Emergency unlock: a sentence to copy out by hand instead of the bare code.</summary>
    public bool UnlockPhrase { get; set; }
    /// <summary>The soundscape of the scene: never, during focus periods, or while Tarkyz is on screen.</summary>
    public AmbienceMode Ambience { get; set; }
    /// <summary>Volume of the soundscape and the bells, from 0 to 100.</summary>
    public int SoundVolume { get; set; } = 50;
    /// <summary>Last day (yyyy-MM-dd) the "target reached" notice was shown.</summary>
    public string? NoticeDay { get; set; }

    public static readonly (string Key, string Label, string Short)[] AllGoals =
    {
        ("study", "réviser, étudier", "étudier"),
        ("work", "mieux travailler", "travailler"),
        ("social", "lâcher les réseaux", "lâcher les réseaux"),
        ("games", "jouer moins", "jouer moins"),
        ("sleep", "mieux dormir", "mieux dormir"),
        ("life", "du temps pour moi", "du temps pour moi")
    };

    public enum Kind { Social, Video, Games, Messages }

    public sealed record Distraction(string Key, string Label, Kind Kind, string? Domain, params string[] Apps);

    public static readonly Distraction[] AllDistractions =
    {
        new("instagram", "Instagram", Kind.Social, "instagram.com"),
        new("tiktok", "TikTok", Kind.Social, "tiktok.com"),
        new("x", "X / Twitter", Kind.Social, "x.com"),
        new("snapchat", "Snapchat", Kind.Social, "snapchat.com"),
        new("facebook", "Facebook", Kind.Social, "facebook.com"),
        new("reddit", "Reddit", Kind.Social, "reddit.com"),
        new("youtube", "YouTube", Kind.Video, "youtube.com"),
        new("twitch", "Twitch", Kind.Video, "twitch.tv"),
        new("netflix", "Netflix", Kind.Video, "netflix.com"),
        new("prime", "Prime Video", Kind.Video, "primevideo.com"),
        new("discord", "Discord", Kind.Messages, "discord.com", "discord.exe"),
        new("whatsapp", "WhatsApp", Kind.Messages, "whatsapp.com", "WhatsApp.exe"),
        new("steam", "Steam", Kind.Games, null, "steam.exe"),
        new("epic", "Epic Games", Kind.Games, null, "EpicGamesLauncher.exe"),
        new("fortnite", "Fortnite", Kind.Games, null, "FortniteClient-Win64-Shipping.exe"),
        new("lol", "League of Legends", Kind.Games, null, "LeagueClient.exe", "League of Legends.exe"),
        new("valorant", "Valorant", Kind.Games, null, "VALORANT-Win64-Shipping.exe"),
        new("roblox", "Roblox", Kind.Games, null, "RobloxPlayerBeta.exe"),
        new("minecraft", "Minecraft", Kind.Games, null, "MinecraftLauncher.exe")
    };

    public const string FocusRuleName = "Focus";

    // ---------- suggested rules ----------

    /// <summary>A rule worth proposing, and why.</summary>
    public sealed record Proposal(BlockRule Rule, string Why);

    /// <summary>Rules that fit the answers. None is strict: that stays the user's own choice.</summary>
    public List<Proposal> SuggestRules()
    {
        var weekdays = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday };
        var everyDay = Enum.GetValues<DayOfWeek>();
        var all = Picked(_ => true, "instagram", "tiktok", "youtube");

        var found = new List<Proposal>
        {
            Make(FocusRuleName, "Sans horaire : elle s'active quand tu lances un Pomodoro.", all, null, 0, 0)
        };
        if (Goals.Contains("study"))
            found.Add(Make("Révisions", "Du lundi au vendredi, de 17 h à 19 h.", all, weekdays, 17, 19));
        if (Goals.Contains("work"))
            found.Add(Make("Au travail", "Du lundi au vendredi, de 9 h à 12 h.", all, weekdays, 9, 12));
        if (Goals.Contains("social"))
            found.Add(Make("Matin sans réseaux", "Tous les jours, de 7 h à midi.",
                Picked(d => d.Kind == Kind.Social, "instagram", "tiktok", "x", "facebook"), everyDay, 7, 12));
        if (Goals.Contains("games"))
            found.Add(Make("Jeux après 18 h", "Du lundi au vendredi, pas de jeux de 8 h à 18 h.",
                Picked(d => d.Kind == Kind.Games, "steam", "epic", "roblox"), weekdays, 8, 18));
        if (Goals.Contains("games"))
        {
            var dose = Make("Une heure de jeux", "Une heure par jour en tout, puis les jeux se ferment jusqu'à minuit.",
                Picked(d => d.Kind == Kind.Games, "steam", "epic", "roblox"), null, 0, 0);
            dose.Rule.DailyLimitMinutes = 60;
            found.Add(dose);
        }
        if (Goals.Contains("sleep"))
            found.Add(Make("Nuit calme", "Tous les soirs, de 22 h 30 à 7 h.", all, everyDay, 22.5, 7));
        if (Goals.Contains("life"))
            found.Add(Make("Soirée pour moi", "Tous les jours, de 19 h à 21 h.", all, everyDay, 19, 21));
        return found;
    }

    /// <summary>The same rules whatever the goals, for the rule editor. Not the Focus one: it needs the Pomodoro.</summary>
    public List<Proposal> ReadyMadeRules()
    {
        var everything = Copy();
        everything.Goals = AllGoals.Select(g => g.Key).ToList();
        return everything.SuggestRules().Skip(1).ToList();
    }

    /// <summary>The chosen distractions of a kind, or sensible ones when none was chosen.</summary>
    private List<Distraction> Picked(Func<Distraction, bool> wanted, params string[] otherwise)
    {
        var picked = AllDistractions.Where(d => wanted(d) && Distractions.Contains(d.Key)).ToList();
        return picked.Count > 0 ? picked : AllDistractions.Where(d => otherwise.Contains(d.Key)).ToList();
    }

    private static Proposal Make(string name, string why, List<Distraction> what, DayOfWeek[]? days, double start, double end) =>
        new(new BlockRule
        {
            Name = Lang.T(name),
            BlockedDomains = what.Where(d => d.Domain != null).Select(d => d.Domain!).ToList(),
            BlockedApps = what.SelectMany(d => d.Apps).ToList(),
            Schedule = days == null ? null : new Schedule
            {
                Days = days.ToList(),
                StartTime = TimeSpan.FromHours(start),
                EndTime = TimeSpan.FromHours(end)
            }
        }, Lang.T(why));

    // ---------- storage ----------

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tarkyz", "profile.json");

    public static Profile Current { get; private set; } = new();

    /// <summary>True until the questions have been answered or skipped.</summary>
    public static bool IsFirstLaunch { get; private set; } = true;

    public static event Action? Changed;

    public static void Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            IsFirstLaunch = false;
            Current = JsonSerializer.Deserialize<Profile>(SharedFile.ReadAllText(FilePath)) ?? new Profile();
        }
        catch
        {
            // Unreadable: carry on without a profile, « mon profil » can fill it again.
        }
    }

    public static void Save(Profile profile)
    {
        Current = profile;
        IsFirstLaunch = false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            SharedFile.WriteAllText(FilePath, JsonSerializer.Serialize(profile));
        }
        catch
        {
            // Not saved: the questions come back at the next launch.
        }
        Changed?.Invoke();
    }

    public Profile Copy() => JsonSerializer.Deserialize<Profile>(JsonSerializer.Serialize(this))!;

    public string GoalsText() =>
        string.Join(" · ", AllGoals.Where(g => Goals.Contains(g.Key)).Select(g => Lang.T(g.Short)));

    public string Greeting()
    {
        var hello = Lang.T(DateTime.Now.Hour is >= 18 or < 5 ? "bonsoir" : "bonjour");
        return Name.Length == 0 ? hello : $"{hello}, {Name}";
    }
}

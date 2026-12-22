using System.Text;
using Tarkyz.Core.Blocking;
using Tarkyz.Core.Ipc;
using Tarkyz.Core.Models;
using Tarkyz.Core.Storage;
using Tarkyz.Core.Strict;
using Tarkyz.Core.Updates;
using Xunit;

namespace Tarkyz.Tests;

/// <summary>Everything here works in a temporary folder: the real hosts file and the real rules are never touched.</summary>
public abstract class InFolder : IDisposable
{
    protected string Folder { get; } = Directory.CreateTempSubdirectory("tarkyz-tests-").FullName;

    public void Dispose() => Directory.Delete(Folder, recursive: true);
}

public class DomainNameTests
{
    [Theory]
    [InlineData("https://www.YouTube.com/watch?v=1", "youtube.com")]
    [InlineData("youtube.com:443", "youtube.com")]
    [InlineData(" x.com ", "x.com")]
    [InlineData("t.co", "t.co")]
    [InlineData("café.fr", "xn--caf-dma.fr")]
    public void Usable(string typed, string expected) => Assert.Equal(expected, DomainName.Clean(typed));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("youtube")]
    [InlineData("a.com\n127.0.0.1 b.com")]
    [InlineData("a.com 127.0.0.1")]
    [InlineData("a.com\tb.com")]
    [InlineData("-a.com")]
    [InlineData("192.168.1.1")]
    [InlineData("update.microsoft.com")]
    [InlineData("windowsupdate.com")]
    [InlineData("kaspersky.com")]
    public void Refused(string? typed) => Assert.Null(DomainName.Clean(typed));

    [Fact]
    public void ANameThatMerelyEndsTheSameIsNotProtected() => Assert.Equal("notmicrosoft.com", DomainName.Clean("notmicrosoft.com"));

    [Theory]
    [InlineData("https://teams.microsoft.com/l/x", "teams.microsoft.com")]
    [InlineData("login.microsoftonline.com", "login.microsoftonline.com")]
    [InlineData("http://localhost:8080/", "localhost")]
    [InlineData("192.168.1.10", "192.168.1.10")]
    [InlineData("moodle.univ.fr", "moodle.univ.fr")]
    public void AnAllowlistTakesWhatItNeeds(string typed, string expected) => Assert.Equal(expected, DomainName.CleanAllowed(typed));

    [Theory]
    [InlineData(null)]
    [InlineData("moodle")]
    [InlineData("999.1.1.1")]
    [InlineData("a.com\n127.0.0.1 b.com")]
    [InlineData("a.com 127.0.0.1")]
    public void AnAllowlistStillRefusesNonsense(string? typed) => Assert.Null(DomainName.CleanAllowed(typed));

    [Fact]
    public void EveryPopularSiteCanBeBlocked()
    {
        foreach (var site in SiteCatalog.Popular) Assert.Equal(site.Domain, DomainName.Clean(site.Domain));
    }
}

public class SiteCatalogTests
{
    [Fact]
    public void EachSiteGetsItsCommonSubdomains()
    {
        var names = SiteCatalog.HostNames(new[] { "exemple.fr" }).ToList();
        Assert.Equal("exemple.fr", names[0]);
        foreach (var sub in SiteCatalog.CommonSubdomains) Assert.Contains($"{sub}.exemple.fr", names);
    }

    [Fact]
    public void ASubdomainOfAnotherBlockedSiteGetsNoneOfItsOwn()
    {
        var names = SiteCatalog.HostNames(new[] { "youtube.com", "music.youtube.com" }).ToList();
        Assert.Contains("music.youtube.com", names);
        Assert.DoesNotContain("www.music.youtube.com", names);
        Assert.Equal(names.Count, names.Distinct().Count());
    }

    [Fact]
    public void ABlockedSubdomainAloneStillGetsItsOwn()
    {
        // Seul « old.reddit.com » est bloqué : « www.old.reddit.com » aussi, mais pas « reddit.com ».
        var names = SiteCatalog.HostNames(new[] { "old.reddit.com" }).ToList();
        Assert.Contains("www.old.reddit.com", names);
        Assert.DoesNotContain("reddit.com", names);
    }

    [Theory]
    [InlineData("old.reddit.com", "reddit.com", true)]
    [InlineData("a.b.reddit.com", "reddit.com", true)]
    [InlineData("reddit.com", "reddit.com", false)]
    [InlineData("notreddit.com", "reddit.com", false)]
    public void Under(string host, string domain, bool expected) => Assert.Equal(expected, SiteCatalog.IsUnder(host, domain));

    [Theory]
    [InlineData("music.youtube.com", "YouTube")]
    [InlineData("old.reddit.com", "Reddit")]
    [InlineData("i.redd.it", "Reddit")]
    [InlineData("exemple.fr", "exemple.fr")]
    public void SubdomainsKeepTheSitesName(string domain, string name) => Assert.Equal(name, SiteCatalog.NameOf(domain));

    [Fact]
    public void EveryAddressOfAPopularSiteCanBeBlocked()
    {
        foreach (var site in SiteCatalog.Popular)
        foreach (var domain in SiteCatalog.Expand(site.Domain))
            Assert.Equal(domain, DomainName.Clean(domain));
    }
}

public class RuleGuardTests
{
    [Theory]
    [InlineData("steam.exe", "steam.exe")]
    [InlineData(@"C:\Jeux\Steam.exe", "Steam.exe")]
    [InlineData("\"discord\"", "discord.exe")]
    public void Apps(string typed, string expected) => Assert.Equal(expected, RuleGuard.CleanApp(typed));

    [Theory]
    [InlineData("explorer.exe")]
    [InlineData(@"C:\x\LSASS.EXE")]
    [InlineData("MsMpEng")]
    [InlineData("taskmgr.exe")]
    [InlineData("Tarkyz.exe")]
    [InlineData("a|b.exe")]
    [InlineData(".exe")]
    [InlineData("")]
    public void AppsThatCannotBeBlocked(string typed) => Assert.Null(RuleGuard.CleanApp(typed));

    [Fact]
    public void ANonsenseRuleIsFixed()
    {
        var rule = RuleGuard.Clean(new BlockRule
        {
            Name = "\n\t ",
            BlockedApps = null!,
            BlockedDomains = new List<string> { "x.com", "X.com", "nope" },
            DailyLimitMinutes = -5,
            UsedSeconds = 1e9,
            Schedule = new Schedule { Days = new List<DayOfWeek> { (DayOfWeek)42 } }
        });

        Assert.False(string.IsNullOrWhiteSpace(rule.Name));
        Assert.Empty(rule.BlockedApps);
        Assert.Equal(new[] { "x.com" }, rule.BlockedDomains);
        Assert.Null(rule.DailyLimitMinutes);
        Assert.Equal(0, rule.UsedSeconds);
        Assert.Null(rule.Schedule);
    }
}

public class UnlockPhraseTests
{
    [Fact]
    public void TheSentenceNeverShowsTheCodeAndStaysTheSame()
    {
        var phrase = UnlockPhrase.For("482193", english: false);
        Assert.DoesNotContain(phrase, char.IsDigit);
        Assert.Equal(phrase, UnlockPhrase.For("482193", english: false));
        Assert.DoesNotContain(UnlockPhrase.For("482193", english: true), char.IsDigit);
    }

    [Fact]
    public void CaseSpacesApostrophesAndAccentsDoNotCount()
    {
        var phrase = UnlockPhrase.For("000007", english: false);
        var sloppy = phrase.ToUpperInvariant().Replace("'", "’").Replace("é", "e").Replace(" ", "  ");
        Assert.True(UnlockPhrase.Matches(sloppy, phrase));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("000007")]
    public void TheCodeAloneIsNotEnough(string? typed) =>
        Assert.False(UnlockPhrase.Matches(typed, UnlockPhrase.For("000007", english: false)));

    [Fact]
    public void AnUnfinishedSentenceFails()
    {
        var phrase = UnlockPhrase.For("123456", english: false);
        Assert.False(UnlockPhrase.Matches(phrase[..^3], phrase));
    }
}

public class ScheduleTests
{
    private static readonly DateTime Monday = new(2026, 1, 5);

    [Theory]
    [InlineData(9, true)]
    [InlineData(17.9, true)]
    [InlineData(18, false)]
    [InlineData(8.9, false)]
    public void Day(double hour, bool active) =>
        Assert.Equal(active, Make(9, 18).IsActiveAt(Monday.AddHours(hour)));

    [Theory]
    [InlineData(23, true)]
    [InlineData(24 + 5, true)]   // the morning after
    [InlineData(24 + 6, false)]
    [InlineData(5, false)]       // Monday morning belongs to Sunday's night
    [InlineData(24 + 23, false)]
    public void Night(double hour, bool active) =>
        Assert.Equal(active, Make(22, 6).IsActiveAt(Monday.AddHours(hour)));

    [Theory]
    [InlineData(0, true)]
    [InlineData(23.99, true)]
    [InlineData(24, false)]      // Tuesday is not chosen
    [InlineData(-0.01, false)]
    public void WholeDay(double hour, bool active) =>
        Assert.Equal(active, Make(0, 0).IsActiveAt(Monday.AddHours(hour)));

    [Fact]
    public void EveryDayAllDayNeverEnds()
    {
        var always = new Schedule { Days = Enum.GetValues<DayOfWeek>().ToList(), StartTime = TimeSpan.Zero, EndTime = TimeSpan.Zero };
        Assert.True(always.IsAlways);
        var rule = new BlockRule { Schedule = always, AllowedDomains = new() { "wikipedia.org" } };
        Assert.True(RuleEngine.IsActiveNow(rule));
        Assert.Null(RuleEngine.ActiveUntil(rule));
        Assert.NotNull(RuleGuard.Clean(rule).Schedule);
    }

    [Fact]
    public void AWholeDayEndsAtTheFirstMidnightNotChosen()
    {
        var today = Clock.Now.DayOfWeek;
        var rule = new BlockRule
        {
            Schedule = new Schedule { Days = new() { today, (DayOfWeek)(((int)today + 1) % 7) }, StartTime = TimeSpan.Zero, EndTime = TimeSpan.Zero }
        };
        Assert.Equal(Clock.Now.Date.AddDays(2), RuleEngine.ActiveUntil(rule));
    }

    private static Schedule Make(int from, int to) => new()
    {
        Days = new List<DayOfWeek> { DayOfWeek.Monday },
        StartTime = TimeSpan.FromHours(from),
        EndTime = TimeSpan.FromHours(to)
    };
}

public class HostsFileTests : InFolder
{
    private string HostsPath => Path.Combine(Folder, "hosts");

    [Fact]
    public void BlocksThenGivesTheFileBackAsItWas()
    {
        var original = Encoding.Latin1.GetBytes("# é à ü\r\n10.0.0.1\tnas\r\n");
        File.WriteAllBytes(HostsPath, original);
        var blocker = new HostsFileBlocker(HostsPath);

        blocker.ApplyBlockedDomains(new[] { "reddit.com" });
        var blocked = File.ReadAllText(HostsPath, Encoding.Latin1);
        Assert.Contains("127.0.0.1\treddit.com", blocked);
        Assert.Contains("127.0.0.1\twww.reddit.com", blocked);
        Assert.Contains("10.0.0.1\tnas", blocked);

        blocker.ApplyBlockedDomains(Array.Empty<string>());
        Assert.Equal(original, File.ReadAllBytes(HostsPath));
    }

    [Fact]
    public void CommonSubdomainsAreBlockedToo()
    {
        File.WriteAllText(HostsPath, "# vide\r\n");
        new HostsFileBlocker(HostsPath).ApplyBlockedDomains(new[] { "reddit.com", "exemple.fr" });
        var lines = File.ReadAllLines(HostsPath);

        foreach (var host in new[]
        {
            "reddit.com", "www.reddit.com", "old.reddit.com", "new.reddit.com", "m.reddit.com", "np.reddit.com",
            "redd.it", "i.redd.it", "exemple.fr", "www.exemple.fr", "m.exemple.fr", "mobile.exemple.fr", "web.exemple.fr"
        })
        {
            Assert.Contains($"127.0.0.1\t{host}", lines);
            Assert.Contains($"::1\t{host}", lines);
        }
        Assert.Equal(lines.Length, lines.Distinct().Count());
    }

    [Fact]
    public void YouTubeMusicIsBlockedWithYouTube()
    {
        File.WriteAllText(HostsPath, "# vide\r\n");
        new HostsFileBlocker(HostsPath).ApplyBlockedDomains(new[] { "youtube.com" });
        var lines = File.ReadAllLines(HostsPath);
        Assert.Contains("127.0.0.1\tmusic.youtube.com", lines);
        Assert.Contains("127.0.0.1\twww.youtube.com", lines);
        Assert.Contains("127.0.0.1\tm.youtu.be", lines);
    }

    [Fact]
    public void NothingUnexpectedGetsInTheFile()
    {
        File.WriteAllText(HostsPath, "# vide\r\n");
        new HostsFileBlocker(HostsPath).ApplyBlockedDomains(new[] { "a.com\n6.6.6.6 bank.com", "update.microsoft.com" });
        Assert.Equal("# vide\r\n", File.ReadAllText(HostsPath));
    }

    [Fact]
    public void ADamagedBlockDoesNotTakeTheUsersLinesWithIt()
    {
        File.WriteAllText(HostsPath,
            "# >>> Tarkyz managed block (do not edit by hand) >>>\r\n127.0.0.1\treddit.com\r\n10.0.0.1 nas\r\n");
        new HostsFileBlocker(HostsPath).ApplyBlockedDomains(Array.Empty<string>());
        Assert.Equal("10.0.0.1 nas\r\n", File.ReadAllText(HostsPath));
    }

    [Fact]
    public void WorksOnAReadOnlyFile()
    {
        File.WriteAllText(HostsPath, "# vide\r\n");
        File.SetAttributes(HostsPath, FileAttributes.ReadOnly);
        new HostsFileBlocker(HostsPath).ApplyBlockedDomains(new[] { "reddit.com" });
        Assert.Contains("reddit.com", File.ReadAllText(HostsPath));
        File.SetAttributes(HostsPath, FileAttributes.Normal);
    }
}

public class RuleStoreTests : InFolder
{
    [Fact]
    public void ADamagedFileFallsBackToThePreviousOne()
    {
        var store = new RuleStore(Folder);
        store.SaveRules(new List<BlockRule> { new() { Name = "une" } });
        store.SaveRules(new List<BlockRule> { new() { Name = "deux" } });
        File.WriteAllText(Path.Combine(Folder, "rules.json"), "[{\"Na");

        Assert.Equal("une", Assert.Single(new RuleStore(Folder).LoadRules()).Name);
    }

    [Fact]
    public void AnEmptyFolderHasNoRules() => Assert.Empty(new RuleStore(Folder).LoadRules());
}

public class RuleEngineTests : InFolder
{
    private readonly RuleStore _store;
    private readonly RuleEngine _engine;

    public RuleEngineTests()
    {
        _store = new RuleStore(Folder);
        _engine = new RuleEngine(_store);
    }

    private BlockRule Only => Assert.Single(_engine.GetAll());

    private BlockRule LockedRule()
    {
        var rule = _engine.Create(new BlockRule
        {
            Name = "stricte", StrictMode = true, BlockedApps = new List<string> { "steam.exe" },
            BlockedDomains = new List<string> { "x.com" }
        });
        _engine.StartManualSession(rule.Id, TimeSpan.FromHours(1));
        return Only;
    }

    [Fact]
    public void ALockedRuleCannotBeRemovedOrStopped()
    {
        var rule = LockedRule();
        Assert.Equal(RuleMutationResult.DeniedStrictModeActive, _engine.Delete(rule.Id));
        Assert.Equal(RuleMutationResult.DeniedStrictModeActive, _engine.SetEnabled(rule.Id, false));
        Assert.Equal(RuleMutationResult.DeniedStrictModeActive, _engine.StopManualSession(rule.Id));
        Assert.True(RuleEngine.IsLocked(Only));
    }

    [Fact]
    public void ALockedRuleCannotBeWeakened()
    {
        var rule = LockedRule();
        var ends = rule.ManualSessionEndsUtc;

        _engine.StartManualSession(rule.Id, TimeSpan.FromMinutes(1));
        _engine.Update(new BlockRule
        {
            Id = rule.Id, Name = "autre", StrictMode = false, Enabled = false,
            BlockedApps = new List<string> { "steam.exe", "discord.exe" }, BlockedDomains = new List<string> { "x.com" }
        });

        Assert.True(RuleEngine.IsLocked(Only));
        Assert.Equal(ends, Only.ManualSessionEndsUtc);
        Assert.Equal(2, Only.BlockedApps.Count); // adding is allowed

        rule.BlockedApps = new List<string>();
        Assert.Equal(RuleMutationResult.DeniedStrictModeActive, _engine.Update(rule));
    }

    [Fact]
    public void TheEmergencyExitAlwaysWorks()
    {
        var rule = LockedRule();
        Assert.Equal(RuleMutationResult.Success, _engine.SetEnabled(rule.Id, false, emergencyOverride: true));
        Assert.False(RuleEngine.IsLocked(Only));
    }

    [Fact]
    public void AfterAnEmergencyTheRuleComesBackWhenItsBlockIsOver()
    {
        var rule = LockedRule();
        var ends = rule.ManualSessionEndsUtc!.Value;
        _engine.Lift(rule.Id);

        Assert.False(Only.Enabled);
        Assert.InRange((Only.ResumeUtc!.Value - ends).TotalSeconds, -2, 2);
        _engine.ResumeDue();
        Assert.False(Only.Enabled); // not before

        var rules = _store.LoadRules();
        rules[0].ResumeUtc = DateTime.UtcNow.AddMinutes(-1);
        _store.SaveRules(rules);
        _engine.ResumeDue();
        Assert.True(Only.Enabled);
        Assert.Null(Only.ResumeUtc);
        Assert.False(RuleEngine.IsActiveNow(Only)); // the session it had is over
    }

    [Fact]
    public void APermanentRuleComesBackADayAfterAnEmergency()
    {
        var rule = _engine.Create(new BlockRule
        {
            StrictMode = true, Schedule = new Schedule { Days = Enum.GetValues<DayOfWeek>().ToList(), StartTime = TimeSpan.Zero, EndTime = TimeSpan.Zero }
        });
        Assert.True(RuleEngine.IsLocked(Only));
        _engine.Lift(rule.Id);
        Assert.InRange((Only.ResumeUtc!.Value - DateTime.UtcNow).TotalHours, 23.9, 24.1);
    }

    [Fact]
    public void ARuleTurnedOffByHandStaysOff()
    {
        var rule = _engine.Create(new BlockRule());
        _engine.SetEnabled(rule.Id, false);
        _engine.ResumeDue();
        Assert.False(Only.Enabled);
    }

    [Fact]
    public void EditingARuleNeverTurnsItOnOrOff()
    {
        var rule = LockedRule();
        _engine.Lift(rule.Id);
        var resume = Only.ResumeUtc;
        _engine.Update(new BlockRule { Id = rule.Id, Name = "autre" });
        Assert.False(Only.Enabled);
        Assert.Equal(resume, Only.ResumeUtc);
    }

    [Fact]
    public void ALockedRuleKeepsBlockingAdultSites()
    {
        var rule = LockedRule();
        rule.BlockAdult = true; // adding is allowed
        Assert.Equal(RuleMutationResult.Success, _engine.Update(rule));
        Assert.True(Only.BlockAdult);
        rule.BlockAdult = false;
        Assert.Equal(RuleMutationResult.DeniedStrictModeActive, _engine.Update(rule));
    }

    [Fact]
    public void AdultSitesAreValidAndToldToTheExtension()
    {
        Assert.Equal(AdultSites.Domains.Count, AdultSites.Domains.Distinct().Count());
        foreach (var domain in AdultSites.Domains) Assert.Equal(domain, DomainName.Clean(domain));

        var rule = new BlockRule { Name = "r", BlockAdult = true, ManuallyActive = true };
        Assert.Equal(AdultSites.Domains.Count, BlockedSite.From(new[] { rule }).Count(s => s.Name == BlockedSite.HiddenName));
        Assert.Equal("r", BlockedSite.AdultFrom(new[] { rule })!.Rule);
        rule.ManuallyActive = false;
        Assert.Null(BlockedSite.AdultFrom(new[] { rule }));
        Assert.Empty(BlockedSite.From(new[] { rule }));
    }

    [Fact]
    public void ADiscreetSiteIsBlockedWithoutItsName()
    {
        var rule = LockedRule();
        rule.BlockedDomains = rule.BlockedDomains.Concat(new[] { "youtube.com", "exemple.fr", "fr.pornhub.com" }).ToList();
        rule.HiddenDomains = new() { "youtube.com", "pas-dans-la-regle.fr" };
        Assert.Equal(RuleMutationResult.Success, _engine.Update(rule));
        Assert.Equal(new[] { "youtube.com" }, Only.HiddenDomains);

        var plain = new BlockRule { Name = "autre", BlockedDomains = new() { "youtube.com" }, ManuallyActive = true };
        var sites = BlockedSite.From(new[] { Only, plain });
        Assert.Equal(BlockedSite.HiddenName, sites.Single(s => s.Domain == "youtube.com").Name);
        Assert.Equal(BlockedSite.HiddenName, sites.Single(s => s.Domain == "youtu.be").Name);
        Assert.Equal(BlockedSite.HiddenName, sites.Single(s => s.Domain == "fr.pornhub.com").Name);
        Assert.Equal("exemple.fr", sites.Single(s => s.Domain == "exemple.fr").Name);
    }

    [Fact]
    public void ANewRuleCannotComeWithASessionOrAChosenId()
    {
        var rule = _engine.Create(new BlockRule { Id = "moi", ManuallyActive = true });
        Assert.NotEqual("moi", rule.Id);
        Assert.False(RuleEngine.IsActiveNow(Only));
    }

    [Fact]
    public void ASessionNeverLastsMoreThanADay()
    {
        var rule = _engine.Create(new BlockRule());
        _engine.StartManualSession(rule.Id, TimeSpan.FromDays(3000));
        Assert.True(Only.ManualSessionEndsUtc <= DateTime.UtcNow.AddHours(25));
    }

    [Fact]
    public void ThereIsALimitToTheNumberOfRules()
    {
        _store.SaveRules(Enumerable.Range(0, RuleGuard.MaxRules).Select(_ => new BlockRule()).ToList());
        Assert.Throws<InvalidOperationException>(() => _engine.Create(new BlockRule()));
    }

    [Fact]
    public void TheDailyLimitBlocksOnceUsedUp()
    {
        _engine.Create(new BlockRule { BlockedApps = new List<string> { "steam.exe" }, DailyLimitMinutes = 1 });
        _engine.AddUsage(new[] { "STEAM.exe" }, 30);
        Assert.False(RuleEngine.IsActiveNow(Only));
        _engine.AddUsage(new[] { "steam.exe" }, 31);
        Assert.True(RuleEngine.IsActiveNow(Only));
    }

    [Fact]
    public void ALockedExamCanCloseSitesButNotOpenMore()
    {
        var rule = _engine.Create(new BlockRule { Name = "partiel", StrictMode = true, AllowedDomains = new List<string> { "moodle.org", "wikipedia.org" } });
        _engine.StartManualSession(rule.Id, TimeSpan.FromHours(1));
        BlockRule Edit(params string[] allowed) => new() { Id = rule.Id, Name = "partiel", StrictMode = true, AllowedDomains = allowed.ToList() };

        Assert.Equal(RuleMutationResult.DeniedStrictModeActive, _engine.Update(Edit("moodle.org", "wikipedia.org", "youtube.com")));
        Assert.Equal(RuleMutationResult.DeniedStrictModeActive, _engine.Update(Edit()));
        Assert.Equal(RuleMutationResult.Success, _engine.Update(Edit("moodle.org")));
        Assert.Equal(new[] { "moodle.org" }, Only.AllowedDomains);
        Assert.True(Only.IsExam);
    }

    [Fact]
    public void TimeOnASiteCountsTowardsItsLimit()
    {
        _engine.Create(new BlockRule { BlockedDomains = new List<string> { "youtube.com" }, DailyLimitMinutes = 1 });
        _engine.AddSiteUsage("music.youtube.com", 30);
        _engine.AddSiteUsage("youtu.be", 20);
        _engine.AddSiteUsage("notyoutube.com", 500);
        _engine.AddSiteUsage("pas un site", 500);
        Assert.Equal(50, Only.UsedToday().TotalSeconds);
        Assert.False(RuleEngine.IsActiveNow(Only));
        _engine.AddSiteUsage("YOUTUBE.com", 10);
        Assert.True(RuleEngine.IsActiveNow(Only));
    }
}

public class EmergencyTests : InFolder
{
    [Fact]
    public void TheCodeOnlyWorksAfterTheWait()
    {
        var emergency = new EmergencyManager(new RuleStore(Folder));
        emergency.RequestUnlock("r", new EmergencySettings(), out var unlock);
        Assert.Equal(EmergencyConfirmResult.NotReady, emergency.ConfirmUnlock("r", unlock!.Code));
    }

    [Fact]
    public void TheCodeWorksOnceADay()
    {
        var emergency = new EmergencyManager(new RuleStore(Folder));
        var settings = new EmergencySettings { WaitBeforeCodeReveal = TimeSpan.Zero };

        Assert.Equal(EmergencyRequestResult.Started, emergency.RequestUnlock("r", settings, out var unlock));
        Assert.Equal(EmergencyConfirmResult.WrongCode, emergency.ConfirmUnlock("r", "x"));
        Assert.Equal(EmergencyConfirmResult.Success, emergency.ConfirmUnlock("r", unlock!.Code));
        Assert.Equal(EmergencyRequestResult.DailyLimitReached, emergency.RequestUnlock("r", settings, out _));
    }

    [Fact]
    public void AnOldCodeNoLongerWorks()
    {
        var store = new RuleStore(Folder);
        store.SaveEmergencyHistory(new List<EmergencyUnlock>
        {
            new() { RuleId = "r", Code = "123456", RequestedUtc = DateTime.UtcNow.AddHours(-3), CodeAvailableUtc = DateTime.UtcNow.AddHours(-2) }
        });
        Assert.Equal(EmergencyConfirmResult.NoPendingRequest, new EmergencyManager(store).ConfirmUnlock("r", "123456"));
    }
}

public class BlockedSiteTests
{
    private static BlockRule Session(string name, DateTime? ends, params string[] domains) => new()
    {
        Name = name, BlockedDomains = domains.ToList(), ManuallyActive = true, ManualSessionEndsUtc = ends
    };

    [Fact]
    public void OtherAddressesOfASiteKeepItsName()
    {
        var sites = BlockedSite.From(new[] { Session("Focus", null, "youtube.com", "exemple.fr") });
        Assert.Equal("YouTube", sites.Single(s => s.Domain == "youtu.be").Name);
        Assert.Equal("exemple.fr", sites.Single(s => s.Domain == "exemple.fr").Name);
    }

    [Fact]
    public void TheLongestRuleIsNamedAndOnlyOnce()
    {
        var soon = DateTime.UtcNow.AddMinutes(10);
        var later = DateTime.UtcNow.AddMinutes(50);
        var site = Assert.Single(BlockedSite.From(new[]
        {
            Session("courte", soon, "reddit.com"), Session("longue", later, "reddit.com"),
        }), s => s.Domain == "reddit.com");
        Assert.Equal("longue", site.Rule);
        Assert.Equal(later, site.UntilUtc!.Value, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void InactiveRulesAndProtectedSitesAreLeftOut()
    {
        var over = Session("finie", DateTime.UtcNow.AddMinutes(-1), "reddit.com");
        Assert.Empty(BlockedSite.From(new[] { over, Session("non", null, "microsoft.com") }));
    }

    [Fact]
    public void ASpentDailyLimitLastsUntilMidnight()
    {
        var rule = new BlockRule { DailyLimitMinutes = 1, UsedSeconds = 60, UsedDay = BlockRule.TodayKey() };
        Assert.Equal(Clock.Now.Date.AddDays(1), RuleEngine.ActiveUntil(rule));
        Assert.Equal(1, BlockedSite.From(new[] { new BlockRule { Name = "r", BlockedDomains = new() { "x.com" }, DailyLimitMinutes = 1, UsedSeconds = 60, UsedDay = BlockRule.TodayKey() } }).Single(s => s.Domain == "x.com").LimitMinutes);
    }

    [Fact]
    public void OnlyOpenSitesWithALimitAreCounted()
    {
        var limited = new BlockRule { Name = "écrans", BlockedDomains = new() { "youtube.com" }, DailyLimitMinutes = 30, UsedSeconds = 120, UsedDay = BlockRule.TodayKey() };
        var spent = new BlockRule { Name = "finie", BlockedDomains = new() { "reddit.com" }, DailyLimitMinutes = 1, UsedSeconds = 60, UsedDay = BlockRule.TodayKey() };
        var plain = new BlockRule { Name = "simple", BlockedDomains = new() { "x.com" } };
        var sites = LimitedSite.From(new[] { limited, spent, plain });
        Assert.Contains(sites, s => s.Domain == "youtu.be" && s.Name == "YouTube");
        var youtube = Assert.Single(sites, s => s.Domain == "youtube.com");
        Assert.Equal((30, 120d, "écrans"), (youtube.LimitMinutes, youtube.UsedSeconds, youtube.Rule));
        Assert.DoesNotContain(sites, s => s.Domain is "reddit.com" or "x.com");
    }
}

public class ExamModeTests
{
    private static BlockRule Exam(string name, params string[] allowed) => new()
    {
        Name = name, AllowedDomains = allowed.ToList(), ManuallyActive = true
    };

    [Fact]
    public void NoActiveExamMeansNoExam()
    {
        Assert.Null(ExamMode.From(new[] { new BlockRule { BlockedDomains = new() { "x.com" }, ManuallyActive = true } }));
        Assert.Null(ExamMode.From(new[] { new BlockRule { AllowedDomains = new() { "moodle.org" } } }));
    }

    [Fact]
    public void AnExamKeepsItsSitesWithTheirOtherAddresses()
    {
        var exam = ExamMode.From(new[] { Exam("partiel", "youtube.com", "moodle.org") })!;
        Assert.Equal("partiel", exam.Rule);
        Assert.Contains("youtu.be", exam.Allowed);
        Assert.Contains("moodle.org", exam.Allowed);
    }

    [Fact]
    public void TwoExamsOnlyKeepTheSitesTheyShare()
    {
        var exam = ExamMode.From(new[] { Exam("a", "moodle.org", "wikipedia.org"), Exam("b", "wikipedia.org") })!;
        Assert.Equal(new[] { "wikipedia.org" }, exam.Allowed);
    }

    [Fact]
    public void OnlyBrowsersWithoutTheExtensionAreClosed()
    {
        var open = new Dictionary<string, long> { ["msedge.exe"] = 0, ["chrome.exe"] = 0, ["firefox.exe"] = 50_000, ["steam.exe"] = 0 };
        var heard = new Dictionary<string, long> { ["msedge.exe"] = 55_000 };
        // Edge has spoken lately, Firefox just opened, Steam is not a browser.
        Assert.Equal(new[] { "chrome.exe" }, ExamMode.BrowsersToClose(open, heard, 60_000));
        Assert.Equal(new[] { "msedge.exe", "chrome.exe", "firefox.exe" }, ExamMode.BrowsersToClose(open, heard, 80_000));
    }
}

public class ReleaseTests
{
    private const string Page = "https://github.com/Zoulfiqar/Tarkyz/releases/tag/";

    [Theory]
    [InlineData("v0.3", "0.3.0", "0.3")]
    [InlineData("v1.20.4", "1.20.4", "1.20.4")]
    public void APublishedVersionIsRecognised(string tag, string version, string name)
    {
        var found = Release.FromRedirect(new Uri(Page + tag));
        Assert.Equal(new Version(version), found);
        Assert.Equal(name, Release.Name(found!));
        Assert.Equal(Page + tag, Release.PageOf(found!));
    }

    [Theory]
    [InlineData("https://github.com/Zoulfiqar/Tarkyz/releases")]
    [InlineData("https://github.com/quelquun/Tarkyz/releases/tag/v9.9")]
    [InlineData("http://github.com/Zoulfiqar/Tarkyz/releases/tag/v9.9")]
    [InlineData(Page + "v9.9/../x")]
    [InlineData(Page + "v9.9-beta")]
    [InlineData(Page + "v99999.0")]
    public void AnythingElseIsNot(string address) => Assert.Null(Release.FromRedirect(new Uri(address)));

    [Fact]
    public void TheInstalledVersionComparesWell() =>
        Assert.Equal(new Version(0, 3, 0), Release.Simplify(new Version("0.3.0.0")));
}

public class PipeTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task AMessageComesBackTheSame()
    {
        var stream = new MemoryStream();
        await PipeFraming.WriteMessageAsync(stream, new IpcMessage { Command = IpcCommand.DeleteRule, RuleId = "é" }, None);
        stream.Position = 0;
        var read = await PipeFraming.ReadMessageAsync(stream, 1000, None);
        Assert.Equal(IpcCommand.DeleteRule, read!.Command);
        Assert.Equal("é", read.RuleId);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(int.MaxValue)]
    public async Task AMessageOfAnAbsurdSizeIsRefused(int size) =>
        Assert.Null(await PipeFraming.ReadMessageAsync(new MemoryStream(BitConverter.GetBytes(size)), 1000, None));

    [Fact]
    public async Task TheServerAnswersItsAppAndSurvivesNonsense()
    {
        var name = "tarkyz-tests-" + Guid.NewGuid().ToString("N");
        using var stop = new CancellationTokenSource();
        var server = new PipeServer(name, m => m.RuleId == "boum"
                ? throw new InvalidOperationException()
                : Task.FromResult(new IpcMessage { Command = m.Command, Success = true, RuleId = m.RuleId }),
            processId => processId == Environment.ProcessId).RunAsync(stop.Token);

        var client = new PipeClient(name);
        Assert.False((await client.SendAsync(new IpcMessage { RuleId = "boum" })).Success);

        await using (var rude = new System.IO.Pipes.NamedPipeClientStream(".", name, System.IO.Pipes.PipeDirection.InOut))
        {
            await rude.ConnectAsync(5000);
            await rude.WriteAsync(new byte[] { 5, 0, 0, 0, 1, 2, 3, 4, 5 });
        }

        var answer = await client.SendAsync(new IpcMessage { Command = IpcCommand.Ping, RuleId = "ici" });
        Assert.True(answer.Success);
        Assert.Equal("ici", answer.RuleId);

        stop.Cancel();
        await server;
    }

    [Fact]
    public async Task OtherProgramsGetNoAnswer()
    {
        var name = "tarkyz-tests-" + Guid.NewGuid().ToString("N");
        using var stop = new CancellationTokenSource();
        var asked = false;
        var server = new PipeServer(name, m => { asked = true; return Task.FromResult(m); }, _ => false).RunAsync(stop.Token);

        Assert.False((await new PipeClient(name, 2000).SendAsync(new IpcMessage())).Success);
        Assert.False(asked);

        stop.Cancel();
        await server;
    }

    [Fact]
    public async Task WithoutAServerTheAppIsTold() =>
        Assert.Equal("ServiceUnavailable", (await new PipeClient("tarkyz-nulle-part", 300).SendAsync(new IpcMessage())).ResultCode);
}

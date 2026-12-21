using Tarkyz.Core.Blocking;
using Tarkyz.Core.Ipc;
using Tarkyz.Core.Models;
using Tarkyz.Core.Storage;
using Tarkyz.Core.Strict;
using Tarkyz.Service;
using Xunit;

namespace Tarkyz.Tests;

/// <summary>What ProcessWatcher decides, tick by tick, without starting or killing any real program.</summary>
public class ProcessWatcherTests
{
    private const long Minute = 60_000;

    private readonly ClosingTimers _timers = new(ProcessWatcher.WarningDelay);

    private static HashSet<string> Blocked(params string[] apps) => ProcessWatcher.BlockList(apps);

    [Fact]
    public void AnAppLaunchedWhileBlockedIsClosedAtOnce()
    {
        _timers.Tick(Blocked("steam.exe"), Array.Empty<string>(), now: 0);

        Assert.True(_timers.KillsOnLaunch("steam.exe"));
        var (warned, kill) = _timers.Tick(Blocked("steam.exe"), new[] { "steam.exe" }, now: 2000);
        Assert.Empty(warned);
        Assert.Equal(new[] { "steam.exe" }, kill);
    }

    [Fact]
    public void AnAppAlreadyOpenGetsItsMinuteFirst()
    {
        var (warned, kill) = _timers.Tick(Blocked("steam.exe"), new[] { "steam.exe" }, now: 0);
        Assert.Equal(new[] { "steam.exe" }, warned);
        Assert.Empty(kill);

        (warned, kill) = _timers.Tick(Blocked("steam.exe"), new[] { "steam.exe" }, now: Minute - 1);
        Assert.Empty(warned); // warned once only
        Assert.Empty(kill);

        (_, kill) = _timers.Tick(Blocked("steam.exe"), new[] { "steam.exe" }, now: Minute);
        Assert.Equal(new[] { "steam.exe" }, kill);
        Assert.Empty(_timers.Closing(Minute));
    }

    [Fact]
    public void TheCountdownIsShownRoundedUp()
    {
        _timers.Tick(Blocked("steam.exe"), new[] { "steam.exe" }, now: 0);

        var closing = Assert.Single(_timers.Closing(0));
        Assert.Equal("steam.exe", closing.Exe);
        Assert.Equal(60, closing.SecondsLeft);
        Assert.Equal(60, Assert.Single(_timers.Closing(500)).SecondsLeft);
        Assert.Equal(1, Assert.Single(_timers.Closing(Minute - 999)).SecondsLeft);
        Assert.Equal(0, Assert.Single(_timers.Closing(Minute + 5000)).SecondsLeft);
    }

    [Fact]
    public void DuringTheWarningItsHelperProcessesAreLeftAlone()
    {
        _timers.Tick(Blocked("chrome.exe"), new[] { "chrome.exe" }, now: 0);
        Assert.False(_timers.KillsOnLaunch("chrome.exe"));

        _timers.Tick(Blocked("chrome.exe"), new[] { "chrome.exe" }, now: Minute);
        Assert.True(_timers.KillsOnLaunch("chrome.exe"));
    }

    [Fact]
    public void AnAppNoLongerBlockedIsForgiven()
    {
        _timers.Tick(Blocked("steam.exe"), new[] { "steam.exe" }, now: 0);
        _timers.Tick(Blocked(), Array.Empty<string>(), now: 1000);

        Assert.Empty(_timers.Closing(1000));
        Assert.False(_timers.KillsOnLaunch("steam.exe"));

        // Blocked again later: a new warning, not an instant kill.
        var (warned, kill) = _timers.Tick(Blocked("steam.exe"), new[] { "steam.exe" }, now: 2 * Minute);
        Assert.Equal(new[] { "steam.exe" }, warned);
        Assert.Empty(kill);
    }

    [Fact]
    public void ClosingItDuringTheWarningDoesNotEarnASecondOne()
    {
        _timers.Tick(Blocked("steam.exe"), new[] { "steam.exe" }, now: 0);
        _timers.Tick(Blocked("steam.exe"), Array.Empty<string>(), now: 1000); // the user closed it

        Assert.Empty(_timers.Closing(1000));
        var (warned, kill) = _timers.Tick(Blocked("steam.exe"), new[] { "steam.exe" }, now: 3000);
        Assert.Empty(warned);
        Assert.Equal(new[] { "steam.exe" }, kill);
    }

    [Fact]
    public void AnAppClosedLatelyIsNotWarnedTwice()
    {
        // A browser closed during an allowlist, relaunched, then blocked again after its grace.
        _timers.Tick(Blocked("chrome.exe"), new[] { "chrome.exe" }, now: 0);
        _timers.Tick(Blocked("chrome.exe"), new[] { "chrome.exe" }, now: Minute);
        _timers.Tick(Blocked(), Array.Empty<string>(), now: Minute + 1000); // relaunched, in its grace

        var (warned, kill) = _timers.Tick(Blocked("chrome.exe"), new[] { "chrome.exe" }, now: Minute + 16_000);
        Assert.Empty(warned);
        Assert.Equal(new[] { "chrome.exe" }, kill);

        // Long after, a warning again.
        _timers.Tick(Blocked(), Array.Empty<string>(), now: 20 * Minute);
        (warned, kill) = _timers.Tick(Blocked("chrome.exe"), new[] { "chrome.exe" }, now: 20 * Minute + 1000);
        Assert.Equal(new[] { "chrome.exe" }, warned);
        Assert.Empty(kill);
    }

    [Fact]
    public void AnAppClosedAtLaunchStillGetsItsMinuteLater()
    {
        // As in the essai: closed at launch while blocked, opened freely, then blocked again.
        _timers.Tick(Blocked("jeu.exe"), Array.Empty<string>(), now: 0);
        _timers.Tick(Blocked("jeu.exe"), new[] { "jeu.exe" }, now: 2000);
        _timers.Tick(Blocked(), Array.Empty<string>(), now: 10_000);

        var (warned, kill) = _timers.Tick(Blocked("jeu.exe"), new[] { "jeu.exe" }, now: 20_000);
        Assert.Equal(new[] { "jeu.exe" }, warned);
        Assert.Empty(kill);
    }

    [Fact]
    public void OnlyTheNewlyBlockedAppGetsAWarning()
    {
        _timers.Tick(Blocked("steam.exe"), Array.Empty<string>(), now: 0);

        var (warned, kill) = _timers.Tick(Blocked("steam.exe", "discord.exe"), new[] { "steam.exe", "discord.exe" }, now: 2000);
        Assert.Equal(new[] { "discord.exe" }, warned);
        Assert.Equal(new[] { "steam.exe" }, kill);
    }

    [Fact]
    public void NamesAreComparedWithoutCase()
    {
        _timers.Tick(Blocked("Steam"), Array.Empty<string>(), now: 0);
        Assert.True(_timers.KillsOnLaunch("STEAM.EXE"));
        Assert.True(_timers.Tick(Blocked("steam.exe"), new[] { "STEAM.exe" }, now: 2000).Kill.Contains("steam.exe"));
    }

    [Fact]
    public void AnAppThatIsNotBlockedIsNeverKilled()
    {
        _timers.Tick(Blocked("steam.exe"), Array.Empty<string>(), now: 0);
        Assert.False(_timers.KillsOnLaunch("notepad.exe"));
    }

    [Fact]
    public void TheBlockListIsCleaned() =>
        Assert.Equal(
            new[] { "discord.exe", "steam.exe" },
            Blocked("steam", @"C:\Jeux\STEAM.EXE", "discord.exe").Select(n => n.ToLowerInvariant()).Order());

    [Theory]
    [InlineData("explorer.exe")]
    [InlineData("LSASS")]
    [InlineData(@"C:\Windows\System32\svchost.exe")]
    [InlineData("taskmgr.exe")]
    [InlineData("Tarkyz.exe")]
    [InlineData("TarkyzService.exe")]
    [InlineData("TarkyzWatchdog")]
    public void WindowsAndTarkyzAreNeverBlocked(string exe)
    {
        Assert.True(ProcessWatcher.IsProtected(exe));
        Assert.Empty(Blocked(exe));
    }

    [Theory]
    [InlineData("steam.exe")]
    [InlineData("explorer2.exe")]
    public void OtherAppsAreNotProtected(string exe) => Assert.False(ProcessWatcher.IsProtected(exe));
}

/// <summary>The service's answers to the app: the app only asks, the service decides.</summary>
public class RequestHandlerTests : InFolder
{
    private readonly RuleStore _store;
    private readonly RuleEngine _engine;
    private readonly AppSettings _settings = new();
    private readonly List<AppClosing> _closing = new();
    private long _ticks = 100_000;
    private readonly RequestHandler _handler;

    public RequestHandlerTests()
    {
        _store = new RuleStore(Folder);
        _engine = new RuleEngine(_store);
        _handler = new RequestHandler(_engine, new EmergencyManager(_store), _settings, () => _closing, () => _ticks);
    }

    private IpcMessage Send(IpcMessage request) => _handler.HandleAsync(request).GetAwaiter().GetResult();

    private BlockRule Only => Assert.Single(_engine.GetAll());

    private BlockRule LockedRule()
    {
        var rule = _engine.Create(new BlockRule
        {
            Name = "stricte", StrictMode = true, BlockedApps = new List<string> { "steam.exe" }
        });
        _engine.StartManualSession(rule.Id, TimeSpan.FromHours(1));
        return Only;
    }

    [Fact]
    public void PingAnswers() => Assert.True(Send(new IpcMessage { Command = IpcCommand.Ping }).Success);

    public static TheoryData<IpcMessage> Incomplete => new()
    {
        new IpcMessage { Command = IpcCommand.CreateRule },
        new IpcMessage { Command = IpcCommand.UpdateRule },
        new IpcMessage { Command = IpcCommand.DeleteRule },
        new IpcMessage { Command = IpcCommand.SetEnabled, RuleId = "r" },
        new IpcMessage { Command = IpcCommand.StartManualSession },
        new IpcMessage { Command = IpcCommand.StopManualSession },
        new IpcMessage { Command = IpcCommand.ReportUsage, Exe = "steam.exe" },
        new IpcMessage { Command = IpcCommand.RequestEmergencyUnlock },
        new IpcMessage { Command = IpcCommand.GetPendingEmergencyUnlock },
        new IpcMessage { Command = IpcCommand.ConfirmEmergencyUnlock, RuleId = "r" },
        new IpcMessage { Command = (IpcCommand)999 }
    };

    [Theory]
    [MemberData(nameof(Incomplete))]
    public void AnIncompleteRequestIsRefused(IpcMessage request)
    {
        var answer = Send(request);
        Assert.False(answer.Success);
        Assert.Equal("InvalidRequest", answer.ResultCode);
        Assert.Equal(request.Command, answer.Command);
    }

    [Fact]
    public void TheRulesComeWithTheAppsAboutToClose()
    {
        _engine.Create(new BlockRule { Name = "jeux" });
        _closing.Add(new AppClosing { Exe = "steam.exe", SecondsLeft = 42 });

        var answer = Send(new IpcMessage { Command = IpcCommand.GetRules });

        Assert.Equal("jeux", Assert.Single(answer.Rules!).Name);
        Assert.Equal(42, Assert.Single(answer.Closing!).SecondsLeft);
        Assert.Equal(_ticks, _handler.LastUiPoll);
    }

    [Fact]
    public void TheExtensionGetsTheBlockedSitesWithoutCountingAsTheApp()
    {
        var rule = _engine.Create(new BlockRule { Name = "Focus", BlockedDomains = new List<string> { "reddit.com" } });
        _engine.StartManualSession(rule.Id, TimeSpan.FromHours(1));
        var before = _handler.LastUiPoll;

        var answer = Send(new IpcMessage { Command = IpcCommand.GetBlockedSites });

        Assert.Equal("Focus", answer.Sites!.Single(s => s.Domain == "reddit.com").Rule);
        Assert.Equal(before, _handler.LastUiPoll);
    }

    [Fact]
    public void BeforeTheAppAsksItCountsAsNotRunning() =>
        Assert.True(_ticks - _handler.LastUiPoll > 30_000);

    [Fact]
    public void TheServiceChoosesTheNewRulesId()
    {
        var answer = Send(new IpcMessage
        {
            Command = IpcCommand.CreateRule, Rule = new BlockRule { Id = "moi", Name = "jeux", ManuallyActive = true }
        });

        Assert.NotEqual("moi", answer.Rule!.Id);
        Assert.Equal(answer.Rule.Id, Only.Id);
        Assert.False(RuleEngine.IsActiveNow(Only));
    }

    [Fact]
    public void ALockedRuleCannotBeRemovedOrStoppedFromTheApp()
    {
        var rule = LockedRule();
        foreach (var request in new[]
        {
            new IpcMessage { Command = IpcCommand.DeleteRule, RuleId = rule.Id },
            new IpcMessage { Command = IpcCommand.SetEnabled, RuleId = rule.Id, Enabled = false },
            new IpcMessage { Command = IpcCommand.StopManualSession, RuleId = rule.Id },
            new IpcMessage { Command = IpcCommand.UpdateRule, Rule = new BlockRule { Id = rule.Id, Name = "vide" } }
        })
        {
            var answer = Send(request);
            Assert.False(answer.Success);
            Assert.Equal(nameof(RuleMutationResult.DeniedStrictModeActive), answer.ResultCode);
        }
        Assert.True(RuleEngine.IsLocked(Only));
        Assert.Equal(new[] { "steam.exe" }, Only.BlockedApps);
    }

    [Fact]
    public void AnUnknownRuleIsReported()
    {
        var answer = Send(new IpcMessage { Command = IpcCommand.DeleteRule, RuleId = "personne" });
        Assert.False(answer.Success);
        Assert.Equal(nameof(RuleMutationResult.NotFound), answer.ResultCode);
    }

    [Fact]
    public void ASessionLastsAnHourUnlessToldOtherwise()
    {
        var rule = _engine.Create(new BlockRule());
        Assert.True(Send(new IpcMessage { Command = IpcCommand.StartManualSession, RuleId = rule.Id }).Success);

        var length = Only.ManualSessionEndsUtc!.Value - Only.ManualSessionStartedUtc!.Value;
        Assert.InRange(length, TimeSpan.FromMinutes(59.9), TimeSpan.FromMinutes(60));
    }

    [Fact]
    public void AnEmergencyIsOnlyForALockedRule()
    {
        var rule = _engine.Create(new BlockRule { StrictMode = true });

        var answer = Send(new IpcMessage { Command = IpcCommand.RequestEmergencyUnlock, RuleId = rule.Id });

        Assert.False(answer.Success);
        Assert.Equal("NotLocked", answer.ResultCode);
        Assert.Empty(_store.LoadEmergencyHistory());
    }

    [Fact]
    public void TheCodeStaysInTheServiceDuringTheWait()
    {
        var rule = LockedRule();

        var started = Send(new IpcMessage { Command = IpcCommand.RequestEmergencyUnlock, RuleId = rule.Id });
        Assert.True(started.Success);
        Assert.Equal(nameof(EmergencyRequestResult.Started), started.ResultCode);
        Assert.Equal(string.Empty, started.EmergencyUnlock!.Code);
        Assert.True(started.EmergencyUnlock.CodeAvailableUtc > DateTime.UtcNow.AddMinutes(14));

        var pending = Send(new IpcMessage { Command = IpcCommand.GetPendingEmergencyUnlock, RuleId = rule.Id });
        Assert.Equal(string.Empty, pending.EmergencyUnlock!.Code);

        var again = Send(new IpcMessage { Command = IpcCommand.RequestEmergencyUnlock, RuleId = rule.Id });
        Assert.True(again.Success);
        Assert.Equal(nameof(EmergencyRequestResult.AlreadyPending), again.ResultCode);
        Assert.Equal(string.Empty, again.EmergencyUnlock!.Code);

        // Even the right code does nothing before the wait is over.
        var code = Assert.Single(_store.LoadEmergencyHistory()).Code;
        var early = Send(new IpcMessage { Command = IpcCommand.ConfirmEmergencyUnlock, RuleId = rule.Id, Code = code });
        Assert.False(early.Success);
        Assert.Equal(nameof(EmergencyConfirmResult.NotReady), early.ResultCode);
        Assert.True(RuleEngine.IsLocked(Only));
    }

    [Fact]
    public void TheEmergencyCodeTurnsTheRuleOff()
    {
        _settings.Emergency.WaitBeforeCodeReveal = TimeSpan.Zero;
        var rule = LockedRule();

        var started = Send(new IpcMessage { Command = IpcCommand.RequestEmergencyUnlock, RuleId = rule.Id });
        var code = started.EmergencyUnlock!.Code;
        Assert.Matches("^[0-9]{6}$", code);

        var wrong = Send(new IpcMessage { Command = IpcCommand.ConfirmEmergencyUnlock, RuleId = rule.Id, Code = "x" });
        Assert.False(wrong.Success);
        Assert.Equal(nameof(EmergencyConfirmResult.WrongCode), wrong.ResultCode);
        Assert.True(Only.Enabled);

        var right = Send(new IpcMessage { Command = IpcCommand.ConfirmEmergencyUnlock, RuleId = rule.Id, Code = code });
        Assert.True(right.Success);
        Assert.False(Only.Enabled);
        Assert.False(RuleEngine.IsLocked(Only));
        Assert.NotNull(Only.ResumeUtc); // only until the end of this block

        Assert.True(Send(new IpcMessage { Command = IpcCommand.SetEnabled, RuleId = rule.Id, Enabled = true }).Success);
        Assert.True(Only.Enabled);
        Assert.Null(Only.ResumeUtc);
    }

    [Fact]
    public void UsageNeverCountsMoreThanTheTimeThatWentBy()
    {
        _engine.Create(new BlockRule { BlockedApps = new List<string> { "steam.exe" }, DailyLimitMinutes = 60 });
        double Report(double seconds)
        {
            Send(new IpcMessage { Command = IpcCommand.ReportUsage, Exe = "steam.exe", Seconds = seconds });
            return Only.UsedSeconds;
        }

        Assert.Equal(20, Report(1000));      // never more than 20 s at a time
        Assert.Equal(21, Report(1000));      // no time went by: one second at most
        _ticks += 5000;
        Assert.Equal(26, Report(5));
        _ticks += 5000;
        Assert.Equal(26, Report(-50));       // nothing is taken back
    }
}

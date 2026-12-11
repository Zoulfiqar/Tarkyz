using Tarkyz.Core.Stats;
using Xunit;

namespace Tarkyz.Tests;

public class DaySeriesTests
{
    private static readonly DateTime Today = new(2026, 12, 12, 15, 30, 0);

    /// <summary>Days before today, from yesterday back: H held, B broken, . unused.</summary>
    private static Func<DateTime, DayOutcome> Days(string past, DayOutcome today = DayOutcome.Held) => day =>
    {
        var back = (Today.Date - day.Date).Days;
        if (back == 0) return today;
        if (back > past.Length) return DayOutcome.Unused;
        return past[back - 1] switch { 'H' => DayOutcome.Held, 'B' => DayOutcome.Broken, _ => DayOutcome.Unused };
    };

    [Fact]
    public void NothingYetMeansZero() => Assert.Equal(0, DaySeries.Current(Today, Days("")));

    [Fact]
    public void CountsHeldDaysUpToYesterday() => Assert.Equal(3, DaySeries.Current(Today, Days("HHHBHH")));

    [Fact]
    public void ADayOffThePcNeitherCountsNorBreaks() => Assert.Equal(4, DaySeries.Current(Today, Days("HH..HHB")));

    [Fact]
    public void BreakingTodayStartsAgainAtOnce() => Assert.Equal(0, DaySeries.Current(Today, Days("HHHH", DayOutcome.Broken)));

    [Fact]
    public void TodayHeldIsNotCountedBeforeItEnds() => Assert.Equal(2, DaySeries.Current(Today, Days("HHB")));

    [Fact]
    public void BrokenYesterdayMeansZero() => Assert.Equal(0, DaySeries.Current(Today, Days("BHHH")));

    [Fact]
    public void LongestFindsTheBestRun() => Assert.Equal(4, DaySeries.Longest(Today, Days("HHBH.HHHBHH")));

    [Fact]
    public void LongestIgnoresToday() => Assert.Equal(0, DaySeries.Longest(Today, Days("", DayOutcome.Held)));
}
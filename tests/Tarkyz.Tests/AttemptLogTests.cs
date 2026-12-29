using System;
using System.Collections.Generic;
using System.Linq;
using Tarkyz.Core.Stats;
using Xunit;

namespace Tarkyz.Tests;

public class AttemptLogTests
{
    private static readonly DateTime Today = new(2027, 1, 3, 15, 0, 0);

    [Fact]
    public void CountsEachAttemptOnItsDay()
    {
        var days = new Dictionary<string, int>();
        AttemptLog.Add(days, Today.AddDays(-1));
        AttemptLog.Add(days, Today);
        AttemptLog.Add(days, Today);
        Assert.Equal(1, days["2027-01-02"]);
        Assert.Equal(2, days["2027-01-03"]);
    }

    [Fact]
    public void ForgetsOldDays()
    {
        var days = new Dictionary<string, int> { ["2026-12-04"] = 7, ["2026-12-05"] = 3 };
        AttemptLog.Add(days, Today);
        Assert.Equal(new[] { "2026-12-05", "2027-01-03" }, days.Keys.OrderBy(d => d));
    }

    [Fact]
    public void SumsOnlyTheDaysAsked()
    {
        var days = new Dictionary<string, int> { ["2026-12-27"] = 50, ["2026-12-28"] = 4, ["2027-01-03"] = 6 };
        Assert.Equal(10, AttemptLog.Sum(days, Enumerable.Range(0, 7).Select(i => Today.AddDays(-i))));
    }

    [Fact]
    public void ADamagedFileCannotGiveAnAbsurdTotal()
    {
        var days = new Dictionary<string, int> { ["2027-01-02"] = -5, ["2027-01-03"] = int.MaxValue };
        Assert.Equal(AttemptLog.MostPerDay, AttemptLog.Sum(days, new[] { Today, Today.AddDays(-1) }));
        AttemptLog.Add(days, Today.AddDays(-1));
        Assert.Equal(1, days["2027-01-02"]);
    }
}

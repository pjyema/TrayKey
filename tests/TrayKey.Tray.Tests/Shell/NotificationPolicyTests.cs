// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

public class NotificationPolicyTests
{
    private static readonly DateTimeOffset Start = new(2026, 9, 24, 12, 0, 0, TimeSpan.Zero);

    private static DateTimeOffset At(double minutes) => Start.AddMinutes(minutes);

    [Fact]
    public void ANewCause_IsToldOnce()
    {
        var policy = new NotificationPolicy();

        Assert.True(policy.ShouldNotify("analysis", At(0)));
        Assert.False(policy.ShouldNotify("analysis", At(1)));
        Assert.False(policy.ShouldNotify("analysis", At(9)));
    }

    [Fact]
    public void DifferentCauses_AreCountedSeparately()
    {
        var policy = new NotificationPolicy();

        Assert.True(policy.ShouldNotify("analysis", At(0)));
        Assert.True(policy.ShouldNotify("startup-setting", At(0)));
    }

    [Fact]
    public void ACauseThatKeepsHappening_IsToldAgainAfterABackOff_WhichGrows()
    {
        var policy = new NotificationPolicy();

        Assert.True(policy.ShouldNotify("analysis", At(0)));      // first: told
        Assert.False(policy.ShouldNotify("analysis", At(9.9)));   // inside the first back-off (10 min)
        Assert.True(policy.ShouldNotify("analysis", At(10)));     // told again; the next back-off is 20 min
        Assert.False(policy.ShouldNotify("analysis", At(29)));
        Assert.True(policy.ShouldNotify("analysis", At(30)));     // then 40 min
        Assert.False(policy.ShouldNotify("analysis", At(69)));
        Assert.True(policy.ShouldNotify("analysis", At(70)));
    }

    [Fact]
    public void TheBackOff_StopsGrowingAtSixHours()
    {
        var policy = new NotificationPolicy();
        var told = new List<int>();

        // The problem never goes away: ask every minute for four days.
        for (int minute = 0; minute < 4 * 24 * 60; minute++)
        {
            if (policy.ShouldNotify("analysis", At(minute)))
            {
                told.Add(minute);
            }
        }

        int[] gaps = [.. told.Zip(told.Skip(1), (a, b) => b - a)];
        Assert.Equal([10, 20, 40, 80, 160, 320, 360, 360], gaps[..8]);
        Assert.All(gaps, gap => Assert.True(gap <= 6 * 60));
    }

    [Fact]
    public void ACauseThatFlaps_IsNotAStreamOfBalloons()
    {
        var policy = new NotificationPolicy();
        int told = 0;

        // Failing, recovering and failing again every minute for half an hour.
        for (int minute = 0; minute < 30; minute++)
        {
            told += policy.ShouldNotify("analysis", At(minute)) ? 1 : 0;
        }

        Assert.Equal(2, told);   // at minute 0 and minute 10; the next back-off runs to minute 30
    }

    [Fact]
    public void AfterALongQuiet_TheBackOffStartsOverAtTheShortest()
    {
        var policy = new NotificationPolicy();
        Assert.True(policy.ShouldNotify("analysis", At(0)));
        Assert.True(policy.ShouldNotify("analysis", At(10)));    // back-off now 20 min

        // A day later it is a new problem, not the same one still going.
        Assert.True(policy.ShouldNotify("analysis", At(24 * 60)));
        Assert.False(policy.ShouldNotify("analysis", At((24 * 60) + 9)));
        Assert.True(policy.ShouldNotify("analysis", At((24 * 60) + 10)));
    }
}

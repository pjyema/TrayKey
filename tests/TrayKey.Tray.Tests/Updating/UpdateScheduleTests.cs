// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

public class UpdateScheduleTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 21, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void WithNoEarlierLook_TheFirstIsAboutAMinuteAfterStart() =>
        Assert.Equal(TimeSpan.FromMinutes(1), UpdateSchedule.DelayUntilNext(Now, lastCheck: null));

    [Fact]
    public void AfterALook_TheNextWaitsOutTheRestOfTheDay()
    {
        Assert.Equal(TimeSpan.FromHours(22), UpdateSchedule.DelayUntilNext(Now, Now - TimeSpan.FromHours(2)));
        Assert.Equal(TimeSpan.FromHours(24), UpdateSchedule.DelayUntilNext(Now, Now));
    }

    [Theory]
    [InlineData(24)]
    [InlineData(30)]
    [InlineData(24 * 90)]
    public void ALookMoreThanADayAgo_IsDueAMinuteAfterStart(int hoursAgo) =>
        Assert.Equal(TimeSpan.FromMinutes(1), UpdateSchedule.DelayUntilNext(Now, Now - TimeSpan.FromHours(hoursAgo)));

    [Fact]
    public void NeverLessThanAMinute_EvenForALookJustUnderADayAgo() =>
        Assert.Equal(TimeSpan.FromMinutes(1), UpdateSchedule.DelayUntilNext(Now, Now - TimeSpan.FromHours(24) + TimeSpan.FromSeconds(10)));

    [Fact]
    public void ALookInTheFuture_TheClockWasSetBack_IsTakenAsMadeNow() =>
        Assert.Equal(TimeSpan.FromHours(24), UpdateSchedule.DelayUntilNext(Now, Now + TimeSpan.FromDays(400)));
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>When the tray starts a new copy of itself after an error it cannot recover from, and how the log words the error.</summary>
public class CrashPolicyTests
{
    private const string FinalizerCrash =
        "System.NullReferenceException: Object reference not set to an instance of an object."
        + " | at System.Runtime.InteropServices.Marshal.Release(IntPtr pUnk)"
        + " | at WinRT.IObjectReference.Finalize() | at System.GC.RunFinalizers()";

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(100000)]
    public void ACopyThatWasStartedNormally_IsRestarted_HoweverSoonItFails(int seconds)
    {
        Assert.Equal(CrashResponse.Restart, CrashPolicy.Decide(startedAfterCrash: false, TimeSpan.FromSeconds(seconds), quitting: false));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(599)]
    public void ACopyStartedAfterACrash_IsNotRestartedAgainBeforeItHasRunForTenMinutes(int seconds)
    {
        Assert.Equal(CrashResponse.ShowDialog, CrashPolicy.Decide(startedAfterCrash: true, TimeSpan.FromSeconds(seconds), quitting: false));
    }

    [Theory]
    [InlineData(600)]
    [InlineData(601)]
    [InlineData(86400)]
    public void ACopyStartedAfterACrash_IsRestartedOnceItHasRunForTenMinutes(int seconds)
    {
        Assert.Equal(CrashResponse.Restart, CrashPolicy.Decide(startedAfterCrash: true, TimeSpan.FromSeconds(seconds), quitting: false));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhenThePersonIsQuitting_NothingIsRestarted(bool startedAfterCrash)
    {
        Assert.Equal(CrashResponse.ShowDialog, CrashPolicy.Decide(startedAfterCrash, TimeSpan.FromHours(3), quitting: true));
    }

    [Fact]
    public void TheLogSaysTheVersion_TheUptimeAndThatTheFinalizerThreadWasTheCause()
    {
        string line = CrashPolicy.Describe(FinalizerCrash, new TimeSpan(0, 32, 12) + TimeSpan.FromMilliseconds(900), "1.0.0+abcdef123456");

        Assert.StartsWith(
            "version 1.0.0+abcdef123456, up 00:32:12, on the finalizer thread: System.NullReferenceException", line, StringComparison.Ordinal);
        Assert.EndsWith("System.GC.RunFinalizers()", line, StringComparison.Ordinal);
    }

    [Fact]
    public void AnErrorFromAnyOtherThread_IsSaidNotToBeFromTheFinalizerThread()
    {
        string line = CrashPolicy.Describe("System.InvalidOperationException: nope | at Somewhere.Else()", TimeSpan.FromSeconds(3), "1.0.0");

        Assert.Equal("version 1.0.0, up 00:00:03, not on the finalizer thread: System.InvalidOperationException: nope | at Somewhere.Else()", line);
    }

    [Fact]
    public void ADayOrMoreOfUptime_IsWrittenWithTheDays()
    {
        string line = CrashPolicy.Describe("x", new TimeSpan(1, 2, 3, 4), "1.0.0");

        Assert.Contains("up 1.02:03:04,", line, StringComparison.Ordinal);
    }

    [Fact]
    public void NoException_IsSaidSo()
    {
        Assert.EndsWith(": an exception with no details", CrashPolicy.Describe(null, TimeSpan.Zero, "1.0.0"), StringComparison.Ordinal);
    }
}

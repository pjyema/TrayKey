// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>When Windows is asked to start the app again after a crash in native code, and when that is taken back. No test registers anything
/// with Windows.</summary>
public class NativeCrashRestartTests
{
    private readonly List<(string Arguments, int Flags)> registered = [];
    private int unregistered;

    private NativeCrashRestart Make(bool startedAfterCrash, TimeProvider timers) => new(
        startedAfterCrash,
        (arguments, flags) =>
        {
            registered.Add((arguments, flags));
            return 0;
        },
        () => unregistered++,
        timers);

    [Fact]
    public void ACopyStartedNormally_IsRegisteredAtOnce_ToBeStartedAfterACrashOnly()
    {
        using var timers = new ManualTimeProvider();
        using NativeCrashRestart restart = Make(startedAfterCrash: false, timers);

        // Not after a hang, an update or a reboot (1, 2, 4 and 8 are no-crash, no-hang, no-patch and no-reboot).
        Assert.Equal([(CrashPolicy.RestartArgument, 2 | 4 | 8)], registered);
        Assert.Empty(timers.Delays);
    }

    [Fact]
    public void ACopyStartedAfterACrash_IsRegisteredOnlyOnceItHasRunSteadily()
    {
        using var timers = new ManualTimeProvider();
        using NativeCrashRestart restart = Make(startedAfterCrash: true, timers);

        Assert.Empty(registered);
        Assert.Equal([CrashPolicy.Steady], timers.Delays);

        timers.FireAll();

        Assert.Single(registered);
    }

    [Fact]
    public void Withdrawing_TakesTheRegistrationBackOnce()
    {
        using var timers = new ManualTimeProvider();
        using NativeCrashRestart restart = Make(startedAfterCrash: false, timers);

        restart.Withdraw();
        restart.Withdraw();

        Assert.Equal(1, unregistered);
    }

    [Fact]
    public void AfterWithdrawing_TheSteadyTimeRegistersNothing()
    {
        using var timers = new ManualTimeProvider();
        using NativeCrashRestart restart = Make(startedAfterCrash: true, timers);

        restart.Withdraw();
        timers.FireAll();

        Assert.Empty(registered);
    }
}

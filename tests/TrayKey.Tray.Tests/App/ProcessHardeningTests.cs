// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>A failure to switch off Windows' swallowing of timer-callback exceptions is reported to be logged, and stops nothing.</summary>
public class ProcessHardeningTests
{
    [Fact]
    public void WhenWindowsDoesIt_NothingIsReported()
    {
        Assert.Null(ProcessHardening.DisableTimerExceptionSuppression(() => (true, 0)));
    }

    [Fact]
    public void WhenWindowsRefuses_TheErrorIsReportedAndNothingIsThrown()
    {
        string? problem = ProcessHardening.DisableTimerExceptionSuppression(() => (false, 87));

        Assert.NotNull(problem);
        Assert.Contains("87", problem, StringComparison.Ordinal);
    }
}

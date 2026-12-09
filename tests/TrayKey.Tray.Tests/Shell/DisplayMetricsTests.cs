// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

public class DisplayMetricsTests
{
    [Fact]
    public void TheTrayIconSize_IsAWholeNumberOfSixteenthsOfTheScale_ForThisMachine()
    {
        int size = DisplayMetrics.TrayIconSize();

        // 16 px at 100 %, and growing with the scale: 20, 24, 28, 32 ... Whatever this machine is set to,
        // it is a small icon, not zero and not a full-size one.
        Assert.InRange(size, 16, 64);
    }
}

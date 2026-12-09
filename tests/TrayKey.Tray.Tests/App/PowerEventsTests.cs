// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using Microsoft.Win32;

namespace TrayKey.Tray.Tests;

/// <summary>Waking from sleep and a change of display are told to the app; going to sleep is not.</summary>
public sealed class PowerEventsTests
{
    [Theory]
    [InlineData(PowerModes.Resume, 1)]
    [InlineData(PowerModes.Suspend, 0)]
    [InlineData(PowerModes.StatusChange, 0)]
    public void OnlyWakingIsTold(PowerModes mode, int expected)
    {
        int woke = 0;
        using var events = new PowerEvents(() => woke++, () => { });

        events.OnPowerModeChanged(null, new PowerModeChangedEventArgs(mode));

        Assert.Equal(expected, woke);
    }

    [Fact]
    public void AChangeOfDisplay_IsTold()
    {
        int changed = 0;
        using var events = new PowerEvents(() => { }, () => changed++);

        events.OnDisplaySettingsChanged(null, EventArgs.Empty);

        Assert.Equal(1, changed);
    }
}

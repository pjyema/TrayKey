// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tests;

/// <summary>Which of Windows' device notifications the capture restarts for: a new default only when it follows the default (or the device chosen
/// is away), and the chosen device's own coming and going.</summary>
public class DeviceRelevanceTests
{
    [Fact]
    public void FollowingTheDefault_ANewDefaultMatters_AndNoDeviceDoes()
    {
        var relevance = new DeviceRelevance(chosenId: null, chosenActive: false);

        Assert.True(relevance.DefaultChanged());
        Assert.False(relevance.StateChanged("speakers", active: false));
        Assert.False(relevance.StateChanged("speakers", active: true));
    }

    [Fact]
    public void OnTheChosenDevice_ANewDefaultIsNotNews()
    {
        var relevance = new DeviceRelevance("usb-dac", chosenActive: true);

        Assert.False(relevance.DefaultChanged());
    }

    [Fact]
    public void OnTheChosenDevice_OnlyItsOwnLossMatters()
    {
        var relevance = new DeviceRelevance("usb-dac", chosenActive: true);

        Assert.False(relevance.StateChanged("speakers", active: false));
        Assert.True(relevance.StateChanged("usb-dac", active: false));
    }

    [Fact]
    public void WhileTheChosenDeviceIsAway_TheDefaultStandsInForIt_AndItsReturnIsNews()
    {
        var relevance = new DeviceRelevance("usb-dac", chosenActive: false);

        Assert.True(relevance.DefaultChanged());
        Assert.True(relevance.StateChanged("usb-dac", active: true));
        Assert.False(relevance.DefaultChanged());     // back on it: the default is none of its business again
    }

    [Fact]
    public void ANotificationThatChangesNothing_IsNotNews()
    {
        var relevance = new DeviceRelevance("usb-dac", chosenActive: true);

        Assert.False(relevance.StateChanged("usb-dac", active: true));
    }

    [Fact]
    public void AChosenDeviceThatWasNeverThere_IsAwayFromTheStart()
    {
        var relevance = new DeviceRelevance("usb-dac", chosenActive: false);

        Assert.False(relevance.StateChanged("usb-dac", active: false));
        Assert.True(relevance.DefaultChanged());
    }
}

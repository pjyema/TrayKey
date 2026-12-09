// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tray.Tests;

/// <summary>What holds the key tile's light back: nothing on the microphone, whatever was chosen; the person's own delay when they chose one;
/// else Automatic, which waits for a Bluetooth output and not for any other.</summary>
public class LightDelaysTests
{
    [Theory]
    [InlineData(AudioSource.ThisPc, true, 0, OutputConnection.Bluetooth, 200)]
    [InlineData(AudioSource.ThisPc, true, 0, OutputConnection.Wired, 0)]
    [InlineData(AudioSource.ThisPc, true, 0, OutputConnection.Unknown, 0)]
    [InlineData(AudioSource.ThisPc, true, 250, OutputConnection.Bluetooth, 200)]           // a delay kept beside Automatic is not used by it
    [InlineData(AudioSource.ThisPc, false, 150, OutputConnection.Bluetooth, 150)]
    [InlineData(AudioSource.ThisPc, false, 150, OutputConnection.Wired, 150)]
    [InlineData(AudioSource.ThisPc, false, 0, OutputConnection.Bluetooth, 0)]              // a chosen none stays none
    [InlineData(AudioSource.Microphone, true, 0, OutputConnection.Bluetooth, 0)]
    [InlineData(AudioSource.Microphone, true, 0, OutputConnection.Unknown, 0)]
    [InlineData(AudioSource.Microphone, false, 250, OutputConnection.Bluetooth, 0)]        // the microphone never waits, whatever is chosen
    public void TheDelay_IsWorkedOutFromTheSource_TheSetting_AndTheOutput(
        AudioSource source, bool automatic, int chosen, OutputConnection output, int expected)
    {
        var settings = new TraySettings { AutomaticLightDelay = automatic, LightDelayMilliseconds = chosen };

        Assert.Equal(expected, LightDelays.Effective(settings, source, output));
    }

    [Fact]
    public void AutomaticWaitsForBluetoothWhatTheSettingsNoteHasAlwaysSaid_TheMiddleOfOneHundredFiftyToTwoHundredFifty()
    {
        Assert.Equal(200, LightDelays.AutomaticBluetoothMilliseconds);
        Assert.InRange(LightDelays.AutomaticBluetoothMilliseconds, 150, 250);
        Assert.Equal(0, LightDelays.AutomaticBluetoothMilliseconds % TraySettings.LightDelayStep);
    }
}

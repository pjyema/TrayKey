// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tray.Tests;

/// <summary>The lines of a device submenu: Windows' default first, the devices plugged in, and the choice checked, also when it is away.</summary>
[Collection(WindowsCollection.Name)]
public class DeviceEntryTests
{
    private static readonly AudioDevice Speakers = new("out-1", "Speakers (Realtek)");
    private static readonly AudioDevice Headphones = new("out-2", "Headphones (WH-1000XM5)");

    [Fact]
    public void WithNoChoice_WindowsDefaultIsChecked_AndEveryDeviceIsListedAfterIt()
    {
        IReadOnlyList<DeviceEntry> entries = DeviceEntry.For([Speakers, Headphones], chosen: null);

        Assert.Equal(["Windows default", "Speakers (Realtek)", "Headphones (WH-1000XM5)"], entries.Select(entry => entry.Text));
        Assert.Equal([true, false, false], entries.Select(entry => entry.Checked));
        Assert.Null(entries[0].Device);
        Assert.Same(Speakers, entries[1].Device);
    }

    [Fact]
    public void AChosenDeviceThatIsPluggedIn_IsTheOneChecked()
    {
        IReadOnlyList<DeviceEntry> entries = DeviceEntry.For([Speakers, Headphones], chosen: Headphones);

        Assert.Equal([false, false, true], entries.Select(entry => entry.Checked));
    }

    [Fact]
    public void TheChoiceIsKnownByItsId_NotByItsName()
    {
        var renamed = new AudioDevice("out-2", "Headphones (renamed by Windows)");

        IReadOnlyList<DeviceEntry> entries = DeviceEntry.For([Speakers, Headphones], chosen: renamed);

        Assert.Equal([false, false, true], entries.Select(entry => entry.Checked));
        Assert.Equal(3, entries.Count);
    }

    [Fact]
    public void AChosenDeviceThatIsAway_IsListedLastAsNotConnected_AndStillChecked()
    {
        var usb = new AudioDevice("out-9", "USB DAC");

        IReadOnlyList<DeviceEntry> entries = DeviceEntry.For([Speakers], chosen: usb);

        Assert.Equal(["Windows default", "Speakers (Realtek)", "USB DAC (not connected)"], entries.Select(entry => entry.Text));
        Assert.Equal([false, false, true], entries.Select(entry => entry.Checked));
        Assert.Same(usb, entries[2].Device);      // choosing it again changes nothing
    }

    [Fact]
    public void WithNoDeviceAtAll_WindowsDefaultIsTheOnlyLine()
    {
        IReadOnlyList<DeviceEntry> entries = DeviceEntry.For([], chosen: null);

        DeviceEntry only = Assert.Single(entries);
        Assert.True(only.Checked);
    }

    [Fact]
    public void TheWords_AreInTheLanguageTheAppSpeaks()
    {
        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            IReadOnlyList<DeviceEntry> entries = DeviceEntry.For([], chosen: new AudioDevice("out-9", "USB DAC"));

            Assert.Equal(["Predeterminado de Windows", "USB DAC (no conectado)"], entries.Select(entry => entry.Text));
        }
    }
}

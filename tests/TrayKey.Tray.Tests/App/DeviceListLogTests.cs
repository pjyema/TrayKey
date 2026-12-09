// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;
using TrayKey.Core.Logging;

namespace TrayKey.Tray.Tests;

/// <summary>The devices a list offered are written to a beta build's log when the list changes, not each time it is asked for.</summary>
public sealed class DeviceListLogTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("traykey-devices-");

    private static readonly AudioDevice Headset = new("{in-1}", "Headset (ULT WEAR)");
    private static readonly AudioDevice MicArray = new("{in-2}", "Microphone Array");

    public void Dispose() => directory.Delete(recursive: true);

    private static string[] Lines(RollingFileLog log) => File.Exists(log.FilePath) ? File.ReadAllLines(log.FilePath) : [];

    [Fact]
    public void TheSameListAskedForAgain_IsWrittenOnce()
    {
        var log = new RollingFileLog(directory.FullName, verbose: true);
        var lists = new DeviceListLog(log);

        lists.Offered(AudioSource.Microphone, [Headset, MicArray]);
        lists.Offered(AudioSource.Microphone, [Headset, MicArray]);
        lists.Offered(AudioSource.Microphone, [Headset, MicArray]);

        Assert.EndsWith("[devices] input devices offered: Headset (ULT WEAR); Microphone Array", Assert.Single(Lines(log)), StringComparison.Ordinal);
    }

    [Fact]
    public void AChangedList_IsWrittenAgain_AndEachSourceIsKeptApart()
    {
        var log = new RollingFileLog(directory.FullName, verbose: true);
        var lists = new DeviceListLog(log);

        lists.Offered(AudioSource.Microphone, [Headset, MicArray]);
        lists.Offered(AudioSource.ThisPc, [new AudioDevice("{out-1}", "Speakers")]);
        lists.Offered(AudioSource.Microphone, [MicArray]);
        lists.Offered(AudioSource.Microphone, []);

        string[] lines = Lines(log);
        Assert.Equal(4, lines.Length);
        Assert.EndsWith("output devices offered: Speakers", lines[1], StringComparison.Ordinal);
        Assert.EndsWith("input devices offered: Microphone Array", lines[2], StringComparison.Ordinal);
        Assert.EndsWith("input devices offered: none", lines[3], StringComparison.Ordinal);
    }

    [Fact]
    public void ALogThatIsNotDetailed_WritesNothing()
    {
        var log = new RollingFileLog(directory.FullName);

        new DeviceListLog(log).Offered(AudioSource.Microphone, [Headset]);

        Assert.Empty(Lines(log));
    }
}

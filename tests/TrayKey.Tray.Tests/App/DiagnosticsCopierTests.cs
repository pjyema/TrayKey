// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;
using TrayKey.Core.Logging;

namespace TrayKey.Tray.Tests;

/// <summary>The "Copy diagnostics" report: English whoever files it, and free of the person's Windows account.</summary>
public sealed class DiagnosticsCopierTests
{
    private static DiagnosticsCopier.Snapshot Now(
        CaptureStatus? capture = null, KeyDetectionMode mode = KeyDetectionMode.Full, bool paused = false, ListeningState? last = null) =>
        new(capture ?? new CaptureStatus(false, null, CaptureProblem.None), mode, "S-KEY", paused, FollowsMediaSessions: true, last);

    [Theory]
    [InlineData(CaptureProblem.DeviceStopped, "The audio device stopped.")]
    [InlineData(CaptureProblem.NoUsableDevice, "No usable output device.")]
    [InlineData(CaptureProblem.CouldNotStart, "Could not start listening.")]
    public void AProblem_IsInEnglish_WhateverLanguageTheAppSpeaks(CaptureProblem problem, string english)
    {
        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            string report = DiagnosticsCopier.Compose(Now(new CaptureStatus(false, null, problem)), []);

            Assert.Contains("Capture: " + english, report, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(true, 200, OutputConnection.Bluetooth, AudioSource.ThisPc, "Light delay: automatic, 200 ms (Bluetooth output)")]
    [InlineData(true, 0, OutputConnection.Wired, AudioSource.ThisPc, "Light delay: automatic, 0 ms (wired output)")]
    [InlineData(true, 0, OutputConnection.Unknown, AudioSource.ThisPc, "Light delay: automatic, 0 ms (unknown output)")]
    [InlineData(false, 150, OutputConnection.Bluetooth, AudioSource.ThisPc, "Light delay: fixed 150 ms")]
    [InlineData(false, 0, OutputConnection.Wired, AudioSource.Microphone, "Light delay: 0 ms (microphone)")]
    public void TheLightsDelay_IsReportedWithWhatItWasWorkedOutFrom(
        bool automatic, int milliseconds, OutputConnection output, AudioSource source, string line)
    {
        var capture = new CaptureStatus(true, "Speakers", CaptureProblem.None, "48000 Hz, 2 ch", source, Output: output);
        var snapshot = new DiagnosticsCopier.Snapshot(
            capture, KeyDetectionMode.Full, "S-KEY", Paused: false, FollowsMediaSessions: true, LastState: null, source, InputLevelDb: null,
            AutomaticLightDelay: automatic, LightDelayMilliseconds: milliseconds);

        Assert.Contains(line, DiagnosticsCopier.Compose(snapshot, []), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, false, "Devices: output Windows default, input Windows default")]
    [InlineData(true, false, "Devices: output chosen in the app, input Windows default")]
    [InlineData(false, true, "Devices: output Windows default, input chosen in the app")]
    public void WhetherTheDevicesWereChosen_IsInTheReport_WithoutTheirNames(bool output, bool input, string line)
    {
        string report = DiagnosticsCopier.Compose(Now() with { OutputChosen = output, InputChosen = input }, []);

        Assert.Contains(line, report, StringComparison.Ordinal);
    }

    [Fact]
    public void ACapturingDevice_IsNamedWithItsFormat()
    {
        string report = DiagnosticsCopier.Compose(Now(new CaptureStatus(true, "Speakers", CaptureProblem.None, "48000 Hz, 2 ch")), []);

        Assert.Contains("Capture: Speakers (48000 Hz, 2 ch)", report, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Full", "Key detection: S-KEY")]
    [InlineData("Basic", "Key detection: basic (S-KEY)")]
    [InlineData("Unavailable", "Key detection: unavailable")]
    public void TheKeyDetection_SaysWhichRuns(string mode, string line)       // a string: the enum is internal and a test method here is public
    {
        Assert.Contains(line, DiagnosticsCopier.Compose(Now(mode: Enum.Parse<KeyDetectionMode>(mode)), []), StringComparison.Ordinal);
    }

    [Fact]
    public void WhatTheListeningWasDoing_IsInTheReport()
    {
        string report = DiagnosticsCopier.Compose(Now(paused: true, last: ListeningState.Quiet), []);

        Assert.Contains("Listening: paused", report, StringComparison.Ordinal);
        Assert.Contains("Last reading: Quiet", report, StringComparison.Ordinal);
        Assert.Contains("Last reading: none yet", DiagnosticsCopier.Compose(Now(), []), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("raw", "Listening to: microphone (raw)")]
    [InlineData("Windows", "Listening to: microphone (Windows processing)")]
    public void OnTheMicrophone_TheReportSaysSo_AndHowItIsProcessed_AndHowLoudTheLastSecondWas(string processing, string line)
    {
        var capture = new CaptureStatus(true, "Microphone Array", CaptureProblem.None, "48000 Hz, 2 ch", AudioSource.Microphone, processing);

        string report = DiagnosticsCopier.Compose(Now(capture) with { Source = AudioSource.Microphone, InputLevelDb = -41.6 }, []);

        Assert.Contains(line, report, StringComparison.Ordinal);
        Assert.Contains("Input level: -42 dBFS over the last second", report, StringComparison.Ordinal);
    }

    [Fact]
    public void OnThisPc_TheReportSaysSo_AndHasNoInputLevel()
    {
        string report = DiagnosticsCopier.Compose(Now(new CaptureStatus(true, "Speakers", CaptureProblem.None)) with { InputLevelDb = -30 }, []);

        Assert.Contains("Listening to: this PC", report, StringComparison.Ordinal);
        Assert.DoesNotContain("Input level", report, StringComparison.Ordinal);
    }

    [Fact]
    public void AMicrophoneThatHasNotBeenMeasuredYet_HasNoInputLevelLine()
    {
        string report = DiagnosticsCopier.Compose(Now() with { Source = AudioSource.Microphone }, []);

        Assert.Contains("Listening to: microphone (not known yet)", report, StringComparison.Ordinal);
        Assert.DoesNotContain("Input level", report, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(CaptureProblem.MicrophoneBlocked, "Windows is not letting the app use the microphone.")]
    [InlineData(CaptureProblem.NoMicrophone, "No microphone found.")]
    [InlineData(CaptureProblem.MicrophoneUnavailable, "The microphone could not be opened.")]
    [InlineData(CaptureProblem.MicrophoneSilent, "The microphone is silent.")]
    public void AMicrophoneProblem_IsInEnglish_WhateverLanguageTheAppSpeaks(CaptureProblem problem, string english)
    {
        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            string report = DiagnosticsCopier.Compose(Now(new CaptureStatus(false, null, problem, Source: AudioSource.Microphone)), []);

            Assert.Contains("Capture: " + english, report, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void APathUnderThePersonsFolder_IsShortened()
    {
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        DiagnosticEvent[] events = [new(DateTimeOffset.UnixEpoch, "app", $@"could not open {profile}\AppData\Local\TrayKey")];

        string report = DiagnosticsCopier.Compose(Now(), events);

        Assert.DoesNotContain(profile, report, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(@"%USERPROFILE%\AppData\Local\TrayKey", report, StringComparison.Ordinal);
    }
}

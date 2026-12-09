// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;
using TrayKey.Audio;

namespace TrayKey.Tests;

/// <summary>
/// The one test that opens a microphone, and so the one that is off unless someone asks: it needs <c>TRAYKEY_MICROPHONE_TESTS=1</c> in the
/// environment, and a person at a machine who agrees to the default microphone being open for two seconds. Nothing is recorded: the level of
/// what arrives is read and the audio is let go. Every other test of the microphone uses fakes.
/// </summary>
public class MicrophoneCaptureTests
{
    private const string Switch = "TRAYKEY_MICROPHONE_TESTS";

    [Fact]
    public async Task TheDefaultMicrophone_DeliversAudioWithALevel_AndItsPacketsAreStampedWithTheTimeTheyWereCaptured()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable(Switch) == "1", $"Set {Switch}=1 to open the default microphone for two seconds.");

        var buffer = new ListeningBuffer(22050, 10);
        await using var capture = new WasapiCaptureSession(buffer, AudioSource.Microphone);
        long before = Timestamps.ToTicks(Stopwatch.GetTimestamp());
        try
        {
            await capture.StartAsync();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Assert.Skip($"The default microphone cannot be captured here: {exception.Message}");
        }

        await Task.Delay(2000, TestContext.Current.CancellationToken);
        long after = Timestamps.ToTicks(Stopwatch.GetTimestamp());

        Assert.NotNull(capture.DeviceName);
        Assert.True(capture.Processing is "raw" or "Windows", $"processing was {capture.Processing}");
        Assert.True(buffer.SamplesAppended > 0, "audio arrived");
        LevelReading level = capture.Level!.Snapshot();
        Assert.True(level.PeakDb > LevelReading.FloorDb, "a microphone delivers its own noise, so the level is above nothing (a muted one fails)");

        // A microphone packet's position is when it was captured: the newest sample is no later than now and no earlier than the start.
        long newest = buffer.TimeOf(buffer.SamplesAppended - 1) ?? throw new InvalidOperationException("The newest sample has no time.");
        Assert.InRange(newest, before, after + TimeSpan.TicksPerMillisecond * 50);
    }
}

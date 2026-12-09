// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using TrayKey.Audio;

namespace TrayKey.Tests;

/// <summary>
/// The unit of a capture packet's QPC position, checked against <see cref="Stopwatch"/> on the machine: the light is timed by it, so a
/// wrong unit would be a light that is seconds out or a day. Needs a real output device and plays a quiet tone for a second (a gain of
/// 0.01, about -40 dB); it skips where there is none, as the build machine's has not, or where nothing is heard.
/// </summary>
public class LoopbackCaptureTimingTests
{
    private static long Now() => Timestamps.ToTicks(Stopwatch.GetTimestamp());

    [Fact]
    public async Task APacketsQpcPosition_IsOnTheStopwatchsClock_InUnitsOf100Nanoseconds()
    {
        WasapiPlayer? output = TryPlayer();
        Assert.SkipWhen(output is null, "No audio output device here.");
        await using WasapiPlayer player = output!;

        var buffer = new ListeningBuffer(22050, 10);
        await using var capture = new WasapiCaptureSession(buffer);
        long before = Now();
        try
        {
            await capture.StartAsync();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Assert.Skip($"The default output cannot be captured here: {exception.Message}");
        }

        WaveFormat mix = player.DeviceMixFormat;
        var tone = new SignalGenerator(mix.SampleRate, mix.Channels) { Type = SignalGeneratorType.Sin, Frequency = 440, Gain = 0.01 };
        try
        {
            player.Init(new SampleToWaveProvider(new OffsetSampleProvider(tone) { Take = TimeSpan.FromSeconds(1) }));
            player.Play();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Assert.Skip($"A tone cannot be played on the default output here: {exception.Message}");
        }

        for (int waited = 0; buffer.SamplesAppended == 0 && waited < 5000; waited += 50)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        Assert.SkipWhen(buffer.SamplesAppended == 0, "Nothing was heard on the default output: it may be muted or disabled.");
        await Task.Delay(300, TestContext.Current.CancellationToken);

        long after = Now();
        long newest = buffer.SamplesAppended - 1;
        long first = buffer.TimeOf(0) ?? throw new InvalidOperationException("The first sample has no time: the packets carried none.");
        long last = buffer.TimeOf(newest) ?? throw new InvalidOperationException("The newest sample has no time.");
        TimeSpan second = TimeSpan.FromSeconds(1);

        // On the stopwatch's clock the first sample was recorded at about when capture began (a packet may stamp a few tens of
        // milliseconds before it), and the newest, now: both within a second of what the stopwatch says, which a wrong unit (seconds, or
        // 100 ns taken for ticks of another frequency) would miss by orders of magnitude.
        Assert.InRange(first, before - second.Ticks, after);
        Assert.InRange(last, before - second.Ticks, after + (second.Ticks / 5));
        Assert.True(last >= first, "time moves forward through the samples");
        // The newest sample is recent, and may be stamped a little ahead of now: a loopback packet's position is the render position, when
        // the sound will leave the device (measured on a desktop's own output, 42 ms ahead of the moment the packet reached us), which
        // is what a light that is to be timed with the sound wants.
        Assert.InRange(after - last, -second.Ticks / 2, 2 * second.Ticks);
    }

    private static WasapiPlayer? TryPlayer()
    {
        try
        {
            return new WasapiPlayerBuilder().WithSharedMode().WithEventSync().Build();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }
}

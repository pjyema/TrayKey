// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

public class SampleRingBufferTests
{
    private static float[] Ramp(int count, int start = 0) =>
        [.. Enumerable.Range(start, count).Select(i => (float)i)];

    [Fact]
    public void ReadMostRecent_ReturnsNothingWhenEmpty()
    {
        var buffer = new SampleRingBuffer(16);

        Assert.Equal(0, buffer.ReadMostRecent(new float[8]));
        Assert.Equal(0, buffer.Available);
    }

    [Fact]
    public void ReadMostRecent_ReturnsWhatFitsBeforeTheBufferIsFull()
    {
        var buffer = new SampleRingBuffer(16);
        buffer.Write(Ramp(5));

        var destination = new float[16];
        int count = buffer.ReadMostRecent(destination);

        Assert.Equal(5, count);
        Assert.Equal(Ramp(5), destination[..5]);
    }

    [Fact]
    public void ReadMostRecent_ReturnsTheNewestSamplesOldestFirstAfterWrapping()
    {
        var buffer = new SampleRingBuffer(10);
        buffer.Write(Ramp(7));         // 0..6
        buffer.Write(Ramp(7, 7));      // 7..13, wrapping

        var destination = new float[10];
        int count = buffer.ReadMostRecent(destination);

        Assert.Equal(10, count);
        Assert.Equal(Ramp(10, 4), destination);  // 4..13
    }

    [Fact]
    public void ReadMostRecent_ReturnsFewerSamplesWhenTheDestinationIsSmaller()
    {
        var buffer = new SampleRingBuffer(10);
        buffer.Write(Ramp(10));

        var destination = new float[4];
        int count = buffer.ReadMostRecent(destination);

        Assert.Equal(4, count);
        Assert.Equal(Ramp(4, 6), destination);  // the last four: 6..9
    }

    [Fact]
    public void Write_KeepsOnlyTheTailOfABlockLargerThanTheBuffer()
    {
        var buffer = new SampleRingBuffer(8);
        buffer.Write(Ramp(20));

        var destination = new float[8];
        int count = buffer.ReadMostRecent(destination);

        Assert.Equal(8, count);
        Assert.Equal(Ramp(8, 12), destination);  // 12..19
    }

    [Fact]
    public void Available_SaturatesAtCapacityWhileTotalWrittenKeepsCounting()
    {
        var buffer = new SampleRingBuffer(8);
        buffer.Write(Ramp(30));

        Assert.Equal(8, buffer.Available);
        Assert.Equal(30, buffer.TotalWritten);
    }

    [Fact]
    public void Clear_DiscardsHistorySoAnalysisNeverStraddlesADiscontinuity()
    {
        var buffer = new SampleRingBuffer(8);
        buffer.Write(Ramp(8));

        buffer.Clear();

        Assert.Equal(0, buffer.Available);
        Assert.Equal(0, buffer.TotalWritten);
        Assert.Equal(0, buffer.ReadMostRecent(new float[8]));
    }

    [Fact]
    public async Task Write_IsSafeToCallFromTheAudioThreadWhileAnalysisReads()
    {
        // A fixed iteration count rather than a timer, so the test does the same amount of work
        // on every machine instead of more on a fast one.
        const int iterations = 20_000;

        var buffer = new SampleRingBuffer(4096);
        float[] block = Ramp(256);

        Task writer = Task.Run(() =>
        {
            for (int i = 0; i < iterations; i++)
            {
                buffer.Write(block);
            }
        }, TestContext.Current.CancellationToken);

        Task reader = Task.Run(() =>
        {
            var destination = new float[4096];
            for (int i = 0; i < iterations; i++)
            {
                int count = buffer.ReadMostRecent(destination);
                Assert.InRange(count, 0, destination.Length);
            }
        }, TestContext.Current.CancellationToken);

        // The assertion is the absence of a torn read, an index-out-of-range, or a deadlock.
        await Task.WhenAll(writer, reader);
    }
}

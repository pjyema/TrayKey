// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>
/// Every sample has a number and a time: the buffer counts what it is given, silence and gaps included;
/// <see cref="ListeningBuffer.CopySince"/> returns exactly the samples after a count, across a wrap of the ring, a gap, a silence and a
/// restart (the count keeps going; the segment says what changed); <see cref="ListeningBuffer.TimeOf"/>
/// maps a sample to its block's QPC time plus its offset; and a read never answers a restart.
/// </summary>
public class ListeningBufferSampleTimeTests
{
    private const int Rate = 1000;
    private const long TicksPerSecond = 10_000_000;       // QPC positions are in units of 100 ns, as TimeSpan's ticks are

    /// <summary>A block of <paramref name="count"/> samples whose values are their own numbers from <paramref name="first"/>: 1.0, 1.001,
    /// 1.002 ... so a copy shows exactly which it is.</summary>
    private static float[] Numbered(long first, int count) => [.. Enumerable.Range(0, count).Select(i => 1f + ((first + i) / 10_000f))];

    private static long NumberOf(float sample) => (long)Math.Round((sample - 1f) * 10_000f);

    [Fact]
    public void EverySampleAppended_IsCounted_SilenceAndAGapIncluded()
    {
        var buffer = new ListeningBuffer(Rate, 2);

        buffer.Append(Numbered(0, 300), 0);
        buffer.Append(new float[200], 100);                         // silence is a sample too
        buffer.Append(Numbered(500, 100), 10_000);                  // after a gap that started a new segment

        Assert.Equal(600, buffer.SamplesAppended);
    }

    [Fact]
    public void CopySince_ReturnsExactlyTheSamplesAfterACount()
    {
        var buffer = new ListeningBuffer(Rate, 2);
        buffer.Append(Numbered(0, 1000), 0);
        var destination = new float[2000];

        SamplesCopied copy = buffer.CopySince(400, destination);

        Assert.Equal(600, copy.Count);
        Assert.Equal(400, copy.First);
        Assert.Equal(1000, copy.Next);
        Assert.Equal(400, NumberOf(destination[0]));
        Assert.Equal(999, NumberOf(destination[599]));
    }

    [Fact]
    public void CopySince_NothingNew_IsNothing_AndAskingAfterTheEndIsNothing()
    {
        var buffer = new ListeningBuffer(Rate, 2);
        buffer.Append(Numbered(0, 100), 0);

        Assert.Equal(0, buffer.CopySince(100, new float[50]).Count);
        Assert.Equal(0, buffer.CopySince(500, new float[50]).Count);
        Assert.Equal(100, buffer.CopySince(500, new float[50]).Next);          // and it says where the buffer is, so the caller catches up
    }

    [Fact]
    public void CopySince_AcrossTheWrapOfTheRing_StartsAtTheOldestSampleStillHeld()
    {
        var buffer = new ListeningBuffer(Rate, 1);                             // holds 1,000 samples
        for (int i = 0; i < 15; i++)
        {
            buffer.Append(Numbered(i * 100, 100), i * 100);
        }

        var destination = new float[2000];
        SamplesCopied copy = buffer.CopySince(200, destination);               // 200 to 499 are gone: the ring holds 500 to 1499

        Assert.Equal(500, copy.First);
        Assert.Equal(1000, copy.Count);
        Assert.Equal(1500, copy.Next);
        Assert.Equal(500, NumberOf(destination[0]));
        Assert.Equal(1499, NumberOf(destination[999]));
        for (int i = 0; i < copy.Count; i++)
        {
            Assert.Equal(500 + i, NumberOf(destination[i]));
        }
    }

    [Fact]
    public void ASmallDestination_TakesTheOldestSamplesAfterTheCount_SoACallerCanReadInPieces()
    {
        var buffer = new ListeningBuffer(Rate, 2);
        buffer.Append(Numbered(0, 1000), 0);
        var destination = new float[300];
        long next = 100;

        var seen = new List<long>();
        while (true)
        {
            SamplesCopied copy = buffer.CopySince(next, destination);
            if (copy.Count == 0)
            {
                break;
            }

            seen.AddRange(destination[..copy.Count].Select(NumberOf));
            next = copy.Next;
        }

        Assert.Equal(Enumerable.Range(100, 900).Select(i => (long)i), seen);
    }

    [Fact]
    public void AfterAGap_TheCountKeepsGoing_TheSegmentChanges_AndTheOldAudioIsNotReturned()
    {
        var buffer = new ListeningBuffer(Rate, 2);
        buffer.Append(Numbered(0, 500), 0);
        SamplesCopied before = buffer.CopySince(0, new float[1000]);

        buffer.Append(Numbered(500, 200), 10_000);                              // seconds later: a gap, a new segment, the ring emptied
        var destination = new float[1000];
        SamplesCopied after = buffer.CopySince(before.Next, destination);

        Assert.NotEqual(before.Segment, after.Segment);
        Assert.Equal(500, after.First);
        Assert.Equal(200, after.Count);
        Assert.Equal(700, after.Next);
        Assert.Equal(500, NumberOf(destination[0]));
        Assert.Equal(700, buffer.SamplesAppended);
    }

    [Fact]
    public void AfterASilence_TheCountKeepsGoing_AndTheNewSegmentStartsWhereTheSoundDoes()
    {
        var buffer = new ListeningBuffer(Rate, 5, silenceSeconds: 1.0);
        buffer.Append(Numbered(0, 300), 0);
        for (int i = 0; i < 15; i++)
        {
            // a second and a half of nothing, still arriving: no gap, only silence
            buffer.Append(new float[100], 300 + (i * 100));
        }

        long segmentBefore = buffer.Segment;

        buffer.Append(Numbered(1800, 100), 1800);                               // sound after the silence: a new segment
        var destination = new float[400];
        SamplesCopied copy = buffer.CopySince(0, destination);

        Assert.NotEqual(segmentBefore, buffer.Segment);
        Assert.Equal(1800, copy.First);                                         // what came before was emptied with the segment
        Assert.Equal(100, copy.Count);
        Assert.Equal(1900, buffer.SamplesAppended);
    }

    [Fact]
    public void AfterARestart_TheCountKeepsGoing_AndNothingOldIsReturned()
    {
        var buffer = new ListeningBuffer(Rate, 2);
        buffer.Append(Numbered(0, 400), 0);
        long segmentBefore = buffer.Segment;

        buffer.StartNewSegment();

        SamplesCopied empty = buffer.CopySince(0, new float[500]);
        Assert.Equal(0, empty.Count);
        Assert.NotEqual(segmentBefore, empty.Segment);
        Assert.Equal(400, empty.Next);

        buffer.Append(Numbered(400, 100), 100);
        SamplesCopied copy = buffer.CopySince(0, new float[500]);
        Assert.Equal(400, copy.First);
        Assert.Equal(100, copy.Count);
    }

    [Fact]
    public async Task ReadingSinceACount_NeverAnswersARestart()
    {
        var buffer = new ListeningBuffer(Rate, 2);
        buffer.Append(Numbered(0, 400), 0);
        buffer.StartNewSegment();

        _ = buffer.CopySince(0, new float[500]);
        Task restart = buffer.WaitForRestartAsync(TestContext.Current.CancellationToken);

        Assert.True(restart.IsCompleted, "the restart is still pending: only the analyzer's own read answers it");
        await restart;
        _ = buffer.ReadMostRecent(new float[10], new float[10]);
        Assert.False(buffer.WaitForRestartAsync(TestContext.Current.CancellationToken).IsCompleted, "the analyzer's read answers it");
    }

    [Fact]
    public void ASample_HasItsBlocksQpcTime_PlusItsOffsetInTheBlock()
    {
        var buffer = new ListeningBuffer(Rate, 2);
        long start = 5 * TicksPerSecond;
        buffer.Append(Numbered(0, 10), 0, start);                                       // a block of 10 ms
        buffer.Append(Numbered(10, 10), 10, start + (TicksPerSecond / 100));            // the next, 10 ms on
        buffer.Append(Numbered(20, 10), 20, start + (2 * TicksPerSecond / 100));

        Assert.Equal(start, buffer.TimeOf(0));
        Assert.Equal(start + (TicksPerSecond / 100 / 2), buffer.TimeOf(5));             // five samples in: 5 ms
        Assert.Equal(start + (TicksPerSecond / 100), buffer.TimeOf(10));
        Assert.Equal(start + (2 * TicksPerSecond / 100) + (TicksPerSecond / 1000 * 3), buffer.TimeOf(23));
    }

    [Fact]
    public void AfterAGap_ASamplesTimeIsItsOwnBlocks_NotAnExtrapolationFromBeforeTheGap()
    {
        var buffer = new ListeningBuffer(Rate, 2);
        long start = 5 * TicksPerSecond;
        buffer.Append(Numbered(0, 100), 0, start);
        buffer.Append(Numbered(100, 100), 10_000, start + (9 * TicksPerSecond));         // nine seconds later

        Assert.Equal(start + (9 * TicksPerSecond), buffer.TimeOf(100));
        Assert.Equal(start + (9 * TicksPerSecond) + (TicksPerSecond / 1000 * 50), buffer.TimeOf(150));
    }

    [Fact]
    public void WithoutAQpcTime_ThereIsNoTime_AndBeyondTheEndItIsExtrapolatedFromTheLastBlock()
    {
        var plain = new ListeningBuffer(Rate, 2);
        plain.Append(Numbered(0, 100), 0);
        Assert.Null(plain.TimeOf(10));

        var timed = new ListeningBuffer(Rate, 2);
        long start = 3 * TicksPerSecond;
        timed.Append(Numbered(0, 100), 0, start);
        // the next sample to arrive, where the stream says it will be
        Assert.Equal(start + (TicksPerSecond / 10), timed.TimeOf(100));
        Assert.Equal(start + (TicksPerSecond / 10 * 5), timed.TimeOf(500));              // and beyond it, as far as the rate says
    }

    [Fact]
    public void ASampleThatIsLongForgotten_HasNoTime_ButOnesStillHeldDo()
    {
        var buffer = new ListeningBuffer(Rate, 1);
        long start = TicksPerSecond;
        for (int i = 0; i < 6000; i++)
        {
            // 60 s in blocks of 10 ms: more blocks than are remembered
            buffer.Append(Numbered(i * 10, 10), i * 10, start + (i * TicksPerSecond / 100));
        }

        Assert.Null(buffer.TimeOf(0));
        Assert.Equal(start + (5999 * TicksPerSecond / 100), buffer.TimeOf(59_990));
    }

    [Fact]
    public void ABlockWithoutAQpcTime_DoesNotSpoilTheOnesAroundIt()
    {
        var buffer = new ListeningBuffer(Rate, 2);
        long start = 2 * TicksPerSecond;
        buffer.Append(Numbered(0, 100), 0, start);
        buffer.Append(Numbered(100, 100), 100);                                          // this one came with none
        buffer.Append(Numbered(200, 100), 200, start + (TicksPerSecond / 5));

        Assert.Equal(start + (TicksPerSecond / 1000 * 50), buffer.TimeOf(50));
        Assert.Null(buffer.TimeOf(150));
        Assert.Equal(start + (TicksPerSecond / 5) + (TicksPerSecond / 1000 * 10), buffer.TimeOf(210));
    }
}

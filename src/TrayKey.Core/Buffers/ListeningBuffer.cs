// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Analysis;
using TrayKey.Core.Tracking;

namespace TrayKey.Core.Buffers;

/// <summary>The rolling window of recent audio that analysis reads from, plus the bookkeeping that decides when that audio has stopped being one
/// continuous piece of music.</summary>
/// <remarks>
/// A 15 s window that straddles a pause, a seek or a track change describes two songs at once and its key is a blend of both, so the
/// window is emptied at every <i>boundary</i> and each emptying bumps <see cref="Segment"/>, so that whatever accumulates downstream
/// starts over too. The boundaries are a gap in delivery (WASAPI loopback sends nothing at all while nothing plays, so the first block
/// after the gap starts a segment), sound after sustained silence (some players keep their stream open and send digital silence while
/// paused or between tracks) and an explicit <see cref="StartNewSegment"/> (the output device changed, or a media session announced
/// another track). The first two are the audio guessing that a track has ended, and a rest inside a slow piece looks just like it: when a
/// media session names the track (<see cref="Continuity"/>) they are not boundaries at all, since the session is the authority on where a
/// track ends and says so with the third. Deliberately <i>not</i> a boundary is WASAPI's data-discontinuity flag, raised on glitches of a
/// few milliseconds: throwing away 15 s of context, and the settled key with it, over a glitch the key cannot hear would reset the display
/// under load for no reason. Thread-safe: the audio thread appends while an analysis thread reads.
/// </remarks>
public sealed class ListeningBuffer
{
    private readonly SampleRingBuffer samples;
    private readonly SampleRingBuffer music;
    private readonly Lock gate = new();
    private readonly long gapMilliseconds;
    private readonly long silenceSampleThreshold;

    /// <summary>How many blocks' times are remembered: over a minute of WASAPI's 10 ms packets, and far more of its 100 ms buffers.</summary>
    private const int MaxTimedBlocks = 4096;

    private readonly (long Start, long Ticks, int Length)[] blocks = new (long, long, int)[MaxTimedBlocks];
    private int blockCount;
    private int blockNext;
    private long samplesAppended;

    private bool hasAudio;
    private long lastAppendMilliseconds;
    private long? lastAudibleMilliseconds;
    private long trailingSilentSamples;
    private long audibleSamples;
    private long segment;
    private TrackContinuity continuity;
    private SegmentCause lastSegmentCause = SegmentCause.Requested;
    private TaskCompletionSource? audible;
    private TaskCompletionSource? restarted;
    private bool restartPending;

    /// <param name="sampleRate">Rate of the samples that will be appended.</param>
    /// <param name="capacitySeconds">How much history to keep: the longest window analysis reads.</param>
    /// <param name="gapSeconds">A delivery gap longer than this starts a new segment.</param>
    /// <param name="silenceSeconds">
    /// Silence longer than this means nothing is playing, and the sound after it starts a new segment. One second sits above the brief
    /// digital silences inside songs and below the usual gap between tracks.
    /// </param>
    public ListeningBuffer(int sampleRate, double capacitySeconds, double gapSeconds = 1.0, double silenceSeconds = 1.0)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 1);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(capacitySeconds, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(gapSeconds, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(silenceSeconds, 0);

        SampleRate = sampleRate;
        samples = new SampleRingBuffer((int)Math.Ceiling(sampleRate * capacitySeconds));
        music = new SampleRingBuffer(samples.Capacity);
        gapMilliseconds = (long)(gapSeconds * 1000);
        silenceSampleThreshold = (long)(silenceSeconds * sampleRate);
    }

    public int SampleRate { get; }

    /// <summary>Maximum number of samples retained.</summary>
    public int Capacity => samples.Capacity;

    /// <summary>Increments every time the buffer is emptied at a boundary: anything derived from earlier audio belongs to an earlier
    /// segment.</summary>
    public long Segment
    {
        get
        {
            lock (gate)
            {
                return segment;
            }
        }
    }

    /// <summary>
    /// What a media session says about the sound after a gap or a silence. Unless it is <see cref="TrackContinuity.None"/>, neither is a
    /// boundary: the session says the track is only paused, or is playing and will announce a new track itself. Set by
    /// <see cref="TrackFollower"/>; without media sessions it stays <see cref="TrackContinuity.None"/> and every gap and silence is a boundary.
    /// </summary>
    public TrackContinuity Continuity
    {
        get
        {
            lock (gate)
            {
                return continuity;
            }
        }

        set
        {
            lock (gate)
            {
                continuity = value;
            }
        }
    }

    /// <summary>Why the current segment began: the cause of the latest boundary.</summary>
    public SegmentCause LastSegmentCause
    {
        get
        {
            lock (gate)
            {
                return lastSegmentCause;
            }
        }
    }

    /// <summary>Seconds of audio currently held.</summary>
    public double BufferedSeconds => (double)samples.Available / SampleRate;

    /// <summary>
    /// Every sample the buffer has been given since it was made, silence included, which is also the number the next sample will have. It
    /// goes on through a new segment, which empties the buffer and not the count, so a sample's number is its place in everything ever heard.
    /// </summary>
    public long SamplesAppended
    {
        get
        {
            lock (gate)
            {
                return samplesAppended;
            }
        }
    }

    /// <summary>Appends a block of mono audio as it arrives.</summary>
    /// <param name="block">Mono samples at <see cref="SampleRate"/>. May be empty.</param>
    /// <param name="nowMilliseconds">Arrival time on a monotonic clock, e.g. <see cref="Environment.TickCount64"/>: what the gap and
    /// silence rules read, in steps of 15.6 ms.</param>
    /// <param name="qpcTicks">
    /// When the block's first sample was recorded, on the QueryPerformanceCounter's clock in units of 100 ns (what WASAPI's capture
    /// packets carry): precise to the device's own clock, where the arrival time is not. <c>null</c> when the writer has none (a file, a
    /// test); <see cref="TimeOf"/> then has none for these samples.
    /// </param>
    public void Append(ReadOnlySpan<float> block, long nowMilliseconds, long? qpcTicks = null)
    {
        lock (gate)
        {
            if (!block.IsEmpty)
            {
                blocks[blockNext] = (samplesAppended, qpcTicks ?? long.MinValue, block.Length);
                blockNext = (blockNext + 1) % MaxTimedBlocks;
                blockCount = Math.Min(blockCount + 1, MaxTimedBlocks);
                samplesAppended += block.Length;
            }

            // An empty block still proves the stream is alive, so it counts for gap detection.
            bool gap = hasAudio && nowMilliseconds - lastAppendMilliseconds > gapMilliseconds;
            hasAudio = true;
            lastAppendMilliseconds = nowMilliseconds;

            if (gap && continuity == TrackContinuity.None)
            {
                StartNewSegmentLocked(SegmentCause.Gap);
            }

            if (block.IsEmpty)
            {
                return;
            }

            if (SignalLevel.IsSilent(block))
            {
                trailingSilentSamples += block.Length;
            }
            else
            {
                if (trailingSilentSamples >= silenceSampleThreshold && continuity == TrackContinuity.None)
                {
                    StartNewSegmentLocked(SegmentCause.Silence);
                }

                trailingSilentSamples = 0;
                audibleSamples += block.Length;
                music.Write(block);
                lastAudibleMilliseconds = nowMilliseconds;

                // Continuations run on the thread pool: this is the audio thread and must not run them.
                audible?.TrySetResult();
                audible = null;
            }

            samples.Write(block);
        }
    }

    /// <summary>Copies the samples after number <paramref name="fromSample"/> (silence included, oldest first) into <paramref name="destination"/>,
    /// up to its length, and says which they were. A reader that wants every sample once keeps <see cref="SamplesCopied.Next"/> and asks
    /// again from it. What a gap, a silence or a restart emptied is not there: the copy starts at the oldest sample still held
    /// (<see cref="SamplesCopied.First"/> says so).</summary>
    /// <remarks>
    /// Never answers a pending restart (<see cref="WaitForRestartAsync"/>), as <see cref="CopyRecentMusic(Span{float}, out long)"/> does
    /// not: only the analyzer's read does.
    /// </remarks>
    public SamplesCopied CopySince(long fromSample, Span<float> destination)
    {
        lock (gate)
        {
            long oldestHeld = samplesAppended - samples.Available;
            long first = Math.Min(Math.Max(fromSample, oldestHeld), samplesAppended);
            int count = first >= samplesAppended ? 0 : samples.ReadFromOldest((int)(first - oldestHeld), destination);
            return new SamplesCopied(count, first, first + count, segment);
        }
    }

    /// <summary>When sample number <paramref name="sampleNumber"/> was (or, past the newest, will be) on the QueryPerformanceCounter's clock, in
    /// units of 100 ns: its block's QPC time plus its place in the block at <see cref="SampleRate"/>; a sample past the last block is
    /// placed by that block's own clock. <c>null</c> when the sample's block had no QPC time, is older than the blocks remembered, or none
    /// has been timed.</summary>
    public long? TimeOf(long sampleNumber)
    {
        lock (gate)
        {
            if (blockCount == 0 || sampleNumber < 0)
            {
                return null;
            }

            int newest = (blockNext - 1 + MaxTimedBlocks) % MaxTimedBlocks;
            int oldest = (blockNext - blockCount + MaxTimedBlocks) % MaxTimedBlocks;
            (long lastStart, long lastTicks, int lastLength) = blocks[newest];
            if (sampleNumber >= lastStart + lastLength)
            {
                return lastTicks == long.MinValue ? null : lastTicks + OffsetTicks(sampleNumber - lastStart);
            }

            // The block that holds the sample: the last one that starts at or before it.
            int low = 0;
            int high = blockCount - 1;
            while (low < high)
            {
                int middle = (low + high + 1) / 2;
                if (blocks[(oldest + middle) % MaxTimedBlocks].Start <= sampleNumber)
                {
                    low = middle;
                }
                else
                {
                    high = middle - 1;
                }
            }

            (long start, long ticks, _) = blocks[(oldest + low) % MaxTimedBlocks];
            return start > sampleNumber || ticks == long.MinValue ? null : ticks + OffsetTicks(sampleNumber - start);
        }
    }

    private long OffsetTicks(long samplesIn) => samplesIn * 10_000_000L / SampleRate;

    /// <summary>True when nothing is audibly playing: nothing has arrived yet, delivery has stopped, or what
    /// is arriving has been silence for a while.</summary>
    public bool IsIdle(long nowMilliseconds)
    {
        lock (gate)
        {
            return IsIdleLocked(nowMilliseconds);
        }
    }

    /// <summary>A task that completes when audible sound arrives while the buffer is idle, or at once if it is not: how a host sleeps while nothing
    /// plays, woken by the audio itself with no timer to check. Silence does not count, so a player that holds its stream open and sends
    /// zeros wakes no one. The task completes off the audio thread.</summary>
    /// <param name="nowMilliseconds">The clock the writer uses, as for <see cref="IsIdle"/>.</param>
    /// <param name="cancellationToken">Cancels the wait, not the buffer.</param>
    public Task WaitForAudioAsync(long nowMilliseconds, CancellationToken cancellationToken = default)
    {
        lock (gate)
        {
            if (!IsIdleLocked(nowMilliseconds))
            {
                return Task.CompletedTask;
            }

            audible ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            return audible.Task.WaitAsync(cancellationToken);
        }
    }

    /// <summary>A task that completes when an audible block arrives after <paramref name="sinceMilliseconds"/>, or at once if one already has. Unlike
    /// <see cref="WaitForAudioAsync"/> it asks about sound and not the idle state, which a new segment resets: after a track change the
    /// buffer is briefly "not idle" with nothing heard at all.</summary>
    /// <param name="sinceMilliseconds">On the clock the writer uses: only sound after this counts.</param>
    /// <param name="cancellationToken">Cancels the wait, not the buffer.</param>
    public Task WaitForSoundAsync(long sinceMilliseconds, CancellationToken cancellationToken = default)
    {
        lock (gate)
        {
            if (lastAudibleMilliseconds > sinceMilliseconds)
            {
                return Task.CompletedTask;
            }

            audible ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            return audible.Task.WaitAsync(cancellationToken);
        }
    }

    /// <summary>Copies the most recent audio into <paramref name="destination"/>, oldest first, and reports how many samples were copied, which
    /// segment they belong to and how much music has been heard in all.</summary>
    /// <remarks>
    /// Reading the window also answers a pending restart (<see cref="WaitForRestartAsync"/>), since the analysis that reads it is the one
    /// the restart asked for. So only the analyzer calls this: anything else that wants the audio (the live notes, a debug dump) reads with
    /// <see cref="CopyRecentMusic(Span{float}, out long)"/>, which does not, or it would swallow a restart and leave the old key on screen
    /// for a whole interval.
    /// </remarks>
    public WindowRead ReadMostRecent(Span<float> destination, Span<float> musicDestination)
    {
        lock (gate)
        {
            restartPending = false;
            return new WindowRead(samples.ReadMostRecent(destination), segment, audibleSamples, music.ReadMostRecent(musicDestination));
        }
    }

    /// <summary>Copies the most recent <i>music</i> (the audible blocks, silence left out, joined) into <paramref name="destination"/>, oldest first
    /// at its start, and says which segment it belongs to. The read for everything that is not the analyzer: unlike
    /// <see cref="ReadMostRecent"/> it does not answer a pending restart (<see cref="WaitForRestartAsync"/>), which the live notes,
    /// reading five times a second, must never swallow.</summary>
    /// <returns>How many samples were copied.</returns>
    public int CopyRecentMusic(Span<float> destination, out long segment)
    {
        lock (gate)
        {
            segment = this.segment;
            return music.ReadMostRecent(destination);
        }
    }

    /// <summary>Empties the buffer and starts a new segment because something outside the audio said so: a media session announced another track, or
    /// capture moved to another device. Unlike a gap or a silence, which the audio itself shows, this ends a host's wait for its next
    /// analysis (<see cref="WaitForRestartAsync"/>), so the old key leaves the screen at once.</summary>
    public void StartNewSegment(SegmentCause cause = SegmentCause.Requested)
    {
        lock (gate)
        {
            StartNewSegmentLocked(cause);
            restartPending = true;

            // Continuations run on the thread pool: this can be a media-session or device callback.
            restarted?.TrySetResult();
            restarted = null;
        }
    }

    /// <summary>A task that completes at the next <see cref="StartNewSegment"/>, or at once if there has been one since the window was last read
    /// (<see cref="ReadMostRecent"/>): a restart that lands while an analysis runs is not lost. Gaps and silences do not complete it; the
    /// audio already wakes a host for those.</summary>
    public Task WaitForRestartAsync(CancellationToken cancellationToken = default)
    {
        lock (gate)
        {
            if (restartPending)
            {
                return Task.CompletedTask;
            }

            restarted ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            return restarted.Task.WaitAsync(cancellationToken);
        }
    }

    private bool IsIdleLocked(long nowMilliseconds) =>
        !hasAudio
        || nowMilliseconds - lastAppendMilliseconds > gapMilliseconds
        || trailingSilentSamples >= silenceSampleThreshold;

    private void StartNewSegmentLocked(SegmentCause cause)
    {
        samples.Clear();
        music.Clear();
        trailingSilentSamples = 0;
        segment++;
        lastSegmentCause = cause;
    }
}

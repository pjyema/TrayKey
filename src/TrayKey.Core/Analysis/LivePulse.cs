// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Buffers;

namespace TrayKey.Core.Analysis;

/// <summary>The pulse, the energy and the peaks for the tile: it reads the samples that arrived since the last call
/// (<see cref="ListeningBuffer.CopySince"/>), gives them to a beat follower and a loudness follower, picks the peaks from the onsets the
/// follower finds, and says where all of it falls on the capture's clock. It runs on the panel's frame clock while the panel is up and its
/// tile moves, with no thread or timer of its own, so a hidden panel never makes one.</summary>
/// <remarks>
/// A new segment (another track, another device) starts everything over, and so does a hole in the samples (the ring wrapped past the last
/// call). The first call runs the last <see cref="LivePulseOptions.WarmUpSeconds"/> through the follower at once. It never answers a
/// restart, as the live notes do not. Not thread-safe: one owner, the frame clock's.
/// </remarks>
public sealed class LivePulse
{
    private const int ChunkSamples = 8192;

    private readonly ListeningBuffer buffer;
    private readonly IBeatFollower follower;
    private readonly LivePulseOptions options;
    private readonly LoudnessFollower loudness;
    private readonly PeakPicker peaks;
    private readonly float[] scratch = new float[ChunkSamples];
    private readonly Action<long, double> onsetCallback;
    private long next = -1;
    private long segment = -1;
    private long streamStart;
    private long? peakTicks;
    private double peakHeight;

    public LivePulse(ListeningBuffer buffer, IBeatFollower follower, LivePulseOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(follower);
        if (follower.SampleRate != buffer.SampleRate)
        {
            throw new ArgumentException(
                $"The follower needs {follower.SampleRate} Hz but the buffer holds {buffer.SampleRate} Hz.", nameof(follower));
        }

        this.buffer = buffer;
        this.follower = follower;
        this.options = options ?? new LivePulseOptions();
        loudness = new LoudnessFollower(buffer.SampleRate);
        peaks = new PeakPicker((double)buffer.SampleRate / follower.OnsetHop);
        onsetCallback = OnOnset;
    }

    /// <summary>Narrows the tempo the follower looks for (the range round the tempo shown), or, with <c>null</c>, widens it to its own.</summary>
    public void SetRange(double? lowBpm, double? highBpm) => follower.SetRange(lowBpm, highBpm);

    public PulseState Advance()
    {
        bool first = next < 0;
        if (first)
        {
            next = Math.Max(0, buffer.SamplesAppended - (long)Math.Round(options.WarmUpSeconds * buffer.SampleRate));
        }

        long budget = double.IsInfinity(options.MaxSecondsPerAdvance)
            ? long.MaxValue
            : Math.Max(1, (long)Math.Round(options.MaxSecondsPerAdvance * buffer.SampleRate));
        while (budget > 0)
        {
            int wanted = (int)Math.Min(scratch.Length, budget);
            SamplesCopied copy = buffer.CopySince(next, scratch.AsSpan(0, wanted));
            if (copy.Segment != segment || copy.First != next)
            {
                // Another segment, or samples lost between the calls: what the followers have is not what comes next. Start over from what
                // the buffer holds.
                StartOver(copy.First, copy.Segment);
            }

            if (copy.Count == 0)
            {
                next = copy.Next;
                break;
            }

            ReadOnlySpan<float> chunk = scratch.AsSpan(0, copy.Count);
            follower.Add(chunk, onsetCallback);
            loudness.Add(chunk);
            next = copy.Next;
            budget -= copy.Count;
            if (copy.Count < wanted)
            {
                break;
            }
        }

        return Snapshot();
    }

    private void StartOver(long firstSample, long newSegment)
    {
        follower.Reset();
        loudness.Reset();
        peaks.Reset();
        peakTicks = null;
        peakHeight = 0;
        segment = newSegment;
        streamStart = firstSample;
        next = firstSample;
    }

    private void OnOnset(long index, double onset)
    {
        if (peaks.Add(onset) is { } peak)
        {
            // The peak is the frame before the one that confirmed it: its centre is where the hit fell.
            long centre = streamStart + (peak.Frame * follower.OnsetHop) + (follower.OnsetWindow / 2);
            peakTicks = buffer.TimeOf(centre);
            peakHeight = peak.Height;
        }
    }

    private PulseState Snapshot()
    {
        BeatPrediction prediction = follower.Prediction;
        IReadOnlyList<double> samples = prediction.BeatSamples;
        bool pulse = samples.Count > 0 && prediction.TempoBpm > 0;
        long[] beats = [];
        if (pulse)
        {
            // All of them must have a time (a block with none, or one the buffer has forgotten, has no place on the clock), else there is
            // no pulse to draw.
            beats = new long[samples.Count];
            for (int i = 0; i < beats.Length && pulse; i++)
            {
                long? ticks = buffer.TimeOf(streamStart + (long)Math.Round(samples[i]));
                pulse = ticks is not null;
                beats[i] = ticks.GetValueOrDefault();
            }
        }

        return pulse
            ? new PulseState(
                beats, prediction.Found, 60.0 / prediction.TempoBpm, prediction.Stability, loudness.Energy, peakTicks, peakHeight, segment)
            : new PulseState([], 0, 0, 0, loudness.Energy, peakTicks, peakHeight, segment);
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;
using TrayKey.Core.Buffers;

namespace TrayKey.Core.Analysis;

/// <summary>Plays recorded audio through the live beat path (<see cref="ListeningBuffer"/>, <see cref="LiveAnalyzer"/> for the tempo shown,
/// <see cref="LivePulse"/>) on a simulated clock and says what the light would have been told while it played. The samples are stamped
/// with the clock they would have, so the pulse's times are read back as the tile reads them.</summary>
public static class BeatReplay
{
    private const double BlockSeconds = 0.01;

    private const long TicksPerSecond = 10_000_000;

    /// <summary>Where the capture's clock starts: not 0, so that a time of 0 cannot hide a mistake.</summary>
    public const long StartTicks = 100 * TicksPerSecond;

    /// <summary>The shortest time between two beats that are two (a follower that moves its last beat a little is not telling of another).</summary>
    private const double MinimumGapSeconds = 0.1;

    /// <summary>
    /// Replays <paramref name="monoSamples"/> through <paramref name="follower"/>, both at <paramref name="sampleRate"/>;
    /// <paramref name="tempoDetector"/>
    /// supplies the tempo shown (<c>null</c>: none is) and <paramref name="onFrame"/> sees each frame, for a dump. The follower keeps its full
    /// range, as in the app. <paramref name="cancellationToken"/> is looked at about once for every second of audio and throws
    /// <see cref="OperationCanceledException"/>.
    /// </summary>
    public static BeatReplayResult Run(
        float[] monoSamples, int sampleRate, IBeatFollower follower, ITempoDetector? tempoDetector, BeatReplayOptions? options = null,
        Action<double, PulseState, double?>? onFrame = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(monoSamples);
        ArgumentNullException.ThrowIfNull(follower);
        options ??= new BeatReplayOptions();

        var buffer = new ListeningBuffer(sampleRate, options.BufferSeconds);
        LiveAnalyzer? analyzer = tempoDetector is null ? null : new LiveAnalyzer(buffer, null, tempoDetector, options.Analyzer);
        var pulse = new LivePulse(buffer, follower, new LivePulseOptions { MaxSecondsPerAdvance = options.MaxSecondsPerAdvance });
        var beats = new List<ToldBeat>();
        var shown = new List<double>();
        var work = new Stopwatch();
        int blockSamples = Math.Max(1, (int)(sampleRate * BlockSeconds));

        double nextAnalysisSeconds = 0;
        double nextFrameSeconds = 0;
        double? tempoShown = null;
        long segment = -1;
        long latest = long.MinValue;
        int blocksPerCheck = (int)Math.Round(1 / BlockSeconds);
        int blocks = 0;

        for (int position = 0; position < monoSamples.Length; position += blockSamples)
        {
            if (blocks++ % blocksPerCheck == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            int length = Math.Min(blockSamples, monoSamples.Length - position);
            int end = position + length;
            long nowMilliseconds = (long)end * 1000 / sampleRate;
            buffer.Append(monoSamples.AsSpan(position, length), nowMilliseconds, StartTicks + ((long)position * TicksPerSecond / sampleRate));
            double nowSeconds = (double)end / sampleRate;

            if (analyzer is not null && nowSeconds >= nextAnalysisSeconds)
            {
                ListeningReading reading = analyzer.Analyze(nowMilliseconds);
                nextAnalysisSeconds = nowSeconds + reading.NextAnalysisDelay.TotalSeconds;
                tempoShown = reading.Tempo?.Bpm;
                if (tempoShown is { } bpm)
                {
                    shown.Add(bpm);
                }
            }

            while (nowSeconds >= nextFrameSeconds)
            {
                work.Start();
                PulseState state = pulse.Advance();
                work.Stop();
                nextFrameSeconds += options.FrameSeconds;
                onFrame?.Invoke(nowSeconds, state, tempoShown);

                if (state.Segment != segment)
                {
                    segment = state.Segment;
                    latest = long.MinValue;
                }

                if (state.Found > 0 && state.BeatTicks.Count >= state.Found)
                {
                    long found = state.BeatTicks[state.Found - 1];
                    if (latest == long.MinValue || (found - latest) / (double)TicksPerSecond > MinimumGapSeconds)
                    {
                        latest = found;
                        double? expected = state.BeatTicks.Count > state.Found ? Seconds(state.BeatTicks[state.Found]) : null;
                        beats.Add(new ToldBeat(Seconds(found), nowSeconds, state.Stability, expected, tempoShown));
                    }
                }
            }
        }

        double? typical = shown.Count == 0 ? null : shown.Order().ElementAt(shown.Count / 2);
        return new BeatReplayResult(beats, (double)monoSamples.Length / sampleRate, work.Elapsed.TotalSeconds, typical);
    }

    /// <summary>A time on the replay's capture clock, in the audio's own seconds.</summary>
    public static double Seconds(long ticks) => (ticks - StartTicks) / (double)TicksPerSecond;
}

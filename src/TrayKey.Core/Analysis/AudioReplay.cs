// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Buffers;
using TrayKey.Core.Tracking;

namespace TrayKey.Core.Analysis;

/// <summary>Plays recorded audio through the live listening path (<see cref="ListeningBuffer"/> and <see cref="LiveAnalyzer"/>) on a simulated
/// clock, as if it were arriving from the sound card. File analysis goes through this and not a separate "offline" algorithm on purpose: a
/// file run then shows exactly what the tray would have shown, warm-up, smoothing and segment resets included.</summary>
public static class AudioReplay
{
    /// <summary>Size of the blocks audio is delivered in - about what WASAPI hands over.</summary>
    private const double BlockSeconds = 0.01;

    /// <summary>
    /// Replays <paramref name="monoSamples"/> and returns every reading taken; a <c>null</c> detector skips that measurement.
    /// <paramref name="trackStartSeconds"/> are the
    /// times a media session announces a new track (the buffer starts a new segment there, as <see cref="TrackFollower"/> makes it do live). With
    /// <paramref name="continuity"/> at <see cref="TrackContinuity.Playing"/> the replay is a session playing this track from its first
    /// sample, so a silence is a rest in it. With <paramref name="asMicrophone"/> the audio first goes through the stage a microphone's does
    /// (<see cref="MicrophoneLevel"/>, one for the replay), so its effect is measured offline. <paramref name="cancellationToken"/> is looked
    /// at about once for every second of audio replayed (a whole song is minutes of it), and throws <see cref="OperationCanceledException"/>.
    /// </summary>
    public static IReadOnlyList<TimedReading> Run(
        float[] monoSamples,
        int sampleRate,
        IKeyDetector? keyDetector,
        ITempoDetector? tempoDetector,
        double windowSeconds,
        LiveAnalyzerOptions? options = null,
        double? trackStartSeconds = null,
        TrackContinuity continuity = TrackContinuity.None,
        MicrophoneLevelOptions? asMicrophone = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(monoSamples);

        var buffer = new ListeningBuffer(sampleRate, windowSeconds) { Continuity = continuity };
        MicrophoneLevel? stage = asMicrophone is null ? null : new MicrophoneLevel(sampleRate, asMicrophone);
        var analyzer = new LiveAnalyzer(buffer, keyDetector, tempoDetector, options);
        var readings = new List<TimedReading>();

        int blockSamples = Math.Max(1, (int)(sampleRate * BlockSeconds));
        int blocksPerCheck = (int)Math.Round(1 / BlockSeconds);

        // As live: the loop wakes at the first audible sound and analyses at once, then as each reading says.
        double nextAnalysisSeconds = 0;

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

            if (trackStartSeconds is { } start && (double)position / sampleRate >= start)
            {
                // As live: the announcement ends the wait for the next analysis (LiveAnalyzer.WaitUntilDueAsync).
                buffer.StartNewSegment(SegmentCause.TrackChange);
                trackStartSeconds = null;
                nextAnalysisSeconds = 0;
            }

            ReadOnlySpan<float> block = monoSamples.AsSpan(position, length);
            buffer.Append(stage is null ? block : stage.Process(block), nowMilliseconds);

            double nowSeconds = (double)end / sampleRate;
            if (nowSeconds >= nextAnalysisSeconds)
            {
                ListeningReading reading = analyzer.Analyze(nowMilliseconds);
                readings.Add(new TimedReading(nowSeconds, reading));
                nextAnalysisSeconds = nowSeconds + reading.NextAnalysisDelay.TotalSeconds;
            }
        }

        return readings;
    }

    /// <summary>Key-only replay, for callers with nothing else to run.</summary>
    public static IReadOnlyList<TimedReading> Run(
        float[] monoSamples, IKeyDetector keyDetector, double windowSeconds, LiveAnalyzerOptions? options = null,
        MicrophoneLevelOptions? asMicrophone = null)
    {
        ArgumentNullException.ThrowIfNull(keyDetector);
        return Run(monoSamples, keyDetector.RequiredSampleRate, keyDetector, null, windowSeconds, options, asMicrophone: asMicrophone);
    }
}

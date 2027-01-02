// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.ExceptionServices;
using TrayKey.Core.Analysis;
using TrayKey.Core.Chords;
using TrayKey.Core.Tracking;

namespace TrayKey.Core.Song;

/// <summary>
/// Analyses one whole song: the key and BPM the live path would have settled on, where the key changes, the beats, the chords, the waveform and
/// the notes. The key and BPM are read from <see cref="AudioReplay"/>, the same loop the tray and the CLI run, played as a session playing the
/// track (<see cref="TrackContinuity.Playing"/>: a rest inside a song is a rest, not its end), and tallied as the evaluation tallies a replay, so
/// the overall answer is what the panel would have shown for longest. There is no second copy of that loop here.
/// </summary>
/// <remarks>
/// After the samples are decoded the stages run side by side on the thread pool, each with the detectors of its own: nothing here is
/// thread-safe and nothing needs to be. Only the last steps wait for the others: each chord change is put on a beat, and where the key changes is
/// read from what the key's and the chords' networks heard together. No thread exists before the call or after it. One token stops all of them: a
/// stage that fails cancels the others at once, and its exception is the one that comes out.
/// </remarks>
public static class SongAnalyzer
{
    /// <summary>The longest song that is analysed: 30 minutes, 159 MB of samples at 22,050 Hz while it is analysed.</summary>
    public const double LongestSeconds = 30 * 60;

    /// <summary>Analyses <paramref name="samples"/>, mono at <paramref name="sampleRate"/>, which every detector in <paramref name="parts"/>
    /// takes. <paramref name="progress"/> is told of each stage as it starts, in order, then of each as it ends (from the thread that ran it, one
    /// report at a time), and last of the end. Throws
    /// <see cref="SongTooLongException"/> before anything is made for a song past <see cref="LongestSeconds"/>, and
    /// <see cref="OperationCanceledException"/> when <paramref name="cancellation"/> is cancelled, within about a second.</summary>
    public static SongReport Analyze(
        float[] samples, int sampleRate, Func<SongAnalyzerParts> parts, IProgress<SongProgress>? progress, CancellationToken cancellation)
    {
        double duration = DurationOf(samples, sampleRate, parts);
        cancellation.ThrowIfCancellationRequested();
        SongAnalyzerParts made = parts();
        try
        {
            return Run(samples, sampleRate, duration, made, progress, cancellation);
        }
        finally
        {
            Dispose(made);
        }
    }

    /// <summary>Only the key and BPM of <see cref="Analyze"/>, on the calling thread: the same stage, the same detectors from the same kind of
    /// factory and the same limits, without the beats, chords, waveform and notes. A beat follower, chord model or notes profiler in
    /// <paramref name="parts"/> is not used (and is disposed with the rest).</summary>
    public static SongKeyAndTempo AnalyzeKeyAndTempo(
        float[] samples, int sampleRate, Func<SongAnalyzerParts> parts, CancellationToken cancellation)
    {
        double duration = DurationOf(samples, sampleRate, parts);
        cancellation.ThrowIfCancellationRequested();
        SongAnalyzerParts made = parts();
        try
        {
            KeyAndTempoResult found = KeyAndTempo(samples, sampleRate, duration, made, cancellation);
            return new SongKeyAndTempo(found.Key, found.Tempo);
        }
        finally
        {
            Dispose(made);
        }
    }

    private static double DurationOf(float[] samples, int sampleRate, Func<SongAnalyzerParts> parts)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 1);

        double duration = (double)samples.Length / sampleRate;
        return duration > LongestSeconds ? throw new SongTooLongException(duration) : duration;
    }

    private static void Dispose(SongAnalyzerParts made)
    {
        foreach (object? part in new object?[] { made.Key, made.Tempo, made.Beats, made.Chords, made.Notes })
        {
            (part as IDisposable)?.Dispose();
        }
    }

    private static SongReport Run(
        float[] samples, int sampleRate, double duration, SongAnalyzerParts made, IProgress<SongProgress>? progress, CancellationToken cancellation)
    {
        bool beats = made.Beats is not null;
        bool chords = made.Chords is not null && made.Crf is not null;
        var reporter = new Reporter(progress);
        List<SongStage> started = [SongStage.KeyAndTempo];
        if (beats)
        {
            started.Add(SongStage.Beats);
        }

        if (chords)
        {
            started.Add(SongStage.Chords);
        }

        // The last to start is always the notes: a host that sees it knows every stage that will run has been told.
        started.Add(SongStage.Notes);
        foreach (SongStage stage in started)
        {
            reporter.Report(stage, finished: false);
            cancellation.ThrowIfCancellationRequested();
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        CancellationToken token = linked.Token;

        KeyAndTempoResult? keyAndTempo = null;
        IReadOnlyList<double> beatSeconds = [];
        ChordFrames? chordFrames = null;
        Waveform? waveform = null;
        NotesTimeline? notes = null;

        List<Task> stages =
        [
            Start(linked, reporter, SongStage.KeyAndTempo, () => keyAndTempo = KeyAndTempo(samples, sampleRate, duration, made, token)),
            Start(linked, reporter, SongStage.Notes, () =>
            {
                waveform = Waveform.From(samples, sampleRate);
                notes = NotesTimeline.Measure(samples, sampleRate, made.Notes, token);
            }),
        ];
        if (beats)
        {
            stages.Add(Start(
                linked, reporter, SongStage.Beats,
                () => beatSeconds = BeatReplay.Run(samples, sampleRate, made.Beats!, null, cancellationToken: token).Times));
        }

        if (chords)
        {
            stages.Add(Start(linked, reporter, SongStage.Chords, () => chordFrames = ChordOffline.Scores(made.Chords!, samples, token)));
        }

        Wait(stages, cancellation);
        cancellation.ThrowIfCancellationRequested();

        // The chords are made only now, with the beats in hand, and the key sections, with what the chord network heard: the slow part of both was
        // the networks, and what is left takes milliseconds.
        IReadOnlyList<ChordSegment>? chordSegments = chordFrames is null ? null : Chords(chordFrames.Chords, duration, made, beatSeconds);
        IReadOnlyList<KeySection> sections = KeySections.Decode(keyAndTempo!.Readings, duration, KeyFrames.Of(made.Chords, chordFrames));

        reporter.Report(SongStage.Done, finished: true);
        return new SongReport(
            duration, keyAndTempo.Key, keyAndTempo.Tempo, sections, keyAndTempo.Curve, beatSeconds, chordSegments, waveform!, notes!);
    }

    private sealed record KeyAndTempoResult(
        KeyEstimate? Key, TempoEstimate? Tempo, IReadOnlyList<TimedReading> Readings, IReadOnlyList<TempoPoint> Curve);

    private static KeyAndTempoResult KeyAndTempo(
        float[] samples, int sampleRate, double duration, SongAnalyzerParts made, CancellationToken cancellation)
    {
        IReadOnlyList<TimedReading> readings = AudioReplay.Run(
            samples, sampleRate, made.Key, made.Tempo, made.WindowSeconds, made.Options, continuity: TrackContinuity.Playing,
            cancellationToken: cancellation);

        // Each reading's display holds until the next, as the evaluation's ReplayStatistics tallies a replay (which Core cannot call): a rest in a
        // track a session plays is display time like listening.
        var tally = new DisplayTally();
        for (int i = 0; i < readings.Count; i++)
        {
            TimedReading current = readings[i];
            if (current.Reading.State is not (ListeningState.Listening or ListeningState.Quiet))
            {
                continue;
            }

            double until = i + 1 < readings.Count ? readings[i + 1].AtSeconds : duration;
            tally.Add(current.Reading.Key, current.Reading.Tempo, Math.Max(0, until - current.AtSeconds));
        }

        TempoPoint[] curve =
            [.. readings.Where(timed => timed.Reading.Tempo is not null).Select(timed => new TempoPoint(timed.AtSeconds, timed.Reading.Tempo!.Bpm))];
        return new KeyAndTempoResult(tally.Key, tally.Tempo, readings, curve);
    }

    private static IReadOnlyList<ChordSegment> Chords(float[] scores, double duration, SongAnalyzerParts made, IReadOnlyList<double> beatSeconds)
    {
        IChordDetector detector = made.Chords!;
        ChordOptions options = made.ChordOptions ?? ChordOptions.Default;
        double hop = (double)detector.HopSamples / detector.SampleRate;

        IReadOnlyList<double>? tatums = options.Beats == ChordBeatUse.Snap && beatSeconds.Count >= ChordBeats.MinimumBeats
            ? ChordBeats.Tatums(beatSeconds)
            : null;

        int[] path = ChordOffline.Decode(made.Crf!, scores);
        IReadOnlyList<ChordSegment> segments = ChordSegments.FromPath(
            path, hop, duration, options.ShortestSeconds, options.BoundaryShiftSeconds, tatums, ChordBeats.SnapWithinSeconds,
            ChordOffline.Posteriors(made.Crf!, scores));

        // The pairs first: a chord split in two modes looks rare, and the fold would take it for a slip.
        segments = ChordModePairs.Apply(segments, options.ModePairDominance, options.FoldRareSeconds);
        return ChordRareFold.Apply(segments, options.FoldRareSeconds, options.FoldRareShare, options.FoldRareLength);
    }

    /// <summary>Runs a stage on the thread pool and reports its end; a stage that fails cancels the others, which have no use for the rest of
    /// their work.</summary>
    private static Task Start(CancellationTokenSource stages, Reporter reporter, SongStage stage, Action work) =>
        Task.Run(() =>
        {
            try
            {
                work();
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                stages.Cancel();
                throw;
            }

            reporter.Report(stage, finished: true);
        }, CancellationToken.None);

    /// <summary>Tells the caller's progress one report at a time: the stages end on the threads that ran them, and what is told need not be
    /// thread-safe.</summary>
    private sealed class Reporter(IProgress<SongProgress>? progress)
    {
        private readonly object gate = new();

        public void Report(SongStage stage, bool finished)
        {
            if (progress is null)
            {
                return;
            }

            lock (gate)
            {
                progress.Report(new SongProgress(stage, finished));
            }
        }
    }

    /// <summary>Waits for every stage. What fails is the first real failure, not the cancellation it caused in the others; a cancellation nobody
    /// asked for cannot happen, so one that was asked is the caller's.</summary>
    private static void Wait(List<Task> stages, CancellationToken cancellation)
    {
        try
        {
            Task.WaitAll([.. stages]);
        }
        catch (AggregateException failure)
        {
            Exception? real = failure.InnerExceptions.FirstOrDefault(exception => exception is not OperationCanceledException);
            if (real is not null)
            {
                ExceptionDispatchInfo.Capture(real).Throw();
            }

            cancellation.ThrowIfCancellationRequested();
            throw;
        }
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;
using TrayKey.Audio;
using TrayKey.Cli.Scoring;
using TrayKey.Core.Chords;
using TrayKey.Core.Song;
using TrayKey.Evaluation;
using TrayKey.TempoDetection;

namespace TrayKey.Cli.Commands;

/// <summary><c>--sections-eval</c>: the research behind the key sections of a whole song. Each track of a manifest is replayed as a session plays
/// it and the changes of key the analysis finds in it are counted (a clip of one key should have none), and with <c>--splices</c> pairs of tracks
/// in unrelated keys are cut together and the analysis is asked how soon it finds the cut.</summary>
internal static class SectionsCommand
{
    /// <summary>How far from a cut, before or after it, a section boundary still counts as finding it.</summary>
    private const double FoundWithinSeconds = 30;

    private sealed record Worker(IKeyDetector Key, ITempoDetector Tempo, IChordDetector? Chords);

    private sealed record TrackOutcome(string Name, double Seconds, IReadOnlyList<KeySection> Sections, string? Problem);

    /// <param name="Name">The pair of tracks.</param>
    /// <param name="SecondsFromTheCut">The nearest boundary within <see cref="FoundWithinSeconds"/> of the cut, minus the cut: negative when
    /// the boundary is before it; <c>null</c> when there is none.</param>
    /// <param name="Problem">Why a track could not be read.</param>
    private sealed record SpliceOutcome(string Name, double? SecondsFromTheCut, string? Problem);

    public static int Run(
        string path, IKeyDetector active, SpectralFluxTempoDetector tempo, CommandLineOptions options, KeyDetectors detectors)
    {
        List<LabelledTrack>? discovered = LabelledTrack.Discover(path, out _);
        if (discovered is null)
        {
            return 2;
        }

        List<LabelledTrack> tracks = [.. discovered.Where(track => track.Key is not null)];
        if (tracks.Count == 0)
        {
            Console.Error.WriteLine("No track with a key to go by.");
            return 3;
        }

        // As in the app: without the chord model's files the key's readings answer alone.
        ChordModel.TryRead(options, out ChordModel? chords, out string noChords);
        List<Worker> workers = [new Worker(active, tempo, chords?.Create())];
        for (int worker = 1; worker < options.Jobs; worker++)
        {
            workers.Add(new Worker(
                detectors.Create(worker, out _)!, new SpectralFluxTempoDetector(KeyCommand.AnalysisSampleRate, options.ToTempoOptions()),
                chords?.Create()));
        }

        LiveAnalyzerOptions analyzerOptions = options.ToAnalyzerOptions();
        Console.WriteLine(Invariant.Format($"Key sections: switch cost {KeySections.SwitchCost} nats, margin over one key ") +
            Invariant.Format($"{KeySections.ChangeMargin} nats, shortest {KeySections.ShortestSeconds} s."));
        Console.WriteLine($"Chord model : {chords?.Name ?? $"none ({noChords})"}");
        Console.WriteLine($"{tracks.Count} track(s), each replayed as a media session playing it from its first sample.");
        Console.WriteLine();

        var clock = Stopwatch.StartNew();
        TrackOutcome[] outcomes = OrderedWork.Run(
            tracks, workers, (track, worker) => Sections(track, worker, options, analyzerOptions),
            outcome =>
            {
                if (outcome.Problem is not null)
                {
                    Console.WriteLine($"  unreadable: {outcome.Name}: {outcome.Problem}");
                }
                else if (outcome.Sections.Count > 1)
                {
                    Console.WriteLine($"  {outcome.Sections.Count - 1} change(s): {outcome.Name}: {Describe(outcome.Sections)}");
                }
            });
        PrintTracks(outcomes, clock.Elapsed);

        if (options.Splices > 0)
        {
            PrintSplices(tracks, workers, options, analyzerOptions);
        }

        detectors.ReportCaches();
        workers.ForEach(worker => (worker.Chords as IDisposable)?.Dispose());
        return 0;
    }

    private static TrackOutcome Sections(LabelledTrack track, Worker worker, CommandLineOptions options, LiveAnalyzerOptions analyzerOptions)
    {
        try
        {
            float[] samples = AudioFileMonoSource.ReadAll(track.Path, KeyCommand.AnalysisSampleRate);
            double seconds = (double)samples.Length / KeyCommand.AnalysisSampleRate;
            return new TrackOutcome(track.Name, seconds, SectionsOf(samples, worker, options, analyzerOptions), null);
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            return new TrackOutcome(track.Name, 0, [], exception.Message);
        }
    }

    /// <summary>The sections the analysis would find in <paramref name="samples"/>: the replay SongAnalyzer runs for the key and the chord network's
    /// own answers, read the same way.</summary>
    private static IReadOnlyList<KeySection> SectionsOf(
        float[] samples, Worker worker, CommandLineOptions options, LiveAnalyzerOptions analyzerOptions)
    {
        IReadOnlyList<TimedReading> readings = AudioReplay.Run(
            samples, KeyCommand.AnalysisSampleRate, worker.Key, worker.Tempo, options.WindowSeconds, analyzerOptions,
            continuity: TrackContinuity.Playing);
        KeyFrames? network = worker.Chords is null ? null : KeyFrames.Of(worker.Chords, ChordOffline.Scores(worker.Chords, samples));
        return KeySections.Decode(readings, (double)samples.Length / KeyCommand.AnalysisSampleRate, network);
    }

    private static void PrintTracks(TrackOutcome[] outcomes, TimeSpan took)
    {
        TrackOutcome[] read = [.. outcomes.Where(outcome => outcome.Problem is null)];
        int changes = read.Sum(outcome => outcome.Sections.Count - 1);
        int withAny = read.Count(outcome => outcome.Sections.Count > 1);
        double minutes = read.Sum(outcome => outcome.Seconds) / 60;

        Console.WriteLine();
        Console.WriteLine(Invariant.Format(
            $"Tracks read        : {read.Length} of {outcomes.Length} ({minutes:F0} minutes of music, {took.TotalSeconds:F0} s)"));
        double share = 100.0 * withAny / Math.Max(1, read.Length);
        Console.WriteLine(Invariant.Format($"Changes of key     : {changes} in {withAny} track(s) ({share:F1} % of them)"));
        Console.WriteLine(Invariant.Format($"Changes per clip   : {(double)changes / Math.Max(1, read.Length):F3}"));
        Console.WriteLine(Invariant.Format($"Changes per minute : {changes / Math.Max(1e-9, minutes):F3}"));
    }

    private static void PrintSplices(
        List<LabelledTrack> tracks, List<Worker> workers, CommandLineOptions options, LiveAnalyzerOptions analyzerOptions)
    {
        List<(int First, int Second)> pairs = Pairs(tracks, options.Splices);
        Console.WriteLine();
        Console.WriteLine($"Splices: {pairs.Count} pair(s) of tracks in unrelated keys (neither the same key nor relative), joined by a hard cut.");

        SpliceOutcome[] outcomes = OrderedWork.Run(
            pairs, workers, (pair, worker) => Splice(tracks[pair.First], tracks[pair.Second], worker, options, analyzerOptions),
            outcome => Console.WriteLine(outcome.Problem is not null
                ? $"  unreadable: {outcome.Name}: {outcome.Problem}"
                : outcome.SecondsFromTheCut is { } error
                    ? Invariant.Format($"  found {error,6:+0.0;-0.0} s from the cut: {outcome.Name}")
                    : $"  not found within {FoundWithinSeconds:F0} s: {outcome.Name}"));

        SpliceOutcome[] cut = [.. outcomes.Where(outcome => outcome.Problem is null)];
        int found = cut.Count(outcome => outcome.SecondsFromTheCut is not null);
        double[] errors = [.. cut.Select(outcome => outcome.SecondsFromTheCut).OfType<double>().Order()];
        Console.WriteLine();
        double foundShare = 100.0 * found / Math.Max(1, cut.Length);
        Console.WriteLine(Invariant.Format($"Cuts found within {FoundWithinSeconds:F0} s : {found} of {cut.Length} ({foundShare:F1} %)"));
        if (errors.Length > 0)
        {
            // Signed: a boundary after the cut is late.
            double meanAbsolute = errors.Average(Math.Abs);
            double median = errors[errors.Length / 2];
            Console.WriteLine(Invariant.Format($"Boundary minus cut     : median {median:+0.0;-0.0} s, mean absolute {meanAbsolute:F1} s"));
            Console.WriteLine(Invariant.Format($"Range of that          : from {errors[0]:+0.0;-0.0} s to {errors[^1]:+0.0;-0.0} s"));
            int within5 = errors.Count(error => Math.Abs(error) <= 5);
            Console.WriteLine(Invariant.Format($"Within 5 s of the cut  : {within5} of {errors.Length}"));
        }
    }

    private static SpliceOutcome Splice(
        LabelledTrack first, LabelledTrack second, Worker worker, CommandLineOptions options, LiveAnalyzerOptions analyzerOptions)
    {
        string name = $"{first.Name} [{first.Key!.Value.Name}] -> {second.Name} [{second.Key!.Value.Name}]";
        try
        {
            float[] a = AudioFileMonoSource.ReadAll(first.Path, KeyCommand.AnalysisSampleRate);
            float[] b = AudioFileMonoSource.ReadAll(second.Path, KeyCommand.AnalysisSampleRate);
            float[] joined = AudioSplice.Join(a, b, 0, out int boundary);
            double cut = (double)boundary / KeyCommand.AnalysisSampleRate;

            // The nearest boundary within reach finds it; the first section starts at 0 and is no boundary.
            double? error = SectionsOf(joined, worker, options, analyzerOptions)
                .Skip(1)
                .Select(section => section.StartSeconds - cut)
                .Where(difference => Math.Abs(difference) <= FoundWithinSeconds)
                .OrderBy(Math.Abs)
                .Select(difference => (double?)difference)
                .FirstOrDefault();
            return new SpliceOutcome(name, error, null);
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            return new SpliceOutcome(name, null, exception.Message);
        }
    }

    /// <summary>Pairs of tracks whose keys are neither the same nor relative, the first of each spread evenly through the first half of the tracks in
    /// name order and its partner half the list away, so that no pair comes twice (once each way round) and two runs on one corpus cut the same
    /// pairs.</summary>
    private static List<(int First, int Second)> Pairs(List<LabelledTrack> tracks, int count)
    {
        int[] order = [.. Enumerable.Range(0, tracks.Count).OrderBy(i => tracks[i].Name, StringComparer.Ordinal)];
        int length = order.Length;
        int firsts = Math.Min(count, length / 2);
        var pairs = new List<(int, int)>();
        for (int k = 0; k < firsts; k++)
        {
            int start = (int)((long)k * (length / 2) / firsts);
            for (int step = 0; step < length; step++)
            {
                int other = (start + (length / 2) + step) % length;
                if (other != start && tracks[order[other]].Key!.Value.CamelotNumber != tracks[order[start]].Key!.Value.CamelotNumber)
                {
                    pairs.Add((order[start], order[other]));
                    break;
                }
            }
        }

        return pairs;
    }

    private static string Describe(IReadOnlyList<KeySection> sections) =>
        string.Join(", ", sections.Select(section => Invariant.Format($"{section.Key.Name} {section.StartSeconds:F0}-{section.EndSeconds:F0} s")));
}

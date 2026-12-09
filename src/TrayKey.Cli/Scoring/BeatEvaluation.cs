// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;
using System.Text;
using System.Text.Json;
using TrayKey.Audio;
using TrayKey.Cli.Reports;
using TrayKey.Evaluation;
using TrayKey.KeyDetection;
using TrayKey.TempoDetection;

namespace TrayKey.Cli.Scoring;

/// <summary><c>--eval &lt;manifest&gt; --beats</c>: a manifest of <c>audio | beats</c> lines scored per track and pooled. With <c>--score
/// &lt;folder&gt;</c> it scores another tool's beat files; without it, it replays each file through the live beat path on a simulated
/// clock, on the tempo the panel shows, and scores the beats the light would have been told of, and the beats it expected a period ahead
/// of each, as <c>mir_eval</c> does.</summary>
internal static class BeatEvaluation
{
    private const int SampleRate = 22050;

    public static int Score(string manifestPath, string estimatesFolder, CommandLineOptions options)
    {
        FolderScoringResult<BeatScore> run = FolderScoring.Run(
            manifestPath,
            estimatesFolder,
            "beat",
            [".beats", ".txt"],
            $"{"F",6} {"CMLt",6} {"AMLt",6} {"Err ms",7} {"Max/s",5}  Track",
            (reference, estimate) => BeatScoring.Score(BeatFile.Read(reference), BeatFile.Read(estimate)),
            score => Row(score));
        if (run.ExitCode != 0)
        {
            return run.ExitCode;
        }

        BeatPool pooled = BeatPool.Of([.. run.Tracks.Select(track => track.Score)]);
        PrintPooled("", pooled);

        if (options.OutPath is { } outPath)
        {
            ReportFile.Write(
                new BeatReport
                {
                    GeneratedAt = DateTimeOffset.UtcNow,
                    Source = run.Source,
                    Tracks = [.. run.Tracks.Select(track => ToReport(track.Name, track.Score))],
                    Pooled = pooled,
                },
                outPath);
            Console.WriteLine($"Wrote {outPath}");
        }

        return 0;
    }

    /// <summary>Replays every track of the manifest through the live beat path and scores what the light was told.</summary>
    public static int Replay(string manifestPath, CommandLineOptions options)
    {
        if (!File.Exists(manifestPath))
        {
            Console.Error.WriteLine($"Not found: {manifestPath}");
            return 2;
        }

        if (!ModelLocator.TryReadBeatModel(out string json, out string reason))
        {
            Console.Error.WriteLine($"No beat model: {reason}");
            return 2;
        }

        if (!BeatModel.TryParse(json, out BeatModel? model, out string unreadable))
        {
            Console.Error.WriteLine($"Cannot read the beat model: {unreadable}");
            return 2;
        }

        IReadOnlyList<ReferenceEntry> entries;
        try
        {
            entries = ReferenceManifest.Parse(File.ReadLines(manifestPath), Path.GetDirectoryName(Path.GetFullPath(manifestPath))!);
        }
        catch (Exception exception) when (
            exception is IOException or InvalidDataException or FormatException or JsonException or KeyNotFoundException)
        {
            Console.Error.WriteLine($"{manifestPath}: {exception.Message}");
            return 2;
        }

        BeatReplayOptions replayOptions = ReplayOptions(options);
        string settings = Settings();
        Console.WriteLine($"Beats       : madmom 2016 online beat networks and DBN, {settings}");
        Console.WriteLine($"Manifest    : {Path.GetFileName(manifestPath)}, {entries.Count} track(s), {options.Jobs} worker(s)");
        Console.WriteLine();
        Console.WriteLine($"{"F",6} {"CMLt",6} {"AMLt",6} {"Err ms",7} {"Max/s",5} {"Expect",6} {"Ref",5} {"Shown",5}  Track");

        if (options.BeatsOutPath is { } folder)
        {
            Directory.CreateDirectory(Path.Combine(folder, "told"));
            Directory.CreateDirectory(Path.Combine(folder, "expected"));
        }

        var workers = new List<BeatWorker>();
        for (int worker = 0; worker < options.Jobs; worker++)
        {
            workers.Add(new BeatWorker(new MadmomBeatFollower(model), new SpectralFluxTempoDetector(SampleRate, options.ToTempoOptions())));
        }

        double processed = 0;
        double worked = 0;
        BeatTrackOutcome?[] outcomes = OrderedWork.Run(
            entries,
            workers,
            (entry, worker) => EvaluateTrack(entry, worker, replayOptions, options),
            outcome =>
            {
                if (outcome is not null)
                {
                    processed += outcome.Result.AudioSeconds;
                    worked += outcome.Result.WorkSeconds;
                    Console.WriteLine(outcome.Row);
                }
            });

        BeatTrackOutcome[] done = [.. outcomes.Where(outcome => outcome is not null).Select(outcome => outcome!)];
        if (done.Length == 0)
        {
            Console.Error.WriteLine("Nothing to score: no track could be read.");
            return 3;
        }

        var stability = new BeatStability();
        foreach (BeatTrackOutcome outcome in done)
        {
            stability.Add(outcome.Result.Beats.Select(beat => (beat.Seconds, beat.Stability)), outcome.Reference);
        }

        var expectedStability = new BeatStability();
        foreach (BeatTrackOutcome outcome in done)
        {
            expectedStability.Add(
                outcome.Result.Beats.Where(beat => beat.ExpectedNextSeconds is not null)
                    .Select(beat => (beat.ExpectedNextSeconds!.Value, beat.Stability)),
                outcome.Reference);
        }

        double fade = stability.FadeBelow();
        BeatPool pooled = BeatPool.Of([.. done.Select(outcome => outcome.Told)]);
        BeatPool expected = BeatPool.Of([.. done.Select(outcome => outcome.Expected)]);
        BeatPool atFade = BeatPool.Of([.. done.Select(outcome => BeatScoring.Score(outcome.Reference,
            [.. outcome.Result.Beats.Where(beat => beat.Stability >= fade).Select(beat => beat.Seconds)]))]);
        (int tracks, int accurate, int octave) = TempoAgreement(done);

        Console.WriteLine();
        PrintPooled("told     ", pooled);
        PrintPooled("expected ", expected);
        if (fade > 0)
        {
            PrintPooled($"stability >= {fade:F1} ", atFade);
        }

        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"tempo shown against the annotation: within 4%: {accurate} of {tracks} ({(tracks == 0 ? 0 : (double)accurate / tracks):P0}), " +
            $"allowing octave errors: {octave} ({(tracks == 0 ? 0 : (double)octave / tracks):P0})"));
        PrintStability("told of", stability, fade);
        PrintStability("expected a period ahead", expectedStability, expectedStability.FadeBelow());
        double cost = worked / Math.Max(processed, 1);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"cost: {cost:F4} s of work for each second of audio, the pulse alone (more with --jobs than there are cores)"));

        var report = new BeatReport
        {
            GeneratedAt = DateTimeOffset.UtcNow,
            Source = $"{Path.GetFileName(manifestPath)} replayed through the live pulse",
            Tracks = [.. done.Select(outcome => outcome.Report)],
            Pooled = pooled,
            Expected = expected,
            AtFade = atFade,
            StabilityBeats = stability.Beats,
            StabilityRight = stability.Right,
            FadeBelow = fade,
            ExpectedStabilityBeats = expectedStability.Beats,
            ExpectedStabilityRight = expectedStability.Right,
            ExpectedFadeBelow = expectedStability.FadeBelow(),
            TempoTracks = tracks,
            TempoAccurate = accurate,
            TempoAccurateUpToOctave = octave,
            Settings = settings,
            Machine = MachineDescription.Current,
            ReplaySecondsPerAudioSecond = cost,
        };

        if (options.OutPath is { } outPath)
        {
            ReportFile.Write(report, outPath);
            Console.WriteLine($"Wrote {outPath}");
        }

        if (options.ComparePath is { } baselinePath)
        {
            BeatReport? baseline = BeatReportFile.Read(baselinePath);
            return baseline is not null && BeatComparison.Compare(baseline, report, options.FailThreshold) ? 0 : 2;
        }

        return 0;
    }

    /// <summary>The replay's settings from the command line.</summary>
    internal static BeatReplayOptions ReplayOptions(CommandLineOptions options) => new()
    {
        BufferSeconds = options.WindowSeconds
    };

    /// <summary>The settings, in words.</summary>
    internal static string Settings() =>
        "the follower's full range (55-215 BPM), the frame clock's 60 Hz, one call reading at most " +
        $"{new BeatReplayOptions().MaxSecondsPerAdvance:0.#} s";

    private static BeatTrackOutcome? EvaluateTrack(ReferenceEntry entry, BeatWorker worker, BeatReplayOptions replayOptions,
        CommandLineOptions options)
    {
        string name = Path.GetFileName(entry.AudioPath);
        try
        {
            float[] samples = AudioFileMonoSource.ReadAll(entry.AudioPath, SampleRate);
            IReadOnlyList<double> reference = BeatFile.Read(File.ReadLines(entry.ReferencePath));
            worker.Follower.Reset();
            double? referenceBpm = ReferenceTempo(reference);
            BeatReplayResult result = BeatReplay.Run(
                samples, SampleRate, worker.Follower, worker.Tempo, replayOptions);
            BeatScore told = BeatScoring.Score(reference, result.Times);
            BeatScore expected = BeatScoring.Score(reference, result.ExpectedTimes);

            if (options.BeatsOutPath is { } folder)
            {
                string stem = Path.GetFileNameWithoutExtension(name);
                File.WriteAllText(Path.Combine(folder, "told", stem + ".beats"), BeatsText(result.Times));
                File.WriteAllText(Path.Combine(folder, "expected", stem + ".beats"), BeatsText(result.ExpectedTimes));
            }

            BeatTrackReport report = ToReport(name, told) with
            {
                ExpectedFMeasure = expected.FMeasure,
                ExpectedCmlt = expected.Cmlt,
                ExpectedAmlt = expected.Amlt,
                ToldBeats = result.Beats.Count,
                ReferenceBpm = referenceBpm,
                ShownBpm = result.ShownTempo,
            };
            string row = string.Create(
                CultureInfo.InvariantCulture,
                $"{Row(told)} {expected.Cmlt,6:F3} {(referenceBpm is { } r ? r.ToString("F0", CultureInfo.InvariantCulture) : "-"),5} " +
                    $"{(result.ShownTempo is { } s ? s.ToString("F0", CultureInfo.InvariantCulture) : "-"),5}  {name}");
            return new BeatTrackOutcome(result, reference, told, expected, report, row);
        }
        catch (Exception exception) when (
            exception is IOException or FormatException or ArgumentException or InvalidDataException or NotSupportedException)
        {
            Console.Error.WriteLine($"{name}: {exception.Message}");
            return null;
        }
    }

    /// <summary>The tempo an annotation has, from the median interval between its beats; <c>null</c> for fewer than three.</summary>
    internal static double? ReferenceTempo(IReadOnlyList<double> reference)
    {
        if (reference.Count < 3)
        {
            return null;
        }

        double[] intervals = [.. reference.Zip(reference.Skip(1), (a, b) => b - a).Order()];
        double median = Statistics.Median(intervals);
        return median > 0 ? 60.0 / median : null;
    }

    private static (int Tracks, int Accurate, int Octave) TempoAgreement(BeatTrackOutcome[] done)
    {
        int tracks = 0;
        int accurate = 0;
        int octave = 0;
        foreach (BeatTrackOutcome outcome in done)
        {
            if (outcome.Report.ReferenceBpm is not { } truth || outcome.Report.ShownBpm is not { } shown)
            {
                continue;
            }

            tracks++;
            accurate += TempoComparison.IsAccurate(truth, shown) ? 1 : 0;
            octave += TempoComparison.IsAccurateUpToOctave(truth, shown) ? 1 : 0;
        }

        return (tracks, accurate, octave);
    }

    internal static string BeatsText(IReadOnlyList<double> times)
    {
        var text = new StringBuilder();
        foreach (double time in times)
        {
            text.Append(time.ToString("F4", CultureInfo.InvariantCulture)).Append('\n');
        }

        return text.ToString();
    }

    private static string Row(BeatScore score) => string.Create(
        CultureInfo.InvariantCulture,
        $"{score.FMeasure,6:F3} {score.Cmlt,6:F3} {score.Amlt,6:F3} " +
            $"{(score.MedianSignedErrorSeconds is { } error ? (error * 1000).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) : "-"),7} " +
            $"{score.MostBeatsInASecond,5}");

    private static BeatTrackReport ToReport(string name, BeatScore score) =>
        new(name, score.FMeasure, score.Cmlc, score.Cmlt, score.Amlc, score.Amlt, score.MedianSignedErrorSeconds, score.MostBeatsInASecond);

    private static void PrintPooled(string label, BeatPool pooled)
    {
        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"{label}{pooled.Tracks} track(s)   F-measure {pooled.MeanFMeasure:F3}   CMLc {pooled.MeanCmlc:F3}  CMLt {pooled.MeanCmlt:F3}   " +
                $"AMLc {pooled.MeanAmlc:F3}  AMLt {pooled.MeanAmlt:F3}"));
        string signedError = pooled.MedianSignedErrorSeconds is { } signed
            ? (signed * 1000).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + " ms"
            : "none";
        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"{label}median signed error {signedError}, most beats in any second {pooled.MostBeatsInASecond}"));
    }

    private static void PrintStability(string which, BeatStability stability, double fade)
    {
        Console.WriteLine($"stability of the beats {which}, and how often they were within 70 ms of an annotated beat:");
        for (int bin = 0; bin < BeatStability.Bins; bin++)
        {
            if (stability.Beats[bin] == 0)
            {
                continue;
            }

            string label = bin == BeatStability.Bins - 1 ? "1.0    " : string.Create(CultureInfo.InvariantCulture,
                $"{bin / 10.0:F1}-{(bin + 1) / 10.0:F1}");
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  {label}  {stability.Beats[bin],7} beats  {(double)stability.Right[bin] / stability.Beats[bin],6:P1}"));
        }

        Console.WriteLine(
            fade > 0
                ? string.Create(CultureInfo.InvariantCulture, $"the pulse fades under {fade:F1}")
                : $"no bin with at least {BeatStability.MinimumBeats} beats was mostly wrong: no fade");
    }

    private sealed record BeatWorker(MadmomBeatFollower Follower, SpectralFluxTempoDetector Tempo);

    private sealed record BeatTrackOutcome(BeatReplayResult Result, IReadOnlyList<double> Reference, BeatScore Told, BeatScore Expected,
        BeatTrackReport Report, string Row);
}

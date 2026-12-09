// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using TrayKey.Audio;
using TrayKey.Cli.Reports;
using TrayKey.Evaluation;

namespace TrayKey.Cli.Scoring;

/// <summary>Replays a labelled set of tracks through the live pipeline and scores what the display showed.</summary>
/// <remarks>
/// <para>For key, three measures per track, because they answer different questions: <b>Overall</b>, the key displayed for longest, scored
/// with the MIREX weighted score so it can be compared with published results; <b>On-key</b>, the share of settled time the display showed
/// exactly the right key; <b>Mixable</b>, the share of settled time it showed a key harmonically compatible with the right one (same
/// Camelot number, or a neighbour).</para>
/// <para>For tempo, when the name carries a BPM too: the time-weighted median of the settled display, scored with the MIREX tempo
/// accuracies (within 4 %, and within 4 % allowing octave errors). A manifest line's key field may be <c>-</c> for a tempo-only track:
/// every key measure is then <c>null</c> rather than 0, so it is left out of the key averages.</para>
/// </remarks>
[SupportedOSPlatform("windows6.1")]
internal static class KeyEvaluation
{
    /// <summary>What one track gave: its result (<c>null</c> when it could not be read), the lines to print for it, and what the run adds
    /// up afterwards, in manifest order, so the report is the same however many workers ran.</summary>
    private sealed record TrackOutcome(
        TrackResult? Result, IReadOnlyList<string> Lines, IReadOnlyList<SettledKeySpan> Spans, IReadOnlyList<double> KeyTimes,
        IReadOnlyList<string>? FeatureLines = null);

    /// <summary>Replays every track of a folder (keys and BPM in the names) or of a manifest (<c>path | key | bpm</c> lines) with one set
    /// of detectors per worker (<c>--jobs</c>), and scores it. The oracle runs alongside the key detector only to report agreement
    /// (<see cref="OracleSummary"/>); it is never scored against the truth labels.</summary>
    public static int Run(string path, IReadOnlyList<EvalWorker> workers, CommandLineOptions options)
    {
        List<LabelledTrack>? tracks = LabelledTrack.Discover(path, out int unlabelled, options.LabelsFromTags);
        if (tracks is null)
        {
            return 2;
        }

        EvalWorker first = workers[0];
        if (first.Tempo is null)
        {
            // Key only: no tempo reading is taken, so a BPM label must not be scored against nothing.
            tracks = [.. tracks.Select(t => t with { Bpm = null }).Where(t => t.Key is not null)];
        }

        Console.WriteLine($"Evaluating {tracks.Count} labelled track(s)" +
                          (unlabelled > 0 ? $"; skipping {unlabelled} without a usable key or BPM." : "."));
        if (tracks.Count == 0)
        {
            Console.WriteLine("Name files like \"Artist - Title [G# major].mp3\" or \"8A - Artist - Title.mp3\".");
            return 3;
        }

        if (workers.Count > 1)
        {
            Console.WriteLine($"{workers.Count} tracks at a time; they finish in any order, and the report lists them in the manifest's.");
        }

        if (options.Session)
        {
            Console.WriteLine("Replayed as if a media session were playing each track from its first sample.");
        }

        if (options.Gaps is { } pattern)
        {
            Console.WriteLine(Invariant.Format($"With silence inserted: after every {pattern.SoundSeconds:0.##} s of a track, ") +
                Invariant.Format($"{pattern.SilenceSeconds:0.##} s of nothing."));
        }

        Console.WriteLine();
        Console.WriteLine($"{"Truth",-10} {"Overall",-10} {"MIREX",5} {"On-key",7} {"Mixable",8} {"Settle",7} {"BPM",15}  Track");

        LiveAnalyzerOptions analyzerOptions = options.ToAnalyzerOptions();
        var stopwatch = Stopwatch.StartNew();

        // Each worker takes the next track as it finishes one; the outcomes come back in the tracks' order.
        TrackOutcome[] outcomes = OrderedWork.Run(
            tracks, workers, (track, worker) => EvaluateTrack(track, worker, options, analyzerOptions), PrintLines);

        // Added up in manifest order, whichever worker finished first.
        var results = new List<TrackResult>();
        var keyCalibration = new CalibrationTable();
        var camelotCalibration = new CalibrationTable();
        var relativeCalibration = new CalibrationTable();
        var keyTimes = new List<double>();
        foreach (TrackOutcome outcome in outcomes)
        {
            if (outcome.Result is not { } result)
            {
                continue;
            }

            results.Add(result);
            keyTimes.AddRange(outcome.KeyTimes);

            // Calibration asks about every moment the display made a claim, not just the track's
            // final answer: how sure it said it was, and whether what it showed was right.
            if (result.Track.Key is { } trueKey)
            {
                foreach (SettledKeySpan span in outcome.Spans)
                {
                    keyCalibration.Add(span.Estimate.Confidence, span.Seconds, span.Estimate.Key == trueKey);
                    if (span.Estimate.Confidence < KeyCertaintyScale.Fused.FairlySureAt)
                    {
                        relativeCalibration.Add(
                            span.Estimate.CamelotConfidence, span.Seconds, span.Estimate.Key.CamelotNumber == trueKey.CamelotNumber);
                    }

                    camelotCalibration.Add(
                        span.Estimate.CamelotConfidence, span.Seconds, span.Estimate.Key.CamelotNumber == trueKey.CamelotNumber);
                }
            }
        }

        if (results.Count == 0)
        {
            return 3;
        }

        WriteFeatures(outcomes, options);

        Console.WriteLine();
        PrintSummary(results, first.Key.Name, first.Oracle);
        PrintKeyTime(keyTimes, options.CachePath is not null, workers.Count);

        IReadOnlyList<GroupSummary>? groups = BuildGroups(results);
        PrintGroups(groups);

        CalibrationSummary? calibration = BuildCalibration(keyCalibration, camelotCalibration, relativeCalibration);
        PrintCalibration(calibration);

        TransitionSummary? transitions = null;
        if (options.Transitions)
        {
            // Only tracks the detector gets right alone: see TransitionEval.
            List<TransitionEval.Candidate> candidates =
            [
                .. results
                    .Where(r => r.Track.Key is { } key && r.Overall == key)
                    .Select(r => new TransitionEval.Candidate(r.Track.Name, r.Track.Path, r.Track.Key!.Value)),
            ];
            transitions = TransitionEval.Run(candidates, first.Key, options);
        }

        return Conclude(results, groups, calibration, transitions, stopwatch, options, first.Key.Name);
    }

    /// <summary>Replays one track through the live path with one worker's detectors, and scores it.</summary>
    private static TrackOutcome EvaluateTrack(
        LabelledTrack track, EvalWorker worker, CommandLineOptions options, LiveAnalyzerOptions analyzerOptions)
    {
        var lines = new List<string>();
        int rate = worker.Key.RequiredSampleRate;

        float[] samples;
        try
        {
            samples = AudioFileMonoSource.ReadAll(track.Path, rate);
        }
        catch (Exception exception)
        {
            lines.Add($"{"",-10} {"unreadable",-10} {"",5} {"",7} {"",8} {"",7} {"",15}  {track.Name}: {exception.Message}");
            return new TrackOutcome(null, lines, [], []);
        }

        if (options.Gaps is { } gaps)
        {
            samples = AudioSplice.InsertSilences(samples, rate, gaps.SoundSeconds, gaps.SilenceSeconds);
        }

        double duration = (double)samples.Length / rate;
        FeatureRecordingKeyDetector? recorder = options.ExportFeaturesPath is null
            ? null
            : new FeatureRecordingKeyDetector(worker.Key, worker.Companions);
        IReadOnlyList<TimedReading> readings = AudioReplay.Run(
            samples, rate, (IKeyDetector?)recorder ?? worker.Key, worker.Tempo, options.WindowSeconds, analyzerOptions,
            continuity: options.ReplayContinuity, asMicrophone: options.ReplayStage);
        var statistics = ReplayStatistics.From(readings, duration);
        List<double> keyTimes = [.. readings.Where(r => r.Reading.KeyRaw is not null).Select(r => r.Reading.KeyTime.TotalMilliseconds)];

        if (options.DumpPath is { } dumpPath)
        {
            Dump.WriteReplay(dumpPath, track.Name, samples, rate, readings, worker.Tempo);
        }

        if (options.AsMicrophone && ReplayStatistics.RestartsAfterTheFirstKey(readings) is > 0 and var restarts)
        {
            // The stage must keep a track's rests, not cut them into a new beginning: a track that restarts inside itself is named.
            lines.Add(Invariant.Format($"    restarted {restarts} time(s) inside the track: a silence the stage let through, or made"));
        }

        if (options.Verbose)
        {
            foreach (TimedReading timed in readings.Where(r => r.Reading.State == ListeningState.Listening))
            {
                lines.Add($"    [{timed.AtSeconds,6:F1}s] {ReadingFormatter.Describe(timed.Reading)}");
            }
        }

        MusicalKey? overall = statistics.MostDisplayed;
        double? mirex = null, onKey = null, mixable = null;
        if (track.Key is { } trueKey)
        {
            mirex = overall is { } o ? KeyComparison.MirexScore(trueKey, o) : 0;
            onKey = statistics.ShareOfSettledTime(shown => shown == trueKey);
            mixable = statistics.ShareOfSettledTime(shown => KeyComparison.IsHarmonicallyCompatible(shown, trueKey));
        }

        // The key of each moment, where the reference has a timeline for this track: a movement that modulates is not one key.
        double? localOnKey = null, localMixable = null;
        if (options.LocalKeysPath is { } localKeys && File.Exists(Path.Combine(localKeys, track.Name + ".csv"))
            && LocalKeyTimeline.TryParse(File.ReadLines(Path.Combine(localKeys, track.Name + ".csv")), out LocalKeyTimeline timeline))
        {
            localOnKey = timeline.ShareOfSettledTime(statistics.SettledKeySpans, (shown, local) => shown == local);
            localMixable = timeline.ShareOfSettledTime(statistics.SettledKeySpans, KeyComparison.IsHarmonicallyCompatible);
        }

        MusicalKey? oracleKey = null;
        if (worker.Oracle is not null)
        {
            IReadOnlyList<TimedReading> oracleReadings = AudioReplay.Run(
                samples, worker.Oracle, options.WindowSeconds, analyzerOptions, options.ReplayStage);
            oracleKey = ReplayStatistics.From(oracleReadings, duration).MostDisplayed;
        }

        var result = new TrackResult(track, statistics, overall, mirex, onKey, mixable, oracleKey, localOnKey, localMixable);

        string relation = track.Key is { } tk && overall is { } k && k != tk
            ? $"  ({ResultMeasures.DescribeRelation(KeyComparison.Classify(tk, k))})"
            : string.Empty;
        string settle = statistics.FirstSettledAtSeconds is { } s ? Invariant.Format($"{s:F0} s") : "never";
        string oracle = worker.Oracle is null ? string.Empty
            : oracleKey == overall ? "  [oracle agrees]"
            : $"  [oracle: {oracleKey?.Name ?? "-"}]";

        lines.Add(
            Invariant.Format($"{track.Key?.Name ?? "-",-10} {overall?.Name ?? "-",-10} ") +
            Invariant.Format($"{FormatScore(result.Mirex, "F2"),5} {FormatScore(result.OnKey, "P0"),7} {FormatScore(result.Mixable, "P0"),8} ") +
            Invariant.Format($"{settle,7} {DescribeTempo(track.Bpm, statistics.TypicalBpm),15}  ") +
            Invariant.Format($"{track.Name}{relation}{oracle}"));

        return new TrackOutcome(
            result, lines, track.Key is null ? [] : statistics.SettledKeySpans, keyTimes, recorder?.Lines(track.Name, track.Key, readings));
    }

    /// <summary><c>--export-features</c>: every track's lines, in manifest order whatever the number of workers.</summary>
    private static void WriteFeatures(TrackOutcome[] outcomes, CommandLineOptions options)
    {
        if (options.ExportFeaturesPath is not { } path)
        {
            return;
        }

        List<string> lines = [.. outcomes.SelectMany(o => o.FeatureLines ?? [])];
        string? directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (directory is not null)
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllLines(path, lines);
        Console.WriteLine($"Features    : {lines.Count:N0} analyses written to {path}");
    }

    private static void PrintLines(TrackOutcome outcome)
    {
        foreach (string line in outcome.Lines)
        {
            Console.WriteLine(line);
        }
    }

    /// <summary><c>--one-shot</c>: hands the detector each whole track in a single call and scores its answer: no windows, no smoothing,
    /// no clock, the way S-KEY's paper evaluates it, so the result says what the model does with all the audio at once.</summary>
    public static int OneShot(string path, IReadOnlyList<EvalWorker> workers, CommandLineOptions options)
    {
        List<LabelledTrack>? tracks = LabelledTrack.Discover(path, out int unlabelled, options.LabelsFromTags);
        if (tracks is null)
        {
            return 2;
        }

        Console.WriteLine($"One shot: {tracks.Count} labelled track(s), each analysed whole" +
                          (unlabelled > 0 ? $"; skipping {unlabelled} without a usable key or BPM." : "."));
        Console.WriteLine();
        Console.WriteLine($"{"Truth",-10} {"Answer",-10} {"MIREX",5}  Track");

        var stopwatch = Stopwatch.StartNew();
        List<LabelledTrack> keyed = [.. tracks.Where(t => t.Key is not null)];
        TrackOutcome[] outcomes = OrderedWork.Run(
            keyed, workers, (track, worker) => AnalyseWhole(track, worker, options.ExportFeaturesPath is not null), PrintLines);
        List<TrackResult> results = [.. outcomes.Where(o => o.Result is not null).Select(o => o.Result!)];
        WriteFeatures(outcomes, options);

        if (results.Count == 0)
        {
            Console.Error.WriteLine("Nothing to score.");
            return 3;
        }

        Console.WriteLine();
        PrintSummary(results, keyDetectorName: null, oracleDetector: null);

        IReadOnlyList<GroupSummary>? groups = BuildGroups(results);
        PrintGroups(groups);

        return Conclude(results, groups, calibration: null, transitions: null, stopwatch, options, workers[0].Key.Name);
    }

    private static TrackOutcome AnalyseWhole(LabelledTrack track, EvalWorker worker, bool exportFeatures)
    {
        MusicalKey trueKey = track.Key!.Value;
        FeatureRecordingKeyDetector? recorder = exportFeatures ? new FeatureRecordingKeyDetector(worker.Key, worker.Companions) : null;
        IKeyDetector keyDetector = (IKeyDetector?)recorder ?? worker.Key;
        MusicalKey answer;
        try
        {
            float[] samples = AudioFileMonoSource.ReadAll(track.Path, keyDetector.RequiredSampleRate);
            if (!keyDetector.TryAnalyze(samples, out KeyScores? scores) || scores is null)
            {
                return new TrackOutcome(null, [$"{trueKey.Name,-10} {"none",-10} {"",5}  {track.Name}"], [], []);
            }

            answer = scores.Best;
        }
        catch (Exception exception)
        {
            return new TrackOutcome(null, [$"{trueKey.Name,-10} {"unreadable",-10} {"",5}  {track.Name}: {exception.Message}"], [], []);
        }

        double mirex = KeyComparison.MirexScore(trueKey, answer);
        string relation = answer != trueKey ? $"  ({ResultMeasures.DescribeRelation(KeyComparison.Classify(trueKey, answer))})" : string.Empty;
        return new TrackOutcome(
            new TrackResult(track, null, answer, mirex, null, null, null),
            [Invariant.Format($"{trueKey.Name,-10} {answer.Name,-10} {mirex,5:F2}  {track.Name}{relation}")],
            [],
            [],
            recorder?.WholeTrackLines(track.Name, trueKey));
    }

    /// <summary>Scores another tool's key predictions against the same labels, with the same scorer and report as a replay. No audio is
    /// read and no detector runs, so it needs no model. Tracks the file has no prediction for are left out of the means, and counted.</summary>
    public static int Score(string path, string predictionsPath, CommandLineOptions options)
    {
        if (!File.Exists(predictionsPath))
        {
            Console.Error.WriteLine($"Not found: {predictionsPath}");
            return 2;
        }

        List<LabelledTrack>? tracks = LabelledTrack.Discover(path, out int unlabelled, options.LabelsFromTags);
        if (tracks is null)
        {
            return 2;
        }

        ExternalPredictions predictions = ExternalPredictions.Parse(File.ReadLines(predictionsPath));
        Console.WriteLine($"Scoring {Path.GetFileName(predictionsPath)}: {predictions.Count} prediction(s) against {tracks.Count} labelled track(s)" +
                          (unlabelled > 0 ? $"; skipping {unlabelled} without a usable key or BPM." : "."));
        Console.WriteLine();
        Console.WriteLine($"{"Truth",-10} {"Predicted",-10} {"MIREX",5}  Track");

        var stopwatch = Stopwatch.StartNew();
        var results = new List<TrackResult>();
        var missing = new List<string>();
        foreach (LabelledTrack track in tracks.Where(t => t.Key is not null))
        {
            MusicalKey trueKey = track.Key!.Value;
            if (!predictions.TryGet(Path.GetFileName(track.Path), out MusicalKey predicted))
            {
                missing.Add(track.Name);
                continue;
            }

            double mirex = KeyComparison.MirexScore(trueKey, predicted);
            results.Add(new TrackResult(track, null, predicted, mirex, null, null, null));

            string relation = predicted != trueKey
                ? $"  ({ResultMeasures.DescribeRelation(KeyComparison.Classify(trueKey, predicted))})"
                : string.Empty;
            Console.WriteLine(Invariant.Format($"{trueKey.Name,-10} {predicted.Name,-10} {mirex,5:F2}  {track.Name}{relation}"));
        }

        if (missing.Count > 0)
        {
            string names = string.Join(", ", missing.Take(5)) + (missing.Count > 5 ? ", ..." : string.Empty);
            Console.Error.WriteLine($"No prediction for {missing.Count} track(s), left out of the scores: {names}");
        }

        if (results.Count == 0)
        {
            Console.Error.WriteLine("Nothing to score: no track matched a prediction by name.");
            return 3;
        }

        Console.WriteLine();
        PrintSummary(results, keyDetectorName: null, oracleDetector: null);

        IReadOnlyList<GroupSummary>? groups = BuildGroups(results);
        PrintGroups(groups);

        return Conclude(results, groups, calibration: null, transitions: null, stopwatch, options,
            $"predictions ({Path.GetFileName(predictionsPath)})");
    }

    private static void PrintSummary(List<TrackResult> results, string? keyDetectorName, IKeyDetector? oracleDetector)
    {
        List<TrackResult> keyResults = [.. results.Where(r => r.Track.Key is not null)];
        if (keyResults.Count > 0)
        {
            Console.WriteLine(Invariant.Format(
                $"Key   - tracks: {keyResults.Count}   overall correct: {keyResults.Count(r => r.Overall == r.Track.Key)} ") + Invariant.Format(
                $"({keyResults.Average(r => r.Overall == r.Track.Key ? 1.0 : 0.0):P0})   mean MIREX: {keyResults.Average(r => r.Mirex!.Value):F3}"));

            // On-key time and settle time exist only where a detector replayed the audio.
            List<TrackResult> replayed = [.. keyResults.Where(r => r.Statistics is not null)];
            if (replayed.Count > 0)
            {
                double medianSettle = ResultMeasures.NaNFreeMedian(replayed.Select(r => r.Statistics!.FirstSettledAtSeconds ?? double.NaN));
                Console.WriteLine(
                    Invariant.Format($"        mean on-key time: {replayed.Average(r => r.OnKey!.Value):P0}   mean mixable time: ") +
                    Invariant.Format($"{replayed.Average(r => r.Mixable!.Value):P0}   ") +
                    Invariant.Format($"median settle: {medianSettle:F0} s"));
                Console.WriteLine($"        key changes per minute on display: {FormatScore(ResultMeasures.KeyChangesPerMinute(replayed), "F2")}");

                List<TrackResult> local = [.. replayed.Where(r => r.LocalOnKey is not null)];
                if (local.Count > 0)
                {
                    Console.WriteLine(
                        Invariant.Format($"        against the key of each moment ({local.Count} tracks with a timeline): ") +
                        Invariant.Format($"on-key time {local.Average(r => r.LocalOnKey!.Value):P0}   ") +
                        Invariant.Format($"mixable time {local.Average(r => r.LocalMixable!.Value):P0}"));
                }
            }

            Console.WriteLine(Invariant.Format(
                $"        counting a fifth below too (the S-KEY paper's rule): {ResultMeasures.MeanMirexBothFifths(keyResults):F3}   ")
                    + Invariant.Format(
                $"key signature right (the Camelot number, either letter): {ResultMeasures.KeySignatureShare(keyResults):P0}"));

            var errors = keyResults
                .Where(r => r.Overall is { } k && k != r.Track.Key)
                .GroupBy(r => KeyComparison.Classify(r.Track.Key!.Value, r.Overall!.Value))
                .OrderByDescending(g => g.Count())
                .Select(g => $"{ResultMeasures.DescribeRelation(g.Key)} x{g.Count()}");
            Console.WriteLine($"        errors: {string.Join(", ", errors.DefaultIfEmpty("none"))}");
        }

        var tempoResults = results.Where(r => r.Track.Bpm is not null && r.Statistics is not null).ToList();
        if (tempoResults.Count > 0)
        {
            int accurate = tempoResults.Count(r => r.Statistics!.TypicalBpm is { } bpm && TempoComparison.IsAccurate(r.Track.Bpm!.Value, bpm));
            int upToOctave = tempoResults.Count(r => r.Statistics!.TypicalBpm is { } bpm
                && TempoComparison.IsAccurateUpToOctave(r.Track.Bpm!.Value, bpm));
            Console.WriteLine(Invariant.Format(
                $"Tempo - tracks: {tempoResults.Count}   within 4%: {accurate} ({(double)accurate / tempoResults.Count:P0})   ") + Invariant.Format(
                $"allowing octave errors: {upToOctave} ({(double)upToOctave / tempoResults.Count:P0})"));
        }

        if (oracleDetector is not null)
        {
            var oracleResults = results.Where(r => r.Overall is not null && r.OracleKey is not null).ToList();
            if (oracleResults.Count > 0)
            {
                int agree = oracleResults.Count(r => r.OracleKey == r.Overall);
                Console.WriteLine(Invariant.Format(
                    $"Oracle ({oracleDetector.Name}) - agrees with {keyDetectorName} on: {agree}/{oracleResults.Count} ") + Invariant.Format(
                    $"({(double)agree / oracleResults.Count:P0})"));
            }
        }
    }

    /// <summary>How long the key detector took per analysis: what a longer window costs. With a readings cache most answers are read from
    /// the file, so the times then say nothing about the detector.</summary>
    private static void PrintKeyTime(List<double> milliseconds, bool cached, int workers)
    {
        if (milliseconds.Count == 0)
        {
            return;
        }

        milliseconds.Sort();
        double median = Statistics.UpperMedian(CollectionsMarshal.AsSpan(milliseconds));
        double p95 = milliseconds[(int)Math.Min(milliseconds.Count - 1, Math.Floor(milliseconds.Count * 0.95))];
        Console.WriteLine(Invariant.Format(
            $"Key detector time per analysis: median {median:F1} ms, 95th percentile {p95:F1} ms over {milliseconds.Count} analyses") +
            (cached ? " (a readings cache is in use: answers read from it take no time, so these are not the detector's)" : string.Empty) +
            (workers > 1 ? Invariant.Format($" ({workers} workers shared the CPU: time a single analysis alone, without --jobs)") : string.Empty));
    }

    /// <summary>The tail every run shares: timing, the machine-readable report, and the baseline comparison.</summary>
    private static int Conclude(
        List<TrackResult> results, IReadOnlyList<GroupSummary>? groups, CalibrationSummary? calibration,
        TransitionSummary? transitions, Stopwatch stopwatch, CommandLineOptions options, string keyDetector)
    {
        Console.WriteLine(Invariant.Format($"Took {stopwatch.Elapsed.TotalSeconds:F0} s."));

        EvalReport report = EvalReportBuilder.Build(results, groups, calibration, transitions, options.Gaps?.ToString(), options.EvalSettings) with
        {
            KeyDetector = keyDetector,
        };

        if (options.OutPath is { } outPath)
        {
            EvalReportFile.Write(report, outPath);
            Console.WriteLine($"Wrote {outPath}");
        }

        if (options.ComparePath is { } comparePath)
        {
            EvalReport? baseline = EvalReportFile.Read(comparePath);
            if (baseline is null)
            {
                return 2;
            }

            return EvaluationComparison.Compare(baseline, report, options.FailThreshold) ? 0 : 4;
        }

        return 0;
    }

    /// <summary>The most folders worth a per-folder table: a genre list, not a library of artist folders.</summary>
    private const int MaxGroups = 24;

    /// <summary>Per-folder results, when the corpus is organised into folders (the genres of GTZAN and Ballroom). Null for a single
    /// folder, or for so many that it is not a genre split.</summary>
    private static List<GroupSummary>? BuildGroups(List<TrackResult> results)
    {
        List<IGrouping<string, TrackResult>> groups =
            [.. results.GroupBy(r => r.Track.FolderName ?? string.Empty, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key,
                StringComparer.OrdinalIgnoreCase)];
        if (groups.Count < 2 || groups.Count > MaxGroups)
        {
            return null;
        }

        return
        [
            .. groups.Select(g =>
            {
                List<TrackResult> keyed = [.. g.Where(r => r.Track.Key is not null)];
                List<TrackResult> tempoed = [.. g.Where(r => r.Track.Bpm is not null && r.Statistics is not null)];
                return new GroupSummary
                {
                    Name = g.Key,
                    TrackCount = g.Count(),
                    KeyTrackCount = keyed.Count > 0 ? keyed.Count : null,
                    KeyExactShare = keyed.Count > 0 ? keyed.Average(r => r.Overall == r.Track.Key ? 1.0 : 0.0) : null,
                    MeanMirex = keyed.Count > 0 ? keyed.Average(r => r.Mirex!.Value) : null,
                    TempoTrackCount = tempoed.Count > 0 ? tempoed.Count : null,
                    TempoAccurateShare = tempoed.Count > 0
                        ? tempoed.Average(r => r.Statistics!.TypicalBpm is { } b && TempoComparison.IsAccurate(r.Track.Bpm!.Value, b) ? 1.0 : 0.0)
                        : null,
                    TempoAccurateUpToOctaveShare = tempoed.Count > 0
                        ? tempoed.Average(r => r.Statistics!.TypicalBpm is { } b && TempoComparison.IsAccurateUpToOctave(r.Track.Bpm!.Value,
                            b) ? 1.0 : 0.0)
                        : null,
                };
            }),
        ];
    }

    private static void PrintGroups(IReadOnlyList<GroupSummary>? groups)
    {
        if (groups is null)
        {
            return;
        }

        Console.WriteLine();
        Console.WriteLine("By folder (genre, for GTZAN and Ballroom):");
        int width = Math.Max(8, groups.Max(g => g.Name.Length));
        foreach (GroupSummary group in groups)
        {
            string key = group.KeyTrackCount is { } n
                ? Invariant.Format($"key: {n,3} tracks, {group.KeyExactShare:P0} exact, MIREX {group.MeanMirex:F3}")
                : string.Empty;
            string tempo = group.TempoTrackCount is { } m
                ? Invariant.Format($"tempo: {m,3} tracks, within 4% {group.TempoAccurateShare:P0}, allowing octave ") +
                    Invariant.Format($"{group.TempoAccurateUpToOctaveShare:P0}")
                : string.Empty;
            Console.WriteLine($"  {group.Name.PadRight(width)}  {(key.Length > 0 && tempo.Length > 0 ? key + "   " + tempo : key + tempo)}");
        }
    }

    /// <summary>How sure the display said it was against how often it was right, in confidence bands, over settled display time. Null when
    /// the run had no key labels.</summary>
    private static CalibrationSummary? BuildCalibration(CalibrationTable key, CalibrationTable camelot, CalibrationTable relative)
    {
        if (key.TotalSeconds <= 0)
        {
            return null;
        }

        static List<CalibrationBandReport> Reports(CalibrationTable table) =>
        [
            .. table.Bands
                .Where(b => b.HitRate is not null)
                .Select(b => new CalibrationBandReport
                {
                    Lower = b.Lower,
                    Upper = b.Upper,
                    Seconds = b.Seconds,
                    MeanConfidence = b.MeanConfidence!.Value,
                    HitRate = b.HitRate!.Value,
                }),
        ];

        return new CalibrationSummary { Key = Reports(key), Camelot = Reports(camelot), Relative = Reports(relative) };
    }

    private static void PrintCalibration(CalibrationSummary? calibration)
    {
        if (calibration is null)
        {
            return;
        }

        Console.WriteLine();
        Console.WriteLine("Calibration - how sure the display said it was, against how often it was right (settled time):");
        PrintBands("key", "the key shown was exactly right", calibration.Key);
        PrintBands("Camelot", "the key shown was right or its relative", calibration.Camelot);
        if (calibration.Relative is { Count: > 0 } relative)
        {
            PrintBands(
                "Camelot",
                Invariant.Format($"the same, while the key's own confidence was below {KeyCertaintyScale.Fused.FairlySureAt:F2}: the relative grade"),
                relative);
        }
    }

    private static void PrintBands(string name, string meaning, IReadOnlyList<CalibrationBandReport> bands)
    {
        Console.WriteLine($"  {name} confidence ({meaning}):");
        Console.WriteLine($"    {"band",-11} {"said",5} {"right",6} {"time",8}");
        foreach (CalibrationBandReport band in bands)
        {
            Console.WriteLine(Invariant.Format($"    {band.Lower:F2}-{band.Upper:F2} {band.MeanConfidence,5:P0} {band.HitRate,6:P0} ") +
                Invariant.Format($"{band.Seconds,7:F0}s"));
        }
    }

    private static string FormatScore(double? value, string format) =>
        value is { } v ? v.ToString(format, CultureInfo.InvariantCulture) : "-";

    private static string DescribeTempo(double? truth, double? shown)
    {
        string shownText = shown is { } s ? Invariant.Format($"{s:F1}") : "-";
        if (truth is not { } t)
        {
            return shownText;
        }

        string mark = shown is { } value
            ? TempoComparison.IsAccurate(t, value) ? "ok" : TempoComparison.IsAccurateUpToOctave(t, value) ? "oct" : "x"
            : "x";
        return Invariant.Format($"{t:F0}->{shownText} {mark}");
    }
}

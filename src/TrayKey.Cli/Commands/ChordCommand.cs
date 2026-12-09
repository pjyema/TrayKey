// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;
using TrayKey.Audio;
using TrayKey.Cli.Reports;
using TrayKey.Cli.Scoring;
using TrayKey.Core.Chords;
using TrayKey.Core.Song;
using TrayKey.Evaluation;
using TrayKey.KeyDetection;
using TrayKey.TempoDetection;

namespace TrayKey.Cli.Commands;

/// <summary><c>--eval &lt;manifest or folder&gt; --chords</c>: the chords the whole-song analysis finds in each track, scored against a <c>.lab</c>
/// reference where the manifest gives one, and always measured for how steady they are.</summary>
internal static class ChordCommand
{
    private sealed record Entry(string AudioPath, string? ReferencePath);

    private sealed record Outcome(ChordTrackReport Report, ChordCertainty Certainty, string Row);

    public static int Run(string evalPath, CommandLineOptions options, KeyDetectors detectors)
    {
        if (!ModelLocator.TryReadChordModel(out ChordModelData? chordModel, out string chordReason))
        {
            Console.Error.WriteLine($"No chord model: {chordReason}");
            return 2;
        }

        BeatModel? beatModel = null;
        string? beatNote = null;
        if (!ModelLocator.TryReadBeatModel(out string beatJson, out string beatReason))
        {
            beatNote = $"no beat model ({beatReason})";
        }
        else if (!BeatModel.TryParse(beatJson, out beatModel, out string unreadable))
        {
            beatNote = $"the beat model cannot be read ({unreadable})";
        }

        IReadOnlyList<Entry>? entries = ReadEntries(evalPath);
        if (entries is null)
        {
            return 2;
        }

        // Each worker has a key detector of its own: they keep scratch buffers between calls and are not thread-safe.
        List<IKeyDetector?> workers = [];
        for (int worker = 0; worker < options.Jobs; worker++)
        {
            workers.Add(detectors.Create(worker, out _));
        }

        Console.WriteLine($"Chords      : madmom 2016 chord CNN (ONNX), whole file{(beatNote is null ? string.Empty : $"; beats: {beatNote}")}");
        Console.WriteLine($"Evaluation  : {Path.GetFileName(evalPath)}, {entries.Count} track(s), {options.Jobs} worker(s)");
        Console.WriteLine();
        Console.WriteLine($"{"MajMin",6} {"Root",6} {"Over",6} {"Under",6} {"Chg/min",7} {"Return",6} {"OnBeat",6} {"Diaton",6}  Track");

        Outcome?[] outcomes = OrderedWork.Run(
            entries,
            workers,
            (entry, key) => EvaluateTrack(entry, key, chordModel, beatModel, options),
            outcome =>
            {
                if (outcome is not null)
                {
                    Console.WriteLine(outcome.Row);
                }
            });
        detectors.ReportCaches();

        // Sorted by name, so that the report is the same for any number of workers.
        Outcome[] finished = [.. outcomes.OfType<Outcome>().OrderBy(outcome => outcome.Report.Name, StringComparer.Ordinal)];
        if (finished.Length == 0)
        {
            Console.Error.WriteLine("Nothing to score: no track could be read.");
            return 3;
        }

        ChordTrackReport[] done = [.. finished.Select(outcome => outcome.Report)];
        ChordCertainty certainty = ChordCertainty.Sum(finished.Select(outcome => outcome.Certainty));
        ChordTrackReport[] scored = [.. done.Where(track => track.Score is not null)];
        ChordSteadinessScore mean = ChordSteadiness.Mean([.. done.Select(track => track.Steadiness)]);
        ChordSteadinessScore median = ChordSteadiness.Median([.. done.Select(track => track.Steadiness)]);
        ChordPool? pooled = scored.Length == 0 ? null : ChordPool.Of([.. scored.Select(track => track.Score!)]);
        ChordConfusionSeconds? confusion = scored.Length == 0 ? null : ChordConfusionSeconds.Sum(scored.Select(track => track.Confusion!));

        Console.WriteLine();
        if (pooled is not null && confusion is not null)
        {
            Console.WriteLine(Invariant.Format($"{pooled.Tracks} track(s)   majmin: mean {pooled.MeanMajMin:F3}, ") +
                Invariant.Format($"weighted by time {pooled.WeightedMajMin:F3}   ") +
                Invariant.Format($"root: mean {pooled.MeanRoot:F3}, weighted {pooled.WeightedRoot:F3}"));
            Console.WriteLine(Invariant.Format($"segmentation: over {pooled.MeanOverSegmentation:F3}, under {pooled.MeanUnderSegmentation:F3}, ") +
                Invariant.Format($"worse of the two {pooled.MeanSegmentation:F3}"));
            IReadOnlyList<double> shares = confusion.Shares();
            Console.WriteLine(Invariant.Format($"wrong time ({confusion.Wrong:F0} s) by kind: parallel {shares[0]:P0}, ") +
                Invariant.Format($"relative {shares[1]:P0}, fifth {shares[2]:P0}, semitone {shares[3]:P0}, ") +
                Invariant.Format($"missed {shares[4]:P0}, false {shares[5]:P0}, other {shares[6]:P0}"));
        }

        Console.WriteLine(Describe("steadiness, mean  ", mean));
        Console.WriteLine(Describe("steadiness, median", median));

        double? unsureBelow = pooled is null ? null : certainty.UnsureBelow();
        double unsureShare = certainty.ShareShownBelow(ChordSegments.UnsureBelow);
        PrintCertainty(certainty, unsureBelow, unsureShare);

        var report = new ChordReport
        {
            GeneratedAt = DateTimeOffset.UtcNow,
            Source = Path.GetFileName(evalPath),
            Tracks = done,
            Pooled = pooled,
            Confusion = confusion,
            ConfusionShares = confusion?.Shares(),
            MeanSteadiness = mean,
            Certainty = certainty,
            UnsureBelow = unsureBelow,
            UnsureBelowInUse = ChordSegments.UnsureBelow,
            UnsureShare = unsureShare,
            Settings = options.ChordSettings,
            Machine = MachineDescription.Current,
        };

        if (options.OutPath is { } outPath)
        {
            ReportFile.Write(report, outPath);
            Console.WriteLine($"Wrote {outPath}");
        }

        if (options.ComparePath is { } baselinePath)
        {
            ChordReport? baseline = ChordReportFile.Read(baselinePath);
            return baseline is null ? 2 : ChordComparison.Compare(baseline, report);
        }

        return 0;
    }

    private static string Percent(double? value) => value is { } share ? share.ToString("P0", CultureInfo.InvariantCulture) : "-";

    private static string Fixed(double? value) => value is { } number ? number.ToString("F3", CultureInfo.InvariantCulture) : "-";

    private static string Describe(string label, ChordSteadinessScore steadiness) =>
        Invariant.Format($"{label}: {steadiness.ChangesPerMinute:F1} changes a minute, short {steadiness.ShortShare:P0}, ") +
        Invariant.Format($"flicker {steadiness.ReturnShare:P1}, on the beat {Percent(steadiness.OnBeatShare)}, ") +
        Invariant.Format($"no chord {steadiness.NoChordShare:P0}, in the key {Percent(steadiness.DiatonicShare)}");

    /// <summary>The bins of certainty, the level they give when there was a reference, and how much of the time is unsure at the level the
    /// analysis ran with.</summary>
    private static void PrintCertainty(ChordCertainty certainty, double? unsureBelow, double unsureShare)
    {
        Console.WriteLine();
        Console.WriteLine($"{"Certainty",-9} {"Shown s",9} {"Share",6} {"Scored s",9} {"Right",6}");
        double shown = certainty.ShownSeconds.Sum();
        IReadOnlyList<double?> right = certainty.ShareRight;
        for (int bin = 0; bin < ChordCertainty.Bins; bin++)
        {
            double from = bin / (double)ChordCertainty.Bins;
            double share = shown > 0 ? certainty.ShownSeconds[bin] / shown : 0;
            Console.WriteLine(
                Invariant.Format($"{from:F1}-{from + 0.1:F1}   {certainty.ShownSeconds[bin],9:F0} {share,6:P0} ") +
                Invariant.Format($"{certainty.ScoredSeconds[bin],9:F0} {Percent(right[bin]),6}"));
        }

        if (unsureBelow is { } level)
        {
            Console.WriteLine(Invariant.Format($"unsure below, by these bins: {level:F1} ({certainty.ShareShownBelow(level):P1} of the time shown)"));
        }

        Console.WriteLine(Invariant.Format($"unsure below, in use: {ChordSegments.UnsureBelow:F1} ({unsureShare:P1} of the time shown)"));
    }

    private static List<Entry>? ReadEntries(string path)
    {
        if (Directory.Exists(path))
        {
            return
            [
                .. Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
                    .Where(file => AudioFileMonoSource.SupportedExtensions.Contains(Path.GetExtension(file)))
                    .Order(StringComparer.OrdinalIgnoreCase)
                    .Select(file => new Entry(file, null)),
            ];
        }

        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"Not found: {path}");
            return null;
        }

        string baseDirectory = Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".";
        var entries = new List<Entry>();
        try
        {
            foreach (ManifestLine line in ReferenceManifest.Lines(File.ReadLines(path)))
            {
                if (line.Fields.Count is < 1 or > 2 || line.Fields[0].Length == 0)
                {
                    Console.Error.WriteLine($"{path}: line {line.Number}: expected \"audio\" or \"audio | reference.lab\": \"{line.Text}\"");
                    return null;
                }

                bool hasReference = line.Fields.Count == 2 && line.Fields[1].Length > 0 && line.Fields[1] != "-";
                entries.Add(new Entry(
                    ReferenceManifest.ResolvePath(line.Fields[0], baseDirectory),
                    hasReference ? ReferenceManifest.ResolvePath(line.Fields[1], baseDirectory) : null));
            }
        }
        catch (IOException exception)
        {
            Console.Error.WriteLine($"{path}: {exception.Message}");
            return null;
        }

        return entries;
    }

    private static Outcome? EvaluateTrack(Entry entry, IKeyDetector? key, ChordModelData chordModel, BeatModel? beatModel, CommandLineOptions options)
    {
        string name = Path.GetFileName(entry.AudioPath);
        try
        {

            // A detuned file is decoded at another rate and read as if it were the model's: its pitch rises and it gets shorter by the same
            // ratio, so the reference's times shrink with it.
            int decodeRate = options.ChordDetuneCents is { } cents ? ChordMeasuring.DecodeRate(cents) : KeyCommand.AnalysisSampleRate;
            float[] samples = AudioFileMonoSource.ReadAll(entry.AudioPath, decodeRate);
            if (options.ChordGainDb is { } decibels)
            {
                float gain = (float)ChordMeasuring.GainFactor(decibels);
                for (int i = 0; i < samples.Length; i++)
                {
                    samples[i] *= gain;
                }
            }

            IReadOnlyList<LabeledInterval>? reference = entry.ReferencePath is null ? null : LabFile.Read(File.ReadLines(entry.ReferencePath));
            if (reference is not null && options.ChordDetuneCents is { } detune)
            {
                reference = ChordMeasuring.ScaleTimes(reference, ChordMeasuring.TimeRatio(detune));
            }

            // The analysis disposes what it is given, so a song gets its own beat follower, chord detector and tempo detector.
            SongReport report = SongAnalyzer.Analyze(
                samples,
                KeyCommand.AnalysisSampleRate,
                () => AnalyseCommand.MakeParts(
                    key,
                    new SpectralFluxTempoDetector(KeyCommand.AnalysisSampleRate, options.ToTempoOptions()),
                    beatModel is null ? null : new MadmomBeatFollower(beatModel),
                    chordModel,
                    options),
                null,
                CancellationToken.None);

            IReadOnlyList<ChordSegment> chords = report.Chords ?? [];
            ChordSteadinessScore steadiness = ChordSteadiness.Of(chords, report.BeatSeconds, report.Key?.Key, report.DurationSeconds);
            ChordScore? score = null;
            ChordConfusionSeconds? confusion = null;
            IReadOnlyList<LabeledInterval> estimate = ChordLabels.Intervals(chords);
            if (reference is not null)
            {
                score = ChordScoring.Score(reference, estimate);
                confusion = ChordConfusion.Of(reference, estimate);
            }

            ChordCertainty certainty = ChordCertainty.Of(estimate, [.. chords.Select(segment => segment.Confidence)], reference);

            string row = Invariant.Format($"{Fixed(score?.MajMin),6} {Fixed(score?.Root),6} {Fixed(score?.OverSegmentation),6} ") +
                Invariant.Format($"{Fixed(score?.UnderSegmentation),6} {steadiness.ChangesPerMinute,7:F1} {steadiness.ReturnShare,6:P0} ") +
                Invariant.Format($"{Percent(steadiness.OnBeatShare),6} {Percent(steadiness.DiatonicShare),6}  {name}");
            return new Outcome(new ChordTrackReport(name, report.DurationSeconds, score, confusion, steadiness), certainty, row);
        }
        catch (Exception exception) when (exception is IOException or FormatException or ArgumentException or InvalidDataException
            or NotSupportedException or SongTooLongException or System.Runtime.InteropServices.COMException)
        {
            Console.Error.WriteLine($"{name}: {exception.Message}");
            return null;
        }
    }
}

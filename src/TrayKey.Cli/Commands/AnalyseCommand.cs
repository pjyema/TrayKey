// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;
using System.Text.Json;
using TrayKey.Audio;
using TrayKey.ChordDetection;
using TrayKey.Cli.Scoring;
using TrayKey.Core.Chords;
using TrayKey.Core.Song;
using TrayKey.Evaluation;
using TrayKey.KeyDetection;
using TrayKey.TempoDetection;

namespace TrayKey.Cli.Commands;

/// <summary><c>--analyse</c>: one song analysed whole, with the same engine the analysis window runs (<see cref="SongAnalyzer"/>), and printed:
/// the standing proof that the engine needs no window, and the way to judge it on a song without one.</summary>
internal static class AnalyseCommand
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>A key detector the analysis may use and may not dispose: the CLI made it and disposes it with the others.</summary>
    internal sealed class LentKeyDetector(IKeyDetector inner) : IKeyDetector
    {
        public string Name => inner.Name;

        public string Identity => inner.Identity;

        public int RequiredSampleRate => inner.RequiredSampleRate;

        public int MinimumSampleCount => inner.MinimumSampleCount;

        public bool TryAnalyze(ReadOnlySpan<float> monoSamples, out KeyScores? scores) => inner.TryAnalyze(monoSamples, out scores);

        public void Dispose()
        {
        }
    }

    public static int Run(string path, IKeyDetector? keyDetector, ITempoDetector tempoDetector, CommandLineOptions options, KeyDetectors detectors)
    {
        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"File not found: {path}");
            return 2;
        }

        // The listing goes to the error stream with --json, so that the output is the report and nothing else.
        TextWriter notes = options.Json ? Console.Error : Console.Out;
        var total = Stopwatch.StartNew();
        float[] samples;
        try
        {
            samples = AudioFileMonoSource.ReadAll(path, KeyCommand.AnalysisSampleRate);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Cannot read {path}: {exception.Message}");
            return 2;
        }

        TimeSpan read = total.Elapsed;
        MadmomBeatFollower? beats = MakeBeatFollower(notes);
        ChordModelData? chordModel = ModelLocator.TryReadChordModel(out ChordModelData? model, out string chordReason) ? model : null;
        if (chordModel is null)
        {
            notes.WriteLine($"Chords      : no chord model ({chordReason})");
        }

        SongReport report;
        try
        {
            report = SongAnalyzer.Analyze(
                samples,
                KeyCommand.AnalysisSampleRate,
                () => MakeParts(keyDetector, tempoDetector, beats, chordModel, options),
                null,
                CancellationToken.None);
        }
        catch (SongTooLongException tooLong)
        {
            Console.Error.WriteLine(tooLong.Message);
            return 2;
        }

        TimeSpan analysed = total.Elapsed - read;
        if (options.LabPath is { } labPath)
        {
            if (report.Chords is null)
            {
                Console.Error.WriteLine($"No chords to write to {labPath}: there is no chord model.");
                return 2;
            }

            File.WriteAllText(labPath, LabFile.Write(ChordLabels.Intervals(report.Chords)));
            notes.WriteLine($"Wrote {labPath}");
        }

        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(Describe(report, path), Indented));
            return 0;
        }

        Print(report, path);
        Console.WriteLine(Invariant.Format(
            $"Took        : {total.Elapsed.TotalSeconds:F1} s (reading {read.TotalSeconds:F1} s, analysing {analysed.TotalSeconds:F1} s)"));
        detectors.ReportCaches();
        return 0;
    }

    /// <summary>The detectors one analysis runs. The analysis disposes what it is given, so the key detector is lent and the rest are made for
    /// each song by the caller.</summary>
    internal static SongAnalyzerParts MakeParts(
        IKeyDetector? keyDetector, ITempoDetector tempoDetector, MadmomBeatFollower? beats, ChordModelData? chordModel, CommandLineOptions options) =>
        new(
            keyDetector is null ? null : new LentKeyDetector(keyDetector),
            tempoDetector,
            beats,
            chordModel is null ? null : new MadmomOnnxChordDetector(chordModel),
            chordModel?.Crf,
            new ChromaProfiler(KeyCommand.AnalysisSampleRate),
            options.ToAnalyzerOptions(),
            options.WindowSeconds,
            options.ToChordOptions());

    internal static MadmomBeatFollower? MakeBeatFollower(TextWriter notes)
    {
        if (!ModelLocator.TryReadBeatModel(out string json, out string reason))
        {
            notes.WriteLine($"Beats       : no beat model ({reason})");
            return null;
        }

        if (!BeatModel.TryParse(json, out BeatModel? model, out string unreadable))
        {
            notes.WriteLine($"Beats       : the beat model cannot be read ({unreadable})");
            return null;
        }

        return new MadmomBeatFollower(model);
    }

    private static void Print(SongReport report, string path)
    {
        Console.WriteLine($"Source      : {path}");
        Console.WriteLine(Invariant.Format($"Length      : {report.DurationSeconds:F1} s"));

        // The same words as --file's summary, so that the two can be compared by eye.
        Console.WriteLine(report.Key is { } key
            ? Invariant.Format($"Key         : {key.Key.Name} {key.Key.Camelot} ({key.Confidence:P0} sure)")
            : "Key         : none");
        Console.WriteLine(report.Tempo is { } tempo ? Invariant.Format($"Tempo       : {tempo.Bpm:F1} BPM") : "Tempo       : none");

        if (report.KeySections.Count > 1)
        {
            Console.WriteLine("Key changes :");
            foreach (KeySection section in report.KeySections)
            {
                Console.WriteLine($"  {Clock(section.StartSeconds)} - {Clock(section.EndSeconds)}  {section.Key.Name} {section.Key.Camelot}");
            }
        }
        else
        {
            Console.WriteLine("Key changes : none");
        }

        Console.WriteLine($"Beats       : {report.BeatSeconds.Count}");
        if (report.Chords is { } chords)
        {
            Console.WriteLine($"Chords      : {chords.Count}");
            foreach (ChordSegment segment in chords)
            {
                Console.WriteLine(ChordLine(segment, SpellingKey(report.KeySections, report.Key?.Key, segment.StartSeconds)));
            }
        }
    }

    /// <summary>The key a chord starting at <paramref name="seconds"/> is spelled by, as the window spells it: the key section it starts in, the
    /// header's key when the song has one section (the two readings could otherwise name different keys for one song) or none.</summary>
    internal static MusicalKey? SpellingKey(IReadOnlyList<KeySection> sections, MusicalKey? headerKey, double seconds) =>
        sections.Count == 1 && headerKey is not null ? headerKey : KeySections.KeyAt(sections, seconds) ?? headerKey;

    /// <summary>A chord of the printed list: where it starts and its name, with a <c>?</c> after one the analysis is unsure of.</summary>
    internal static string ChordLine(ChordSegment segment, MusicalKey? key) =>
        $"  {Clock(segment.StartSeconds),-7} {ChordNames.Name(segment.Chord, key, ascii: true)}{(segment.Unsure ? " ?" : string.Empty)}";

    /// <summary>A time as a chart reads it: <c>0:12.3</c>.</summary>
    private static string Clock(double seconds)
    {
        int minutes = (int)(seconds / 60);
        return Invariant.Format($"{minutes}:{seconds - (minutes * 60):00.0}");
    }

    /// <summary>The report as plain data for <c>--json</c>: names and numbers, no waveform and no notes.</summary>
    private static object Describe(SongReport report, string path)
    {
        TempoMap tempoMap = report.Tempo is { } headline
            ? TempoMap.From(report.TempoCurve, headline.Bpm, report.BeatSeconds, report.DurationSeconds)
            : new TempoMap([], Steady: false);
        return Describe(report, path, tempoMap);
    }

    private static object Describe(SongReport report, string path, TempoMap tempoMap) => new
    {
        file = Path.GetFileName(path),
        durationSeconds = Math.Round(report.DurationSeconds, 3),
        key = report.Key is { } key
            ? new { name = key.Key.Name, camelot = key.Key.Camelot, key.Confidence, key.CamelotConfidence, settled = key.IsSettled }
            : null,
        tempo = report.Tempo is { } tempo ? new { bpm = tempo.Bpm, tempo.Confidence, settled = tempo.IsSettled } : null,
        keySections = report.KeySections.Select(section => new
        {
            start = Math.Round(section.StartSeconds, 2),
            end = Math.Round(section.EndSeconds, 2),
            key = section.Key.Name,
            camelot = section.Key.Camelot,
        }),
        tempoCurve = report.TempoCurve.Select(point => new { at = Math.Round(point.AtSeconds, 2), bpm = Math.Round(point.Bpm, 2) }),
        tempoSteps = tempoMap.Steps.Select(step => new
        {
            start = Math.Round(step.StartSeconds, 2),
            end = Math.Round(step.EndSeconds, 2),
            bpm = Math.Round(step.Bpm, 2),
            unsure = step.Unsure,
        }),
        tempoSteady = tempoMap.Steady,
        beats = report.BeatSeconds.Select(beat => Math.Round(beat, 3)),
        chords = report.Chords?.Select(segment => new
        {
            start = Math.Round(segment.StartSeconds, 2),
            end = Math.Round(segment.EndSeconds, 2),
            chord = ChordNames.Name(segment.Chord, SpellingKey(report.KeySections, report.Key?.Key, segment.StartSeconds), ascii: true),
            confidence = Math.Round(segment.Confidence, 3),
        }),
    };
}

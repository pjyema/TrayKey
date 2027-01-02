// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Cli;
using TrayKey.Cli.Commands;
using TrayKey.Cli.Reports;
using TrayKey.Cli.Scoring;
using TrayKey.Evaluation;

namespace TrayKey.Tests;

/// <summary>The chord evaluation's flags, and the way two of its reports are set side by side.</summary>
public class ChordCommandTests
{
    private static CommandLineOptions? Parse(params string[] args)
    {
        TextWriter before = Console.Error;
        Console.SetError(TextWriter.Null);
        try
        {
            return CommandLineOptions.Parse(args);
        }
        finally
        {
            Console.SetError(before);
        }
    }

    private static ChordReport Report(params (string Name, double MajMin)[] tracks)
    {
        ChordSteadinessScore steadiness = new(10, 0, 0, null, 0, null, 0);
        return new ChordReport
        {
            GeneratedAt = DateTimeOffset.UnixEpoch,
            Source = "test",
            Tracks =
            [
                .. tracks.Select(track => new ChordTrackReport(
                    track.Name,
                    100,
                    new ChordScore(track.MajMin, track.MajMin, 0.9, 0.9, 100, 100, track.MajMin * 100, 100, track.MajMin * 100),
                    null,
                    steadiness)),
            ],
            MeanSteadiness = steadiness,
        };
    }

    [Fact]
    public void EvalWithChords_ReadsTheFlag_AndLabWithAnalyseReadsItsFile()
    {
        Assert.True(Parse("--eval", "songs", "--chords", "--jobs", "3")!.Chords);
        Assert.Equal("out.lab", Parse("--analyse", "song.flac", "--lab", "out.lab")!.LabPath);
    }

    [Fact]
    public void Chords_NeedsEval_AndCannotBeCombinedWithTheOtherEvaluations()
    {
        Assert.Null(Parse("--chords"));
        Assert.Null(Parse("--eval", "songs", "--chords", "--beats"));
        Assert.Null(Parse("--eval", "songs", "--chords", "--one-shot"));
    }

    [Fact]
    public void TheChordKnobs_AreReadForEvalChordsAndForAnalyse_AndDefaultToTheAdoptedValues()
    {
        CommandLineOptions eval = Parse("--eval", "songs", "--chords", "--chord-shift", "0.02", "--chord-shortest", "0.8")!;
        CommandLineOptions analyse = Parse("--analyse", "song.flac", "--chord-shortest", "0")!;

        Assert.Equal(new ChordOptions(0.02, 0.8), eval.ToChordOptions());
        Assert.Equal(new ChordOptions(ShortestSeconds: 0), analyse.ToChordOptions());
        Assert.Equal(ChordOptions.Default, Parse("--eval", "songs", "--chords")!.ToChordOptions());
        Assert.Equal(string.Empty, Parse("--eval", "songs", "--chords")!.ChordSettings);
        Assert.Equal("--chord-shift 0.02 --chord-shortest 0.8", eval.ChordSettings);
    }

    [Theory]
    [InlineData("none", ChordBeatUse.None)]
    [InlineData("snap", ChordBeatUse.Snap)]
    public void TheChordBeatsFlag_ReadsEachWayTheBeatsAreUsed_AndNamesItInTheSettings(string word, ChordBeatUse use)
    {
        CommandLineOptions eval = Parse("--eval", "songs", "--chords", "--chord-beats", word)!;

        Assert.Equal(use, eval.ToChordOptions().Beats);
        Assert.Equal($"--chord-beats {word}", eval.ChordSettings);
        Assert.Equal(use, Parse("--analyse", "song.flac", "--chord-beats", word)!.ToChordOptions().Beats);
        Assert.Equal(ChordBeatUse.Snap, Parse("--eval", "songs", "--chords")!.ToChordOptions().Beats);
    }

    [Fact]
    public void TheChordBeatsFlag_NeedsAKnownWord_AndBelongsToChordsAndAnalyse()
    {
        Assert.Null(Parse("--eval", "songs", "--chords", "--chord-beats", "often"));
        Assert.Null(Parse("--eval", "songs", "--chords", "--chord-beats", "half"));
        Assert.Null(Parse("--eval", "songs", "--chord-beats", "snap"));
    }

    [Fact]
    public void TheChordKnobs_BelongToChordsAndAnalyse()
    {
        Assert.Null(Parse("--eval", "songs", "--chord-shift", "-0.05"));
        Assert.Null(Parse("--file", "song.flac", "--chord-shortest", "1"));
        Assert.Null(Parse("--eval", "songs", "--chords", "--chord-shortest", "-1"));
        Assert.Null(Parse("--file", "song.flac", "--chord-fold", "1"));
        Assert.Null(Parse("--eval", "songs", "--chords", "--chord-fold", "-1"));
        Assert.Null(Parse("--eval", "songs", "--chords", "--chord-fold-share", "-0.5"));
        Assert.Null(Parse("--file", "song.flac", "--chord-pairs", "2"));
        Assert.Null(Parse("--eval", "songs", "--chords", "--chord-pairs", "-1"));
        Assert.Null(Parse("--eval", "songs", "--chords", "--chord-fold-length", "-1"));
    }

    [Fact]
    public void TheChordModelFlag_PicksMadmom_WhereThereAreChordsToRead()
    {
        CommandLineOptions madmom = Parse("--eval", "songs", "--chords", "--chord-model", "madmom")!;

        Assert.True(madmom.MadmomChords);
        Assert.Equal("--chord-model madmom", madmom.ChordSettings);
        Assert.False(Parse("--analyse", "song.flac", "--chord-model", "traykey")!.MadmomChords);
        Assert.Null(Parse("--eval", "songs", "--chords", "--chord-model", "other"));
        Assert.Null(Parse("--file", "song.flac", "--chord-model", "madmom"));
    }

    [Fact]
    public void TheModePairAndLengthFlags_SetTheirOptions_AndNameThemselvesInTheSettings()
    {
        CommandLineOptions eval = Parse("--eval", "songs", "--chords", "--chord-pairs", "3", "--chord-fold-length", "0.5")!;
        CommandLineOptions off = Parse("--analyse", "song.flac", "--chord-pairs", "0")!;

        Assert.Equal(new ChordOptions(ModePairDominance: 3, FoldRareLength: 0.5), eval.ToChordOptions());
        Assert.Equal(0, off.ToChordOptions().ModePairDominance);
        Assert.Equal("--chord-fold-length 0.5 --chord-pairs 3", eval.ChordSettings);
        Assert.Equal(ChordModePairs.DefaultDominance, Parse("--eval", "songs", "--chords")!.ToChordOptions().ModePairDominance);
    }

    [Fact]
    public void TheFoldFlags_SetTheRareChordFold_AndNameThemselvesInTheSettings()
    {
        CommandLineOptions eval = Parse("--eval", "songs", "--chords", "--chord-fold", "2", "--chord-fold-share", "0.3")!;
        CommandLineOptions off = Parse("--analyse", "song.flac", "--chord-fold", "0")!;

        Assert.Equal(new ChordOptions(FoldRareSeconds: 2, FoldRareShare: 0.3), eval.ToChordOptions());
        Assert.Equal(0, off.ToChordOptions().FoldRareSeconds);
        Assert.Equal("--chord-fold 2 --chord-fold-share 0.3", eval.ChordSettings);
        Assert.Equal(0, Parse("--eval", "songs", "--chords")!.ToChordOptions().FoldRareSeconds);
    }

    [Fact]
    public void Lab_BelongsToAnalyse() => Assert.Null(Parse("--file", "song.flac", "--lab", "out.lab"));

    [Fact]
    public void AReportCompared_WithItself_ShowsNoChangeAndPasses()
    {
        ChordReport report = Report(("a.wav", 0.8), ("b.wav", 0.6), ("c.wav", 0.7));
        TextWriter before = Console.Out;
        var captured = new StringWriter();
        Console.SetOut(captured);
        try
        {
            Assert.Equal(0, ChordComparison.Compare(report, report));
        }
        finally
        {
            Console.SetOut(before);
        }

        Assert.Contains("+0.0000 (95% interval +0.0000 to +0.0000)", captured.ToString());
    }

    [Fact]
    public void AClearRegression_ExitsWithFour()
    {
        ChordReport better = Report(("a.wav", 0.8), ("b.wav", 0.8), ("c.wav", 0.8));
        ChordReport worse = Report(("a.wav", 0.6), ("b.wav", 0.6), ("c.wav", 0.6));
        TextWriter before = Console.Out;
        Console.SetOut(TextWriter.Null);
        try
        {
            Assert.Equal(4, ChordComparison.Compare(better, worse));
        }
        finally
        {
            Console.SetOut(before);
        }
    }

    [Fact]
    public void AReport_WrittenAndReadBack_IsTheSame()
    {
        ChordReport report = Report(("a.wav", 0.8), ("b.wav", 0.6));
        string path = Path.Combine(Path.GetTempPath(), $"chords-{Guid.NewGuid():N}.json");
        try
        {
            ReportFile.Write(report, path);
            ChordReport? read = ChordReportFile.Read(path);

            Assert.NotNull(read);
            Assert.Equal(report.Tracks.Select(track => track.Name), read.Tracks.Select(track => track.Name));
            Assert.Equal(0.8, read.Tracks[0].Score!.MajMin);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void TheCertaintyBins_AreWrittenAndReadBack_AndAReportMadeBeforeThemReadsWithNone()
    {
        ChordCertainty bins = ChordCertainty.Of(
            [new LabeledInterval(0, 10, "C:maj"), new LabeledInterval(10, 20, "A:min")],
            [0.95, 0.35],
            [new LabeledInterval(0, 20, "C:maj")]);
        ChordReport report = Report(("a.wav", 0.5)) with
        {
            Certainty = bins,
            UnsureBelow = bins.UnsureBelow(),
            UnsureBelowInUse = 0.4,
            UnsureShare = 0.5,
        };
        string path = Path.Combine(Path.GetTempPath(), $"chords-{Guid.NewGuid():N}.json");
        try
        {
            ReportFile.Write(report, path);
            ChordReport read = ChordReportFile.Read(path)!;

            Assert.Equal(bins.ShownSeconds, read.Certainty!.ShownSeconds);
            Assert.Equal(bins.ScoredSeconds, read.Certainty.ScoredSeconds);
            Assert.Equal(bins.RightSeconds, read.Certainty.RightSeconds);
            Assert.Equal(0.4, read.UnsureBelow);
            Assert.Equal((0.4, 0.5), (read.UnsureBelowInUse, read.UnsureShare));

            ReportFile.Write(Report(("a.wav", 0.5)), path);
            Assert.Null(ChordReportFile.Read(path)!.Certainty);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void AChordOfThePrintedList_HasAQuestionMark_OnlyWhenItIsUnsure()
    {
        var chord = new Chord(9, ChordQuality.Minor);

        Assert.Equal("  0:12.3  Am", AnalyseCommand.ChordLine(new ChordSegment(12.3, 15, chord), null));
        Assert.Equal(
            ChordSegments.UnsureBelow > 0 ? "  0:12.3  Am ?" : "  0:12.3  Am",
            AnalyseCommand.ChordLine(new ChordSegment(12.3, 15, chord, Confidence: 0), null));
    }

    [Fact]
    public void AChordOfThePrintedList_IsSpelledByTheKeySectionItStartsIn_AndWithOneSectionByTheHeadersKey()
    {
        MusicalKey flat = KeyNotation.Parse("A♭ major");
        MusicalKey sharp = KeyNotation.Parse("E major");
        KeySection[] two = [new KeySection(0, 60, flat), new KeySection(60, 120, sharp)];
        var chord = new ChordSegment(10, 20, new Chord(8, ChordQuality.Major));

        Assert.Equal("  0:10.0  Ab", AnalyseCommand.ChordLine(chord, AnalyseCommand.SpellingKey(two, null, 10)));
        Assert.Equal("  0:10.0  G#", AnalyseCommand.ChordLine(chord, AnalyseCommand.SpellingKey(two, null, 70)));
        Assert.Equal(sharp, AnalyseCommand.SpellingKey([new KeySection(0, 120, flat)], sharp, 10));
        Assert.Equal(sharp, AnalyseCommand.SpellingKey([], sharp, 10));
        Assert.Null(AnalyseCommand.SpellingKey([], null, 10));
    }
}

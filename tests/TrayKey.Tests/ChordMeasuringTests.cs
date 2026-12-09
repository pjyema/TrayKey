// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Cli;
using TrayKey.Cli.Scoring;
using TrayKey.Evaluation;

namespace TrayKey.Tests;

/// <summary>The two flags that play a chord corpus quieter or out of tune, and the arithmetic behind them.</summary>
public class ChordMeasuringTests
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

    [Fact]
    public void ZeroDecibels_IsNoGain_AndSixDecibelsIsAboutDouble()
    {
        Assert.Equal(1.0, ChordMeasuring.GainFactor(0));
        Assert.Equal(1.9953, ChordMeasuring.GainFactor(6), 4);
        Assert.Equal(0.25119, ChordMeasuring.GainFactor(-12), 5);
    }

    [Fact]
    public void ZeroCents_DecodesAtTheModelsRateAndScalesNothing()
    {
        Assert.Equal(22050, ChordMeasuring.DecodeRate(0));
        Assert.Equal(1.0, ChordMeasuring.TimeRatio(0));
    }

    [Fact]
    public void ADetuneUp_DecodesAtALowerRate_AndShortensTheMusicByTheSameRatio()
    {
        // 50 cents up: 22050 / 2^(50/1200) = 21,422 Hz; read as 22,050 Hz the music is faster and shorter.
        Assert.Equal(21422, ChordMeasuring.DecodeRate(50));
        Assert.Equal(21422.0 / 22050, ChordMeasuring.TimeRatio(50));
        Assert.True(ChordMeasuring.DecodeRate(-50) > 22050);
    }

    [Fact]
    public void ATimeRatio_ScalesEveryTimeOfAReference_AndLeavesTheLabels()
    {
        LabeledInterval[] reference = [new(0, 2, "C:maj"), new(2, 5, "A:min")];

        IReadOnlyList<LabeledInterval> scaled = ChordMeasuring.ScaleTimes(reference, 0.5);

        Assert.Equal([new LabeledInterval(0, 1, "C:maj"), new LabeledInterval(1, 2.5, "A:min")], scaled);
    }

    [Fact]
    public void ARatioOfOne_GivesTheReferenceBackUnchanged()
    {
        LabeledInterval[] reference = [new(0, 2, "C:maj")];

        Assert.Same(reference, ChordMeasuring.ScaleTimes(reference, 1.0));
    }

    [Fact]
    public void TheMeasuringFlags_AreReadForEvalChords_AndShownInTheSettings()
    {
        CommandLineOptions options = Parse("--eval", "songs", "--chords", "--chord-gain-db", "-12", "--chord-detune-cents", "30")!;

        Assert.Equal(-12, options.ChordGainDb);
        Assert.Equal(30, options.ChordDetuneCents);
        Assert.Equal("--chord-gain-db -12 --chord-detune-cents 30", options.ChordSettings);
        Assert.Null(Parse("--eval", "songs", "--chords")!.ChordGainDb);
    }

    [Fact]
    public void TheMeasuringFlags_BelongToEvalChordsOnly()
    {
        Assert.Null(Parse("--analyse", "song.flac", "--chord-gain-db", "-6"));
        Assert.Null(Parse("--eval", "songs", "--chord-detune-cents", "30"));
        Assert.Null(Parse("--eval", "songs", "--chords", "--chord-detune-cents", "700"));
    }
}

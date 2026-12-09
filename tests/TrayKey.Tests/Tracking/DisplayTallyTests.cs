// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>What was on display longest: the settled key with the most seconds and the time-weighted median of the settled tempos, the
/// definition the recent-tracks list and the evaluation share.</summary>
public class DisplayTallyTests
{
    private static KeyEstimate Key(string name, bool settled = true, double confidence = 0.8) =>
        new(KeyNotation.Parse(name), confidence, 0.9, settled, EvidenceSeconds: settled ? 15 : 3);

    private static TempoEstimate Tempo(double bpm, bool settled = true) => new(bpm, 0.9, settled, EvidenceSeconds: settled ? 15 : 3);

    /// <summary>The weighted median as the evaluation computed it before the tally existed, kept here to hold the tally to it.</summary>
    private static double? OldWeightedMedian(List<(double Value, double Weight)> items)
    {
        double total = items.Sum(item => item.Weight);
        if (total <= 0)
        {
            return null;
        }

        double half = total / 2;
        double running = 0;
        foreach ((double value, double weight) in items.OrderBy(item => item.Value))
        {
            running += weight;
            if (running >= half)
            {
                return value;
            }
        }

        return items.Max(item => item.Value);
    }

    [Fact]
    public void NothingOnDisplay_GivesNothing()
    {
        var tally = new DisplayTally();

        Assert.Null(tally.MostDisplayed);
        Assert.Null(tally.Key);
        Assert.Null(tally.TypicalBpm);
        Assert.Null(tally.Tempo);
        Assert.Empty(tally.KeySeconds);
    }

    [Fact]
    public void TheKeyWithTheMostSeconds_Wins_AndOnlySettledEstimatesCount()
    {
        var tally = new DisplayTally();

        tally.Add(Key("G major"), null, 90);
        tally.Add(Key("C major"), null, 20);
        tally.Add(Key("D minor", settled: false), null, 500);       // a guess has not earned its time

        Assert.Equal(KeyNotation.Parse("G major"), tally.MostDisplayed);
        Assert.Equal(90, tally.KeySeconds[KeyNotation.Parse("G major")]);
        Assert.DoesNotContain(KeyNotation.Parse("D minor"), tally.KeySeconds.Keys);
    }

    [Fact]
    public void ATie_GoesToTheKeyThatWasFirstOnDisplay()
    {
        var tally = new DisplayTally();

        tally.Add(Key("A minor"), null, 10);
        tally.Add(Key("C major"), null, 10);

        Assert.Equal(KeyNotation.Parse("A minor"), tally.MostDisplayed);
    }

    [Fact]
    public void ATieOfThree_GoesToTheFirstShown_NotTheOneThatWasAddedToLast()
    {
        var tally = new DisplayTally();

        tally.Add(Key("A minor"), null, 10);
        tally.Add(Key("C major"), null, 5);
        tally.Add(Key("G major"), null, 10);
        tally.Add(Key("C major"), null, 5);        // C reaches 10 last of the three

        Assert.Equal(KeyNotation.Parse("A minor"), tally.MostDisplayed);
        Assert.Equal(KeyNotation.Parse("A minor"), tally.Key!.Key);
    }

    [Fact]
    public void AKeyThatCatchesUp_OnlyWinsWithMoreSeconds()
    {
        var tally = new DisplayTally();

        tally.Add(Key("A minor"), null, 10);
        tally.Add(Key("C major"), null, 10);
        tally.Add(Key("C major"), null, 0.5);

        Assert.Equal(KeyNotation.Parse("C major"), tally.MostDisplayed);
    }

    [Fact]
    public void TheEstimateGiven_IsTheLatestOfTheWinningKey()
    {
        var tally = new DisplayTally();
        KeyEstimate early = Key("G major", confidence: 0.5);
        KeyEstimate late = Key("G major", confidence: 0.9);

        tally.Add(early, null, 10);
        tally.Add(Key("C major"), null, 5);
        tally.Add(late, null, 10);

        Assert.Same(late, tally.Key);
    }

    [Fact]
    public void ANegativeSpan_CountsAsNone_ButTheKeyIsStillSeen()
    {
        var tally = new DisplayTally();

        tally.Add(Key("A minor"), Tempo(120), -3);

        Assert.Equal(KeyNotation.Parse("A minor"), tally.MostDisplayed);
        Assert.Equal(0, tally.KeySeconds[KeyNotation.Parse("A minor")]);
    }

    [Fact]
    public void TheTempo_IsTheTimeWeightedMedian_SoAnOctaveExcursionDoesNotDragIt()
    {
        var tally = new DisplayTally();

        tally.Add(null, Tempo(76), 90);
        tally.Add(null, Tempo(152), 20);
        tally.Add(null, Tempo(100, settled: false), 500);

        Assert.Equal(76, tally.TypicalBpm);
        Assert.Equal(76, tally.Tempo!.Bpm);
    }

    [Fact]
    public void WithNoTimeToWeigh_TheLatestSettledTempoStands()
    {
        var tally = new DisplayTally();

        tally.Add(null, Tempo(120), 0);
        tally.Add(null, Tempo(124), 0);

        Assert.Null(tally.TypicalBpm);
        Assert.Equal(124, tally.Tempo!.Bpm);
    }

    [Fact]
    public void TheMedian_IsWhatTheEvaluationHasAlwaysComputed_OverThousandsOfSets()
    {
        var random = new Random(20261014);
        for (int set = 0; set < 1000; set++)
        {
            var tally = new DisplayTally();
            var spans = new List<(double Value, double Weight)>();
            int count = random.Next(1, 40);
            for (int i = 0; i < count; i++)
            {
                double bpm = Math.Round(60 + (random.NextDouble() * 120), random.Next(0, 3));
                double seconds = random.Next(0, 4) == 0 ? 0 : Math.Round(random.NextDouble() * 6, 1);
                spans.Add((bpm, seconds));
                tally.Add(null, Tempo(bpm), seconds);
            }

            Assert.Equal(OldWeightedMedian(spans), tally.TypicalBpm);
        }
    }
}

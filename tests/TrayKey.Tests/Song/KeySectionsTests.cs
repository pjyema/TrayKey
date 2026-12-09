// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>The key changes of a whole song, read from the replay's own readings: a Viterbi over the 24 keys that charges for every switch, then
/// the sections too short to be a key of their own, and the relative keys real music confuses, folded away. Synthetic readings, no audio.</summary>
public class KeySectionsTests
{
    private const double Step = 2.5;

    private static readonly MusicalKey AMinor = KeyNotation.Parse("A minor");
    private static readonly MusicalKey EMinor = KeyNotation.Parse("E minor");
    private static readonly MusicalKey CMajor = KeyNotation.Parse("C major");

    /// <summary>A reading taken at <paramref name="at"/> whose raw scores put 0.9 on <paramref name="key"/> and share the rest, as a detector
    /// that is sure would.</summary>
    private static TimedReading Reading(double at, MusicalKey key, ListeningState state = ListeningState.Listening, bool withScores = true)
    {
        var scores = new float[MusicalKey.Count];
        Array.Fill(scores, 0.1f / (MusicalKey.Count - 1));
        scores[key.Index] = 0.9f;
        return new TimedReading(at, new ListeningReading(
            state, null, withScores ? new KeyScores(scores) : null, null, null, 15, -20, TimeSpan.Zero, TimeSpan.Zero, false,
            TimeSpan.FromSeconds(Step)));
    }

    /// <summary>One reading every 2.5 s for each part, in order, the first at 2.5 s.</summary>
    private static List<TimedReading> Readings(params (MusicalKey Key, double Seconds)[] parts)
    {
        var readings = new List<TimedReading>();
        double at = 0;
        foreach ((MusicalKey key, double seconds) in parts)
        {
            for (double done = 0; done < seconds - 1e-9; done += Step)
            {
                at += Step;
                readings.Add(Reading(at, key));
            }
        }

        return readings;
    }

    [Fact]
    public void OneKeyThroughout_IsOneSection_FromTheStartToTheEnd()
    {
        IReadOnlyList<KeySection> sections = KeySections.Decode(Readings((AMinor, 180)), 180);

        KeySection only = Assert.Single(sections);
        Assert.Equal(AMinor, only.Key);
        Assert.Equal(0, only.StartSeconds);
        Assert.Equal(180, only.EndSeconds);
    }

    [Fact]
    public void ATwelveSecondBlipOfAnotherKey_IsNotASection()
    {
        IReadOnlyList<KeySection> sections = KeySections.Decode(Readings((AMinor, 90), (EMinor, 12), (AMinor, 90)), 192);

        Assert.Equal(AMinor, Assert.Single(sections).Key);
    }

    [Fact]
    public void AKeyThatLastsLessThanTheShortestSection_IsFoldedIntoItsNeighbour_EvenWhenTheEvidenceIsStrongEnoughToSwitch()
    {
        // Twenty-five seconds of E minor: ten readings each 5.3 nats better, more than the two switches cost, but under 30 s.
        IReadOnlyList<KeySection> sections = KeySections.Decode(Readings((AMinor, 90), (EMinor, 25), (AMinor, 90)), 205);

        KeySection only = Assert.Single(sections);
        Assert.Equal(AMinor, only.Key);
        Assert.Equal((0, 205), (only.StartSeconds, only.EndSeconds));
    }

    /// <summary>What a detector reads every 2.5 s through a song whose key changes at <paramref name="change"/> seconds: each reading is of the 15 s
    /// before it, so its raw scores are the two keys' in the share of that window on each side of the change.</summary>
    private static List<TimedReading> ReadingsOfAChange(MusicalKey before, MusicalKey after, double change, double length, double window = 15)
    {
        var readings = new List<TimedReading>();
        for (double at = Step; at <= length + 1e-9; at += Step)
        {
            double newShare = Math.Clamp((at - change) / Math.Min(window, at), 0, 1);
            var scores = new float[MusicalKey.Count];
            Array.Fill(scores, 0.1f / (MusicalKey.Count - 2));
            scores[before.Index] = (float)(0.9 * (1 - newShare));
            scores[after.Index] = (float)(0.9 * newShare);
            readings.Add(new TimedReading(at, new ListeningReading(
                ListeningState.Listening, null, new KeyScores(scores), null, null, Math.Min(window, at), -20, TimeSpan.Zero, TimeSpan.Zero, false,
                TimeSpan.FromSeconds(Step))));
        }

        return readings;
    }

    [Fact]
    public void NinetySecondsOfOneKeyThenNinetyOfAnother_AreTwoSections()
    {
        IReadOnlyList<KeySection> sections = KeySections.Decode(Readings((AMinor, 90), (EMinor, 90)), 180);

        Assert.Equal([AMinor, EMinor], sections.Select(section => section.Key));
        Assert.Equal(0, sections[0].StartSeconds);
        Assert.Equal(sections[0].EndSeconds, sections[1].StartSeconds);
        Assert.Equal(180, sections[1].EndSeconds);
    }

    [Theory]
    [InlineData(60)]
    [InlineData(75.5)]
    [InlineData(90)]
    [InlineData(120)]
    public void AChangeOfKey_IsPlacedWhereItHappened_NotWhereTheWindowThatFirstReadItEnds(double change)
    {
        // The window is 15 s, so the first reading to name the new key comes about 9 s after the change at the soonest (and a viterbi path that
        // charges for a switch later still): put there, the boundary is late by most of a window.
        IReadOnlyList<KeySection> sections = KeySections.Decode(ReadingsOfAChange(AMinor, EMinor, change, 200), 200);

        Assert.Equal([AMinor, EMinor], sections.Select(section => section.Key));
        Assert.InRange(sections[1].StartSeconds, change - Step, change + Step);
        Assert.Equal(sections[0].EndSeconds, sections[1].StartSeconds);
    }

    [Fact]
    public void AChangeThatReadsThroughTheRelativeOfEachKey_IsStillPlacedWhereItHappened()
    {
        // A window that holds both keys often reads as the relative of one of them: A minor then E minor reads C major (A minor's relative) while
        // the window still holds A minor, and counts for the key it came from.
        var readings = new List<TimedReading>();
        foreach (TimedReading timed in ReadingsOfAChange(AMinor, EMinor, 100, 200))
        {
            float[] scores = [.. timed.Reading.KeyRaw!.AsSpan().ToArray()];
            scores[CMajor.Index] = scores[AMinor.Index] * 0.6f;
            scores[AMinor.Index] *= 0.4f;
            readings.Add(timed with { Reading = timed.Reading with { KeyRaw = new KeyScores(scores) } });
        }

        IReadOnlyList<KeySection> sections = KeySections.Decode(readings, 200);

        Assert.Equal(2, sections.Count);
        Assert.InRange(sections[1].StartSeconds, 100 - Step, 100 + Step);
    }

    [Fact]
    public void ABoundaryIsNeverMovedPastItsNeighbours()
    {
        List<TimedReading> readings = [.. ReadingsOfAChange(AMinor, EMinor, 60, 120)];
        foreach (TimedReading timed in ReadingsOfAChange(EMinor, KeyNotation.Parse("D major"), 100, 200).Where(timed => timed.AtSeconds > 120))
        {
            readings.Add(timed);
        }

        IReadOnlyList<KeySection> sections = KeySections.Decode(readings, 200);

        Assert.Equal(3, sections.Count);
        Assert.All(sections, section => Assert.True(section.EndSeconds > section.StartSeconds));
        Assert.Equal(0, sections[0].StartSeconds);
        Assert.Equal(200, sections[^1].EndSeconds);
        for (int i = 1; i < sections.Count; i++)
        {
            Assert.Equal(sections[i - 1].EndSeconds, sections[i].StartSeconds);
        }
    }

    [Fact]
    public void ARelativeKey_IsNotAChange_BecauseRealMusicConfusesTheTwoConstantly()
    {
        Assert.Equal(AMinor.CamelotNumber, CMajor.CamelotNumber);

        IReadOnlyList<KeySection> sections = KeySections.Decode(Readings((AMinor, 90), (CMajor, 90)), 180);

        KeySection only = Assert.Single(sections);
        Assert.Contains(only.Key, new[] { AMinor, CMajor });
        Assert.Equal((0, 180), (only.StartSeconds, only.EndSeconds));
    }

    [Fact]
    public void WithNoReadings_ThereAreNoSections()
    {
        Assert.Empty(KeySections.Decode([], 120));
    }

    [Fact]
    public void ReadingsWithoutRawScores_OrOfAnIdleListener_AreNotEvidence()
    {
        List<TimedReading> readings =
        [
            Reading(2.5, AMinor, withScores: false),
            Reading(5, EMinor, ListeningState.Idle),
            Reading(7.5, EMinor, ListeningState.Idle),
        ];

        Assert.Empty(KeySections.Decode(readings, 10));
    }

    [Fact]
    public void ARestInATrackASessionPlays_IsStillEvidence()
    {
        List<TimedReading> readings = [.. Readings((AMinor, 60))];
        readings.Add(Reading(62.5, AMinor, ListeningState.Quiet));

        IReadOnlyList<KeySection> sections = KeySections.Decode(readings, 65);

        Assert.Equal(AMinor, Assert.Single(sections).Key);
    }

    [Fact]
    public void ADecoderWithADearerSwitch_NeedsMoreEvidenceBeforeItChanges()
    {
        List<TimedReading> readings = Readings((AMinor, 90), (EMinor, 45));

        Assert.Equal(2, KeySections.Decode(readings, 135).Count);
        Assert.Single(KeySections.Decode(readings, 135, switchCost: 500));
    }

    private static readonly KeySection[] Three =
    [
        new KeySection(0, 60, AMinor),
        new KeySection(60, 120, EMinor),
        new KeySection(120, 180, CMajor),
    ];

    [Theory]
    [InlineData(0, 0)]
    [InlineData(59.9, 0)]
    [InlineData(60, 1)]
    [InlineData(119.99, 1)]
    [InlineData(120, 2)]
    [InlineData(180, 2)]
    public void KeyAt_IsTheSectionThatHoldsTheTime_AndASectionBeginsAtItsStart(double seconds, int expected) =>
        Assert.Equal(Three[expected].Key, KeySections.KeyAt(Three, seconds));

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(400, 2)]
    public void KeyAt_ATimeOutsideEverySection_IsTheNearestOnes(double seconds, int expected) =>
        Assert.Equal(Three[expected].Key, KeySections.KeyAt(Three, seconds));

    [Fact]
    public void KeyAt_AGapBetweenSections_IsTheNearerSide()
    {
        KeySection[] gap = [new KeySection(0, 50, AMinor), new KeySection(70, 120, EMinor)];

        Assert.Equal(AMinor, KeySections.KeyAt(gap, 55));
        Assert.Equal(EMinor, KeySections.KeyAt(gap, 66));
    }

    [Fact]
    public void KeyAt_WithNoSections_IsNull() => Assert.Null(KeySections.KeyAt([], 10));
}

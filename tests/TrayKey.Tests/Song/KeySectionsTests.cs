// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>The key changes of a whole song, read from the replay's own readings: a Viterbi over the 24 keys that charges for every switch, believed
/// only where it explains the song much better than one key does, then the sections too short to be a key of their own folded away. Synthetic
/// readings, no audio.</summary>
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
        List<TimedReading> readings = Readings((AMinor, 90), (EMinor, 25), (AMinor, 90));

        KeySection only = Assert.Single(KeySections.Decode(readings, 205, changeMargin: 10, shortestSeconds: 30));
        Assert.Equal(AMinor, only.Key);
        Assert.Equal((0, 205), (only.StartSeconds, only.EndSeconds));
        Assert.Equal(3, KeySections.Decode(readings, 205, changeMargin: 10, shortestSeconds: 15).Count);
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
        Assert.InRange(sections[1].StartSeconds, change - 1, change + 1);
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
        Assert.InRange(sections[1].StartSeconds, 99, 101);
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
    public void AChangeToTheRelativeKey_IsAChange_PlacedWhereItHappened()
    {
        // The two share a Camelot number, and so every note: only each key's own probability says where one became the other.
        Assert.Equal(AMinor.CamelotNumber, CMajor.CamelotNumber);

        IReadOnlyList<KeySection> sections = KeySections.Decode(ReadingsOfAChange(AMinor, CMajor, 90, 180), 180);

        Assert.Equal([AMinor, CMajor], sections.Select(section => section.Key));
        Assert.InRange(sections[1].StartSeconds, 89, 91);
    }

    [Fact]
    public void ASongThatWavers_IsInTheOneKeyThatExplainsItBest_HoweverCheapEachSwitchIs()
    {
        // Ten seconds of another key now and then are each worth a switch, and together not worth saying that the song changes key.
        List<TimedReading> readings = Readings((AMinor, 60), (EMinor, 15), (AMinor, 60));

        Assert.Equal(AMinor, Assert.Single(KeySections.Decode(readings, 135)).Key);
        Assert.Equal(3, KeySections.Decode(readings, 135, changeMargin: 0).Count);
    }

    [Fact]
    public void ReadingsTakenTwiceAsOften_AreNotTwiceTheEvidence()
    {
        List<TimedReading> readings = Readings((AMinor, 60), (EMinor, 20));
        List<TimedReading> doubled = [.. readings.SelectMany(timed => new[] { timed with { AtSeconds = timed.AtSeconds - (Step / 2) }, timed })];

        // Just enough for a change, or just too little, whichever way the same 80 s were read: E minor is worth about 16 nats in both, and would be
        // worth 38 if each reading counted in full.
        foreach (double margin in new[] { 10.0, 20.0, 40.0 })
        {
            Assert.Equal(
                KeySections.Decode(readings, 80, changeMargin: margin).Count, KeySections.Decode(doubled, 80, changeMargin: margin).Count);
        }
    }

    /// <summary>What a chord network says of a song: a frame every tenth of a second, <paramref name="sure"/> of it on the key of each part in
    /// turn.</summary>
    private static KeyFrames Network(float sure, params (MusicalKey Key, double Seconds)[] parts)
    {
        var frames = new List<float>();
        foreach ((MusicalKey key, double seconds) in parts)
        {
            for (int frame = 0; frame < (int)Math.Round(seconds * 10); frame++)
            {
                var keys = new float[MusicalKey.Count];
                Array.Fill(keys, MathF.Log((1 - sure) / (MusicalKey.Count - 1)));
                keys[key.Index] = MathF.Log(sure);
                frames.AddRange(keys);
            }
        }

        return new KeyFrames([.. frames], 0.1);
    }

    [Fact]
    public void AChangeTheReadingsAreTooWeakToTell_IsTold_WhenTheChordNetworkHearsItToo()
    {
        // The first reading to name E minor is taken at 62.5 s, and the middle of what it heard is 55 s into the song.
        List<TimedReading> readings = Readings((AMinor, 60), (EMinor, 22.5));

        Assert.Single(KeySections.Decode(readings, 82.5));
        Assert.Equal(
            [AMinor, EMinor],
            KeySections.Decode(readings, 82.5, Network(0.9999f, (AMinor, 55), (EMinor, 27.5))).Select(section => section.Key));
    }

    [Fact]
    public void AChangeTheChordNetworkContradicts_IsNotTold()
    {
        List<TimedReading> readings = Readings((AMinor, 90), (EMinor, 40));

        Assert.Equal(2, KeySections.Decode(readings, 130).Count);
        Assert.Equal(AMinor, Assert.Single(KeySections.Decode(readings, 130, Network(0.9f, (AMinor, 130)))).Key);
    }

    /// <summary>The readings say the change came at 90 s, as they do when a bridge belongs to neither key; the network, which hears each moment
    /// apart, says 96.</summary>
    [Fact]
    public void AChange_IsPlacedByWhatTheChordNetworkHeardToo()
    {
        List<TimedReading> readings = ReadingsOfAChange(AMinor, EMinor, 90, 200);

        Assert.InRange(KeySections.Decode(readings, 200)[1].StartSeconds, 89, 91);
        Assert.InRange(KeySections.Decode(readings, 200, Network(0.999f, (AMinor, 96), (EMinor, 104)))[1].StartSeconds, 94, 96.5);
    }

    /// <summary>A song of one key with a long silent end, which a network that must name a key for every moment calls D major.</summary>
    [Theory]
    [InlineData(ListeningState.Quiet)]
    [InlineData(ListeningState.Idle)]
    public void WhatTheChordNetworkHearsInSilence_IsNoEvidence(ListeningState state)
    {
        List<TimedReading> readings = Readings((AMinor, 90));
        for (double at = 92.5; at <= 300; at += Step)
        {
            readings.Add(Reading(at, AMinor, state, withScores: false));
        }

        KeyFrames network = Network(0.99f, (AMinor, 90), (KeyNotation.Parse("D major"), 210));

        Assert.Equal(AMinor, Assert.Single(KeySections.Decode(readings, 300, network)).Key);
    }

    [Fact]
    public void ARest_AddsNothingToTheReadingAfterIt()
    {
        // The reading that ends the rest has heard 2.5 s of E minor, and not the 30 s the clock has moved.
        List<TimedReading> readings = Readings((AMinor, 60));
        readings.Add(Reading(62.5, AMinor, ListeningState.Quiet, withScores: false));
        readings.Add(Reading(92.5, EMinor));

        Assert.Single(KeySections.Decode(readings, 110, changeMargin: 1, shortestSeconds: 0));
        readings.RemoveAt(readings.Count - 2);
        Assert.Equal(2, KeySections.Decode(readings, 110, changeMargin: 1, shortestSeconds: 0).Count);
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

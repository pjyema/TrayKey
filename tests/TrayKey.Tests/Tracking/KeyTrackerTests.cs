// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

public class KeyTrackerTests
{
    private static readonly MusicalKey CMajor = KeyNotation.Parse("C major");
    private static readonly MusicalKey AMinor = KeyNotation.Parse("A minor");
    private static readonly MusicalKey GMajor = KeyNotation.Parse("G major");
    private static readonly MusicalKey GSharpMajor = KeyNotation.Parse("G# major");
    private static readonly MusicalKey BMajor = KeyNotation.Parse("B major");

    private static KeyScores Peaked(MusicalKey key, double share = 0.8) =>
        ListeningLogFixtures.Distribution((key.Name, share * 100));

    private static List<KeyEstimate> Replay(KeyTracker tracker, IEnumerable<ListeningLogFixtures.Reading> readings) =>
        [.. readings.Select(r => tracker.Update(r.Scores, r.AtSeconds, r.WindowSeconds)!)];

    [Fact]
    public void Update_SettlesOnAConsistentKeyWithConfidenceNearTheReadings()
    {
        var tracker = new KeyTracker();

        KeyEstimate? estimate = null;
        for (int i = 1; i <= 8; i++)
        {
            estimate = tracker.Update(Peaked(CMajor, 0.8), 5.0 * i, 15);
        }

        Assert.NotNull(estimate);
        Assert.Equal(CMajor, estimate.Key);
        Assert.True(estimate.IsSettled);
        Assert.InRange(estimate.Confidence, 0.75, 0.85);
    }

    [Fact]
    public void Update_IsProvisionalUntilEnoughAudioHasBeenHeard()
    {
        var tracker = new KeyTracker();

        // A 3 s window counts for a fifth of a full one, so one reading is nowhere near settled.
        KeyEstimate first = tracker.Update(Peaked(CMajor), 3, 3)!;

        Assert.Equal(CMajor, first.Key);
        Assert.False(first.IsSettled);
    }

    [Fact]
    public void Update_FollowsTheLeaderFreelyWhileWarmingUp()
    {
        // The first two readings of a cold start said G minor; the song is in G major. Hysteresis
        // during warm-up would have kept the wrong answer - it must not apply yet.
        var tracker = new KeyTracker();

        List<KeyEstimate> shown = Replay(tracker, ListeningLogFixtures.ColdStartOpening());

        Assert.Equal("G minor", shown[0].Key.Name);
        Assert.False(shown[0].IsSettled);
        Assert.All(shown.Where(e => e.IsSettled), e => Assert.Equal(GMajor, e.Key));
        Assert.Equal(GMajor, shown[^1].Key);
    }

    [Fact]
    public void Update_DoesNotFlickerToTheRelativeMinorOnAFewContraryReadings()
    {
        // Two readings in a row put E minor on top (the verse sits on vi). The display should hold
        // G major throughout.
        var tracker = new KeyTracker();

        List<KeyEstimate> shown = Replay(tracker, ListeningLogFixtures.ColdStartVerse());

        Assert.All(shown, e => Assert.Equal(GMajor, e.Key));
    }

    [Fact]
    public void Update_HoldsTheHomeKeyThroughItsNeighboursAndFollowsARealModulation()
    {
        var tracker = new KeyTracker();

        List<KeyEstimate> shown = Replay(tracker, ListeningLogFixtures.ModulatingSong());

        // Once past the cold start, the long stretch where single readings wander to C# major,
        // D# minor and Bb minor must still display G# major...
        for (int i = 4; i < ListeningLogFixtures.ModulatingBridgeStart; i++)
        {
            Assert.Equal(GSharpMajor, shown[i].Key);
        }

        // ...while the bridge, which reads B major four times running, is a real key change and
        // should be followed before it ends.
        Assert.Contains(
            shown.Skip(ListeningLogFixtures.ModulatingBridgeStart).Take(ListeningLogFixtures.ModulatingBridgeEnd
                - ListeningLogFixtures.ModulatingBridgeStart),
            e => e.Key == BMajor);

        // Nothing outside the home key, its relative, and the bridge key is ever shown settled.
        Assert.All(
            shown.Where(e => e.IsSettled),
            e => Assert.Contains(e.Key, new[] { GSharpMajor, GSharpMajor.Relative, BMajor }));
    }

    [Fact]
    public void Update_ShowsANewSongTheMomentItsKeyLeads()
    {
        var tracker = new KeyTracker();
        double t = 0;
        for (int i = 0; i < 6; i++)
        {
            tracker.Update(Peaked(CMajor), t += 5, 15);
        }

        // Another song, with nobody announcing it. Its readings are unlike the evidence, so its key needs no second reading to confirm it.
        KeyEstimate shown;
        do
        {
            shown = tracker.Update(Peaked(BMajor), t += 5, 15)!;
        }
        while (tracker.Share(BMajor) < tracker.Share(CMajor));

        Assert.Equal(BMajor, shown.Key);
    }

    [Fact]
    public void Update_KeepsTheKeyWhileReadingsResembleTheEvidence()
    {
        var tracker = new KeyTracker();
        double t = 0;
        KeyScores before = ListeningLogFixtures.Distribution(("C major", 45), ("A minor", 40));
        for (int i = 0; i < 6; i++)
        {
            tracker.Update(before, t += 5, 15);
        }

        // The relative takes a lead of a tenth and more, but the reading is still much like the ones before it.
        KeyScores after = ListeningLogFixtures.Distribution(("A minor", 50), ("C major", 35));
        for (int i = 0; i < 30; i++)
        {
            Assert.Equal(CMajor, tracker.Update(after, t += 5, 15)!.Key);
        }
    }

    [Fact]
    public void Update_FollowsAClearLeadEvenWhenReadingsResembleTheEvidence()
    {
        // The same music for good, so the likeness is as high as it gets: a key that leads by more than slope less offset must still win.
        var tracker = new KeyTracker();
        double t = 0;
        for (int i = 0; i < 6; i++)
        {
            tracker.Update(ListeningLogFixtures.Distribution(("C major", 45), ("A minor", 40)), t += 5, 15);
        }

        KeyEstimate? estimate = null;
        for (int i = 0; i < 30; i++)
        {
            estimate = tracker.Update(ListeningLogFixtures.Distribution(("A minor", 65), ("C major", 20)), t += 5, 15);
        }

        Assert.Equal(AMinor, estimate!.Key);
    }

    [Fact]
    public void Update_BehavesTheSameWhateverTheAnalysisInterval()
    {
        // Decay and weighting are time-based, so reading twice as often must not make the tracker
        // twice as sluggish or twice as jumpy.
        static double ShareAfter(double interval)
        {
            var tracker = new KeyTracker();
            double t = 0;
            while (t < 60)
            {
                tracker.Update(Peaked(CMajor), t += interval, 15);
            }

            while (t < 75)
            {
                tracker.Update(Peaked(AMinor), t += interval, 15);
            }

            return tracker.Share(AMinor);
        }

        Assert.Equal(ShareAfter(5), ShareAfter(2.5), 0.05);
    }

    [Fact]
    public void Update_CountsShortWindowsForLessThanFullOnes()
    {
        var tracker = new KeyTracker();

        tracker.Update(Peaked(AMinor, 0.9), 3, 3);     // a guess from 3 s of audio
        tracker.Update(Peaked(CMajor, 0.9), 6, 6);     // from 6 s: more new audio, and more reliable

        Assert.True(tracker.Share(CMajor) > 2 * tracker.Share(AMinor));
    }

    [Fact]
    public void Update_NormalisesDetectorsThatDoNotReturnADistribution()
    {
        float[] raw = new float[MusicalKey.Count];
        raw[CMajor.Index] = 8f;
        raw[AMinor.Index] = 2f;

        var tracker = new KeyTracker();
        KeyEstimate estimate = tracker.Update(new KeyScores(raw), 15, 15)!;

        Assert.Equal(0.8, estimate.Confidence, 3);
    }

    [Fact]
    public void Update_IgnoresAReadingWithNoInformation()
    {
        var tracker = new KeyTracker();

        Assert.Null(tracker.Update(new KeyScores(new float[MusicalKey.Count]), 5, 15));

        tracker.Update(Peaked(CMajor), 10, 15);
        KeyEstimate? after = tracker.Update(new KeyScores(new float[MusicalKey.Count]), 15, 15);

        Assert.Equal(CMajor, after!.Key);
    }

    [Fact]
    public void CamelotConfidence_IncludesTheRelativeKey()
    {
        var tracker = new KeyTracker();

        KeyEstimate estimate = tracker.Update(
            ListeningLogFixtures.Distribution(("C major", 50), ("A minor", 30)), 15, 15)!;

        Assert.Equal(0.5, estimate.Confidence, 3);
        Assert.Equal(0.8, estimate.CamelotConfidence, 3);
    }

    [Fact]
    public void Reset_ForgetsTheOldSong()
    {
        var tracker = new KeyTracker();
        for (int i = 1; i <= 6; i++)
        {
            tracker.Update(Peaked(CMajor), 5.0 * i, 15);
        }

        tracker.Reset();

        Assert.Null(tracker.Current);
        KeyEstimate next = tracker.Update(Peaked(AMinor), 100, 5)!;
        Assert.Equal(AMinor, next.Key);
        Assert.False(next.IsSettled);
    }

    [Fact]
    public void Constructor_RejectsNonsenseOptions()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new KeyTracker(new KeyTrackerOptions { MemorySeconds = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new KeyTracker(new KeyTrackerOptions { LikenessSlope = -0.1 }));
    }
}

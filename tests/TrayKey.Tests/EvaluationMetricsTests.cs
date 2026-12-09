// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Evaluation;

namespace TrayKey.Tests;

public class CalibrationTableTests
{
    [Fact]
    public void Add_PutsTimeInTheBandTheConfidenceFallsIn()
    {
        var table = new CalibrationTable();
        table.Add(0.05, 10, wasRight: false);
        table.Add(0.30, 20, wasRight: true);   // lower edges are inclusive
        table.Add(0.69, 30, wasRight: true);
        table.Add(0.70, 40, wasRight: false);
        table.Add(1.00, 50, wasRight: true);   // the top band includes 1.0

        IReadOnlyList<CalibrationBand> bands = table.Bands;
        Assert.Equal(10, bands.Single(b => b.Lower == 0.0).Seconds);
        Assert.Equal(20, bands.Single(b => b.Lower == 0.3).Seconds);
        Assert.Equal(30, bands.Single(b => b.Lower == 0.6).Seconds);
        Assert.Equal(40, bands.Single(b => b.Lower == 0.7).Seconds);
        Assert.Equal(50, bands.Single(b => b.Lower == 0.9).Seconds);
        Assert.Equal(150, table.TotalSeconds);
    }

    [Fact]
    public void Bands_ReportTheHitRateAndWhatTheDisplayClaimed()
    {
        var table = new CalibrationTable();
        table.Add(0.62, 30, wasRight: true);
        table.Add(0.68, 10, wasRight: false);

        CalibrationBand band = table.Bands.Single(b => b.Lower == 0.6);
        Assert.Equal(0.75, band.HitRate!.Value, 6);
        Assert.Equal(((0.62 * 30) + (0.68 * 10)) / 40, band.MeanConfidence!.Value, 6);
    }

    [Fact]
    public void Bands_LeaveEmptyBandsWithNoRate()
    {
        CalibrationBand empty = new CalibrationTable().Bands[0];
        Assert.Null(empty.HitRate);
        Assert.Null(empty.MeanConfidence);
    }

    [Fact]
    public void Add_IgnoresNothingWorthRecordingAndClampsTheRest()
    {
        var table = new CalibrationTable();
        table.Add(double.NaN, 10, wasRight: true);
        table.Add(0.5, 0, wasRight: true);
        table.Add(0.5, -3, wasRight: true);
        table.Add(1.4, 5, wasRight: true);     // clamped into the top band

        Assert.Equal(5, table.TotalSeconds);
        Assert.Equal(5, table.Bands[^1].Seconds);
    }
}

public class TransitionScoringTests
{
    private static readonly MusicalKey CMajor = KeyNotation.Parse("C major");
    private static readonly MusicalKey AMinor = KeyNotation.Parse("A minor");
    private static readonly MusicalKey DMajor = KeyNotation.Parse("D major");

    private static TimedReading At(double seconds, MusicalKey key, bool settled = true) =>
        new(seconds, new ListeningReading(
            ListeningState.Listening, new KeyEstimate(key, 0.8, 0.9, settled, 20), null, null, null, 15, -20,
            TimeSpan.Zero, TimeSpan.Zero, false, TimeSpan.FromSeconds(5)));

    [Fact]
    public void Score_MeasuresFromTheBoundaryToTheFirstReadingOfTheNewKey()
    {
        TimedReading[] readings = [At(30, CMajor), At(35, CMajor), At(40, CMajor), At(45, DMajor), At(50, DMajor)];

        TransitionScore score = TransitionScoring.Score(readings, durationSeconds: 60, boundarySeconds: 36, DMajor);

        Assert.Equal(36, score.BoundarySeconds);
        Assert.Equal(9, score.SecondsToNewKey);
    }

    [Fact]
    public void Score_CountsTheOldKeyStillOnDisplayAfterTheBoundary()
    {
        // The reading at 35 shows C until the next one at 40, so 4 of those 5 seconds are after the
        // boundary at 36. C then holds 40-45, and D is right from 45.
        TimedReading[] readings = [At(30, CMajor), At(35, CMajor), At(40, CMajor), At(45, DMajor), At(50, DMajor)];

        TransitionScore score = TransitionScoring.Score(readings, 60, 36, DMajor);

        Assert.Equal(4 + 5, score.WrongSeconds);
    }

    [Fact]
    public void Score_DoesNotCountProvisionalDisplayAsWrong()
    {
        TimedReading[] readings = [At(30, CMajor), At(40, AMinor, settled: false), At(50, DMajor)];

        TransitionScore score = TransitionScoring.Score(readings, 60, 35, DMajor);

        // Only C's 5 s between the boundary and 40 are a settled wrong answer.
        Assert.Equal(5, score.WrongSeconds);
        Assert.Equal(15, score.SecondsToNewKey);
    }

    [Fact]
    public void Score_CountsTheFirstShownKey_ProvisionalOrSettled()
    {
        // The new key shows provisionally at 40 (faded, with a "?"), and settles at 50.
        TimedReading[] readings = [At(30, CMajor), At(40, DMajor, settled: false), At(50, DMajor)];

        TransitionScore score = TransitionScoring.Score(readings, 60, 35, DMajor);

        Assert.Equal(5, score.SecondsToFirstShown);
        Assert.Equal(15, score.SecondsToNewKey);
    }

    [Fact]
    public void Score_ReportsNoTimeWhenTheNewKeyNeverShows()
    {
        TimedReading[] readings = [At(30, CMajor), At(40, CMajor), At(50, CMajor)];

        TransitionScore score = TransitionScoring.Score(readings, 60, 35, DMajor);

        Assert.Null(score.SecondsToNewKey);
        Assert.Null(score.SecondsToFirstShown);
        Assert.Equal(25, score.WrongSeconds);
    }
}

public class TransitionPairingTests
{
    private static (string Name, MusicalKey Key) Track(string name, string key) => (name, KeyNotation.Parse(key));

    [Fact]
    public void Choose_PairsTracksWithDifferentKeys()
    {
        (string, MusicalKey)[] tracks =
        [
            Track("a", "C major"), Track("b", "C major"), Track("c", "A minor"),
            Track("d", "D major"), Track("e", "C major"), Track("f", "F# minor"),
        ];

        IReadOnlyList<(int First, int Second)> pairs = TransitionPairing.Choose(tracks, 6);

        Assert.NotEmpty(pairs);
        Assert.All(pairs, p => Assert.NotEqual(tracks[p.First].Item2, tracks[p.Second].Item2));
    }

    [Fact]
    public void Choose_IsDeterministicAndIgnoresInputOrder()
    {
        (string, MusicalKey)[] tracks = [.. Enumerable.Range(0, 12).Select(i => Track($"t{i:00}", i % 3 == 0 ? "C major" : "G minor"))];
        (string, MusicalKey)[] reversed = [.. tracks.Reverse()];

        var first = TransitionPairing.Choose(tracks, 5).Select(p => (tracks[p.First].Item1, tracks[p.Second].Item1)).ToList();
        var again = TransitionPairing.Choose(tracks, 5).Select(p => (tracks[p.First].Item1, tracks[p.Second].Item1)).ToList();
        var fromReversed = TransitionPairing.Choose(reversed, 5).Select(p => (reversed[p.First].Item1, reversed[p.Second].Item1)).ToList();

        Assert.Equal(first, again);
        Assert.Equal(first, fromReversed);
    }

    [Fact]
    public void Choose_ReturnsNothingWhenEveryTrackHasTheSameKey()
    {
        (string, MusicalKey)[] tracks = [Track("a", "C major"), Track("b", "C major"), Track("c", "C major")];

        Assert.Empty(TransitionPairing.Choose(tracks, 3));
        Assert.Empty(TransitionPairing.Choose([Track("a", "C major")], 3));
    }

    [Fact]
    public void Choose_NeverReturnsMoreThanRequested()
    {
        (string, MusicalKey)[] tracks = [.. Enumerable.Range(0, 30).Select(i => Track($"t{i:00}", i % 2 == 0 ? "C major" : "G minor"))];

        Assert.Equal(7, TransitionPairing.Choose(tracks, 7).Count);
    }
}

public class AudioSpliceTests
{
    [Fact]
    public void Join_WithNoCrossfadeIsAHardCut()
    {
        float[] joined = AudioSplice.Join([1f, 1f, 1f], [2f, 2f], 0, out int boundary);

        Assert.Equal([1f, 1f, 1f, 2f, 2f], joined);
        Assert.Equal(3, boundary);
    }

    [Fact]
    public void Join_CrossfadesWithEqualPowerAndMarksTheMiddle()
    {
        float[] first = [.. Enumerable.Repeat(1f, 100)];
        float[] second = [.. Enumerable.Repeat(1f, 100)];

        float[] joined = AudioSplice.Join(first, second, 40, out int boundary);

        Assert.Equal(160, joined.Length);
        Assert.Equal(80, boundary);                      // 60 solo + half of the 40-sample overlap

        // Two equal signals fading with cos and sin sum to at most sqrt(2), never dipping below 1.
        for (int i = 60; i < 100; i++)
        {
            Assert.InRange(joined[i], 1.0f - 1e-6f, 1.4143f);
        }

        Assert.Equal(1f, joined[10]);
        Assert.Equal(1f, joined[150]);
    }

    [Fact]
    public void Join_ClampsACrossfadeLongerThanEitherPiece()
    {
        float[] joined = AudioSplice.Join([1f, 1f], [2f, 2f, 2f, 2f], 100, out int boundary);

        Assert.Equal(4, joined.Length);                   // fully overlapped: the shorter piece's length is consumed
        Assert.Equal(1, boundary);
    }

    [Fact]
    public void JoinWithGap_PutsDigitalSilenceBetweenTheTracks_AndMarksWhereTheSecondStarts()
    {
        float[] first = [.. Enumerable.Repeat(1f, 1000)];
        float[] second = [.. Enumerable.Repeat(2f, 800)];

        float[] joined = AudioSplice.JoinWithGap(first, second, gapSamples: 500, fadeSamples: 20, out int boundary);

        Assert.Equal(2300, joined.Length);
        Assert.Equal(1500, boundary);
        Assert.All(joined[1000..1500], sample => Assert.Equal(0f, sample));
        Assert.Equal(1f, joined[500]);                    // away from the edges nothing is touched
        Assert.Equal(2f, joined[2000]);
    }

    [Fact]
    public void JoinWithGap_FadesEachEdgeNextToTheSilence_SoThereIsNoClick()
    {
        float[] joined = AudioSplice.JoinWithGap([.. Enumerable.Repeat(1f, 1000)], [.. Enumerable.Repeat(1f, 1000)], 500, 20, out int boundary);

        Assert.Equal(0f, joined[999]);                    // the outgoing track ends at zero...
        Assert.Equal(0f, joined[boundary]);               // ...and the incoming one starts from it
        Assert.Equal(1f, joined[979]);                    // the fade is the last 20 samples
        Assert.Equal(1f, joined[boundary + 20]);
        for (int i = 980; i < 999; i++)
        {
            Assert.True(joined[i] > joined[i + 1], "the outgoing fade only goes down");
        }
    }

    [Fact]
    public void InsertSilences_AddsSilenceAfterEveryPieceButTheLast_AndKeepsEverySample()
    {
        // 10 s at 1 kHz: pieces of 3 s, 3 s, 3 s and 1 s, so three silences of 6 s.
        float[] track = [.. Enumerable.Repeat(1f, 10_000)];

        float[] gapped = AudioSplice.InsertSilences(track, 1000, soundSeconds: 3, silenceSeconds: 6);

        Assert.Equal(10_000 + (3 * 6000), gapped.Length);
        Assert.All(gapped[3000..9000], sample => Assert.Equal(0f, sample));
        Assert.All(gapped[12_000..18_000], sample => Assert.Equal(0f, sample));
        Assert.All(gapped[21_000..27_000], sample => Assert.Equal(0f, sample));
        Assert.Equal(1f, gapped[1500]);                    // interiors are untouched: nothing is replaced
        Assert.Equal(1f, gapped[10_500]);
        Assert.Equal(1f, gapped[27_500]);
    }

    [Fact]
    public void InsertSilences_LeavesATrackNoLongerThanOnePieceAlone()
    {
        float[] track = [.. Enumerable.Repeat(0.5f, 3000)];

        Assert.Equal(track, AudioSplice.InsertSilences(track, 1000, 3, 6));
        Assert.Empty(AudioSplice.InsertSilences([], 1000, 3, 6));
    }

    [Fact]
    public void InsertSilences_FadesEachEdge_SoTheSilenceIsSilentToTheBufferAndThereIsNoClick()
    {
        float[] gapped = AudioSplice.InsertSilences([.. Enumerable.Repeat(0.3f, 9000)], 1000, 3, 6, fadeSeconds: 0.02);

        Assert.Equal(0f, gapped[2999]);                    // the piece before ends at zero
        Assert.Equal(0f, gapped[9000]);                    // the piece after starts from zero
        Assert.Equal(0.3f, gapped[2979]);
        Assert.Equal(0.3f, gapped[9020]);

        // A 10 ms block anywhere in the silence is what ListeningBuffer counts as silent.
        for (int start = 3000; start + 10 <= 9000; start += 10)
        {
            Assert.True(SignalLevel.IsSilent(gapped.AsSpan(start, 10)));
        }
    }

    [Fact]
    public void InsertSilences_RejectsPatternsThatMeanNothing()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AudioSplice.InsertSilences([1f], 1000, 0, 6));
        Assert.Throws<ArgumentOutOfRangeException>(() => AudioSplice.InsertSilences([1f], 1000, 3, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => AudioSplice.InsertSilences([1f], 0, 3, 6));
    }
}

public class ExternalPredictionsTests
{
    [Fact]
    public void Parse_ReadsAMixedInKeyStyleExport()
    {
        ExternalPredictions predictions = ExternalPredictions.Parse(
        [
            "# Results from Mixed In Key 10.3.2464.0",
            "ID\tClass\tCamelot\tKeyname",
            "4846004\t9\t10A\tB minor",
            "5740146\t1\t2A\tD# minor",
        ]);

        Assert.Equal(2, predictions.Count);
        Assert.True(predictions.TryGet("4846004.LOFI.mp3", out MusicalKey key));
        Assert.Equal(KeyNotation.Parse("B minor"), key);
        Assert.True(predictions.TryGet("5740146.LOFI", out key));
        Assert.Equal(KeyNotation.Parse("D# minor"), key);
        Assert.Equal(1, predictions.SkippedLines);        // the header row
    }

    [Theory]
    [InlineData("song.mp3\tAm", "song.flac")]
    [InlineData("song.mp3\tAm", "SONG.MP3")]
    [InlineData("Artist - Title\t8A", "Artist - Title.mp3")]
    [InlineData("song.wav | 8A", "sub/dir/song.wav")]
    public void TryGet_MatchesByFileNameWithOrWithoutExtension(string line, string trackFileName)
    {
        ExternalPredictions predictions = ExternalPredictions.Parse([line]);

        Assert.True(predictions.TryGet(trackFileName, out MusicalKey key));
        Assert.Equal(KeyNotation.Parse("A minor"), key);
    }

    [Fact]
    public void TryGet_DoesNotGuessAtAnUnknownTrack()
    {
        ExternalPredictions predictions = ExternalPredictions.Parse(["one\tC major"]);

        Assert.False(predictions.TryGet("two.mp3", out _));
    }

    [Fact]
    public void Parse_SkipsLinesWithNoReadableKeyAndKeepsTheLastOfDuplicates()
    {
        ExternalPredictions predictions = ExternalPredictions.Parse(["a\tunknown", "b\tC major", "b\tA minor"]);

        Assert.Equal(1, predictions.Count);
        Assert.Equal(1, predictions.SkippedLines);
        Assert.True(predictions.TryGet("b", out MusicalKey key));
        Assert.Equal(KeyNotation.Parse("A minor"), key);
    }
}

public class ReplayStatisticsSpanTests
{
    private static readonly MusicalKey CMajor = KeyNotation.Parse("C major");
    private static readonly MusicalKey AMinor = KeyNotation.Parse("A minor");

    private static TimedReading At(double seconds, MusicalKey key, double confidence, bool settled = true) =>
        new(seconds, new ListeningReading(
            ListeningState.Listening, new KeyEstimate(key, confidence, Math.Min(1, confidence + 0.2), settled, 20), null, null, null, 15, -20,
            TimeSpan.Zero, TimeSpan.Zero, false, TimeSpan.FromSeconds(5)));

    [Fact]
    public void SettledKeySpans_ListEverySettledStretchWithItsConfidence()
    {
        TimedReading[] readings = [At(5, AMinor, 0.3, settled: false), At(10, CMajor, 0.5), At(40, AMinor, 0.9)];

        var statistics = ReplayStatistics.From(readings, durationSeconds: 60);

        Assert.Collection(
            statistics.SettledKeySpans,
            span =>
            {
                Assert.Equal(10, span.AtSeconds);
                Assert.Equal(30, span.Seconds);
                Assert.Equal(0.5, span.Estimate.Confidence);
            },
            span =>
            {
                Assert.Equal(40, span.AtSeconds);
                Assert.Equal(20, span.Seconds);
                Assert.Equal(0.9, span.Estimate.Confidence);
            });
        Assert.Equal(AMinor, statistics.FinalSettledKey!.Key);
    }

    [Fact]
    public void FinalSettledKey_IsNullWhenTheDisplayNeverSettled()
    {
        var statistics = ReplayStatistics.From([At(5, CMajor, 0.4, settled: false)], durationSeconds: 8);

        Assert.Null(statistics.FinalSettledKey);
        Assert.Empty(statistics.SettledKeySpans);
    }
}

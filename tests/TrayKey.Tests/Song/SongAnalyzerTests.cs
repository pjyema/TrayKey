// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;
using TrayKey.Evaluation;
using TrayKey.KeyDetection;

namespace TrayKey.Tests;

/// <summary>The whole-song analysis: one pass over decoded audio that gives the key and BPM the live panel would have settled on, the key's
/// sections, the beats, the chords, the waveform and the notes. Fakes that know the answer stand for the detectors; no model, no device.</summary>
public class SongAnalyzerTests
{
    private const int Rate = 22050;

    private static readonly MusicalKey CMajor = KeyNotation.Parse("C major");
    private static readonly MusicalKey AMinor = KeyNotation.Parse("A minor");

    private static readonly ChordCrf FlatCrf = new(new double[ChordClasses.Count], new double[ChordClasses.Count, ChordClasses.Count],
        new double[ChordClasses.Count]);

    /// <summary>Reports to the one that asked, on the spot, so a test can see the order and act in the middle of a report.</summary>
    private sealed class SyncProgress(Action<SongProgress> report) : IProgress<SongProgress>
    {
        public void Report(SongProgress value) => report(value);
    }

    /// <summary>A pulse of 120 BPM, whatever the audio: only the answer matters here.</summary>
    private sealed class SteadyTempoDetector(int rate = Rate) : ITempoDetector
    {
        public string Name => "steady";

        public int RequiredSampleRate => rate;

        public int MinimumSampleCount => 6 * rate;

        public bool TryAnalyze(ReadOnlySpan<float> monoSamples, out TempoScores? scores)
        {
            var salience = new double[TempoScores.Count];
            for (int i = 0; i < salience.Length; i++)
            {
                double z = (TempoScores.BpmAt(i) - 120) / 0.6;
                salience[i] = Math.Exp(-0.5 * z * z) + 0.05;
            }

            scores = new TempoScores(salience, 0.8);
            return true;
        }
    }

    /// <summary>Wraps a key detector, runs something the first time it is asked (to act in the middle of the work) and notes that it was
    /// disposed.</summary>
    private sealed class WatchedKeyDetector(IKeyDetector inner, Action? onFirstCall = null) : IKeyDetector
    {
        private bool acted;

        public bool Disposed { get; private set; }

        public string Name => inner.Name;

        public string Identity => inner.Identity;

        public int RequiredSampleRate => inner.RequiredSampleRate;

        public int MinimumSampleCount => inner.MinimumSampleCount;

        public bool TryAnalyze(ReadOnlySpan<float> monoSamples, out KeyScores? scores)
        {
            if (!acted)
            {
                acted = true;
                onFirstCall?.Invoke();
            }

            return inner.TryAnalyze(monoSamples, out scores);
        }

        public void Dispose() => Disposed = true;
    }

    private sealed class ChordDetectorThatFails : IChordDetector
    {
        public int SampleRate => Rate;

        public int FrameSamples => 4096;

        public int HopSamples => 2205;

        public int WindowFrames => 60;

        public int EdgeFrames => 5;

        public ChordFrames Score(ReadOnlySpan<float> audio) => throw new InvalidOperationException("the chord model broke");
    }

    private static float[] Music(MusicalKey key, double seconds) => new FakeKeyDetector(Rate).Encode(key, seconds);

    private static float[] Sine(double seconds, double frequency = 440, double amplitude = 1.0) =>
        [.. Enumerable.Range(0, (int)(seconds * Rate)).Select(i => (float)(amplitude * Math.Sin(2 * Math.PI * frequency * i / Rate)))];

    private static float[] Chords(params (Chord? Chord, double Seconds)[] parts) =>
        [.. parts.SelectMany(part => Enumerable.Repeat(
            part.Chord is null ? 0f : FakeChordDetector.Level(ChordClasses.FromChord(part.Chord)), (int)Math.Round(part.Seconds * Rate)))];

    private static SongAnalyzerParts KeyAndTempoOnly() => new(new FakeKeyDetector(Rate), new SteadyTempoDetector(), null, null, null, null);

    private static SongAnalyzerParts Without(IBeatFollower? beats = null, IChordDetector? chords = null, IPitchProfiler? notes = null) =>
        new(null, new SteadyTempoDetector(), beats, chords, chords is null ? null : FlatCrf, notes);

    private static SongReport Analyze(float[] samples, Func<SongAnalyzerParts> parts, IProgress<SongProgress>? progress = null,
        CancellationToken? cancellation = null) =>
        SongAnalyzer.Analyze(samples, Rate, parts, progress, cancellation ?? TestContext.Current.CancellationToken);

    [Fact]
    public void TheOverallKeyAndBpm_AreWhatTheLivePathSettledOn_ReadThroughTheSameReplayAndTally()
    {
        float[] audio = [.. Music(CMajor, 90), .. Music(AMinor, 40)];
        IReadOnlyList<TimedReading> readings = AudioReplay.Run(
            audio, Rate, new FakeKeyDetector(Rate), new SteadyTempoDetector(), 15, continuity: TrackContinuity.Playing,
            cancellationToken: TestContext.Current.CancellationToken);
        ReplayStatistics expected = ReplayStatistics.From(readings, (double)audio.Length / Rate);

        SongReport report = Analyze(audio, KeyAndTempoOnly);

        Assert.NotNull(expected.MostDisplayed);
        Assert.NotNull(expected.TypicalBpm);
        Assert.Equal(expected.MostDisplayed, report.Key?.Key);
        Assert.Equal(expected.TypicalBpm, report.Tempo?.Bpm);
        Assert.Equal(130.0, report.DurationSeconds, precision: 6);
        Assert.Equal(readings.Count(r => r.Reading.Tempo is not null), report.TempoCurve.Count);
        Assert.All(report.TempoCurve, point => Assert.InRange(point.Bpm, 119, 121));
    }

    [Fact]
    public void ASongThatChangesKey_ShowsItsSections_AndTheOverallKeyIsTheOneHeardLongest()
    {
        float[] audio = [.. Music(CMajor, 150), .. Music(KeyNotation.Parse("E major"), 100)];

        SongReport report = Analyze(audio, KeyAndTempoOnly);

        Assert.Equal(CMajor, report.Key?.Key);
        Assert.Equal(2, report.KeySections.Count);
        Assert.Equal(0, report.KeySections[0].StartSeconds);
        Assert.Equal(audio.Length / (double)Rate, report.KeySections[^1].EndSeconds, precision: 6);
    }

    [Fact]
    public void TheSections_AreReadFromWhatTheChordNetworkHearsOfTheKeyToo()
    {
        float[] audio = [.. Music(CMajor, 100), .. Music(KeyNotation.Parse("E major"), 40)];
        SongAnalyzerParts With(MusicalKey? heard) =>
            KeyAndTempoOnly() with { Chords = new FakeChordDetector { Key = heard }, Crf = FlatCrf };

        Assert.Equal(2, Analyze(audio, () => With(null)).KeySections.Count);
        Assert.Equal(CMajor, Assert.Single(Analyze(audio, () => With(CMajor)).KeySections).Key);
    }

    [Fact]
    public void TheChords_AreRunsOfOneClass_AFlickerIsFoldedIntoTheLongerNeighbour_AndTheLastEndsWithTheSong()
    {
        var c = new Chord(0, ChordQuality.Major);
        var f = new Chord(5, ChordQuality.Major);
        var g = new Chord(7, ChordQuality.Major);
        float[] audio = Chords((c, 2.0), (f, 0.2), (g, 2.0));

        SongReport report = Analyze(audio, () => Without(chords: new FakeChordDetector()));

        IReadOnlyList<ChordSegment> chords = report.Chords!;
        Assert.Equal([c, g], chords.Select(segment => segment.Chord));
        Assert.Equal(0, chords[0].StartSeconds);
        Assert.Equal(chords[0].EndSeconds, chords[1].StartSeconds);
        Assert.Equal(report.DurationSeconds, chords[^1].EndSeconds, precision: 9);
        Assert.Equal(4.2, report.DurationSeconds, precision: 6);
    }

    [Fact]
    public void EveryChord_CarriesTheCertaintyOfItsFrames_WhichAModelThatLeavesNoDoubtPutsNearOne()
    {
        float[] audio = Chords((new Chord(0, ChordQuality.Major), 2.0), (new Chord(7, ChordQuality.Major), 2.0));

        IReadOnlyList<ChordSegment> chords = Analyze(audio, () => Without(chords: new FakeChordDetector())).Chords!;

        Assert.Equal(2, chords.Count);
        Assert.All(chords, segment => Assert.InRange(segment.Confidence, 0.99, 0.99999));
    }

    [Fact]
    public void TheChordOptions_ReachTheChordStage()
    {
        var c = new Chord(0, ChordQuality.Major);
        var f = new Chord(5, ChordQuality.Major);
        var g = new Chord(7, ChordQuality.Major);
        float[] audio = Chords((c, 2.0), (f, 0.2), (g, 2.0));
        SongAnalyzerParts WithOptions(ChordOptions options) => Without(chords: new FakeChordDetector()) with { ChordOptions = options };

        IReadOnlyList<ChordSegment> byDefault = Analyze(audio, () => Without(chords: new FakeChordDetector())).Chords!;
        IReadOnlyList<ChordSegment> unshifted = Analyze(audio, () => WithOptions(new ChordOptions(BoundaryShiftSeconds: 0))).Chords!;
        IReadOnlyList<ChordSegment> unfolded = Analyze(audio, () => WithOptions(new ChordOptions(ShortestSeconds: 0))).Chords!;

        // The flicker is folded into C, which then ends at 2.2 s, or half a frame before that with the default shift.
        Assert.Equal(2.15, byDefault[0].EndSeconds, precision: 9);
        Assert.Equal(2.2, unshifted[0].EndSeconds, precision: 9);
        Assert.Equal([c, f, g], unfolded.Select(segment => segment.Chord));
    }

    private static SongAnalyzerParts WithBeats(ChordBeatUse use, bool beatFollower = true) =>
        Without(beatFollower ? new FakeBeatFollower(Rate, 120) : null, new FakeChordDetector()) with { ChordOptions = new ChordOptions(Beats: use) };

    private static float[] ThreeChords() => Chords(
        (new Chord(0, ChordQuality.Major), 3.37), (new Chord(7, ChordQuality.Major), 3.31), (new Chord(5, ChordQuality.Major), 3.32));

    private static bool OnATatum(double seconds, IReadOnlyList<double> beats) =>
        ChordBeats.Tatums(beats).Any(tatum => Math.Abs(tatum - seconds) < 1e-9);

    [Fact]
    public void WithNoBeatUse_TheChordsAreTodaysExactly_WhateverTheBeatsAre()
    {
        float[] audio = ThreeChords();

        SongReport none = Analyze(audio, () => WithBeats(ChordBeatUse.None));
        SongReport withoutBeats = Analyze(audio, () => WithBeats(ChordBeatUse.None, beatFollower: false));

        Assert.True(none.BeatSeconds.Count >= ChordBeats.MinimumBeats);
        Assert.Equal(withoutBeats.Chords, none.Chords);
        Assert.Equal(3, none.Chords!.Count);
        Assert.Equal(3.35, none.Chords[0].EndSeconds, precision: 9);
        Assert.False(OnATatum(none.Chords[0].EndSeconds, none.BeatSeconds));
    }

    [Fact]
    public void WithSnap_EveryChordChangeLandsOnABeatOrAHalfBeat_AndTheSongsEndsStayPut()
    {
        SongReport report = Analyze(ThreeChords(), () => WithBeats(ChordBeatUse.Snap));

        IReadOnlyList<ChordSegment> chords = report.Chords!;
        Assert.Equal(3, chords.Count);
        Assert.Equal(0, chords[0].StartSeconds);
        Assert.Equal(report.DurationSeconds, chords[^1].EndSeconds, precision: 9);
        Assert.All(chords.Skip(1), segment => Assert.True(OnATatum(segment.StartSeconds, report.BeatSeconds), $"{segment.StartSeconds}"));
    }

    [Fact]
    public void WithNoBeatFollower_SnapGivesTodaysChords()
    {
        float[] audio = ThreeChords();

        Assert.Equal(
            Analyze(audio, () => WithBeats(ChordBeatUse.None, beatFollower: false)).Chords,
            Analyze(audio, () => WithBeats(ChordBeatUse.Snap, beatFollower: false)).Chords);
    }

    [Fact]
    public void WithTooFewBeats_NothingIsSnapped()
    {
        // Fewer beats than the eight it takes to trust them: nothing is snapped.
        float[] audio = Chords((new Chord(0, ChordQuality.Major), 1.37), (new Chord(7, ChordQuality.Major), 1.63));

        SongReport report = Analyze(audio, () => WithBeats(ChordBeatUse.Snap));

        Assert.True(report.BeatSeconds.Count < ChordBeats.MinimumBeats);
        Assert.Equal(1.35, report.Chords![0].EndSeconds, precision: 9);
    }

    [Fact]
    public void WithABeatUse_TheChordStageIsStillToldItFinished_BeforeTheEnd()
    {
        var all = new List<SongProgress>();

        _ = Analyze(ThreeChords(), () => WithBeats(ChordBeatUse.Snap), new SyncProgress(all.Add));

        int finished = all.IndexOf(new SongProgress(SongStage.Chords, Finished: true));
        Assert.True(finished > all.IndexOf(new SongProgress(SongStage.Chords, Finished: false)));
        Assert.True(finished < all.Count - 1);
        Assert.Equal(new SongProgress(SongStage.Done, Finished: true), all[^1]);
    }

    [Fact]
    public void WithoutAChordDetector_TheChordsAreNull_NotEmpty()
    {
        SongReport report = Analyze(Music(CMajor, 20), KeyAndTempoOnly);

        Assert.Null(report.Chords);
    }

    [Fact]
    public void TheBeats_AreTheTimesTheBeatReplayTellsOf_WithNoTempoDetectorRunAgain()
    {
        float[] audio = [.. Enumerable.Range(0, 20 * Rate).Select(i => (float)(0.2 * Math.Sin(i * 0.05)))];
        double[] expected =
            [.. BeatReplay.Run(
                audio, Rate, new FakeBeatFollower(Rate, 120, firstBeatSample: 0.25 * Rate), tempoDetector: null,
                cancellationToken: TestContext.Current.CancellationToken).Times];

        SongReport report = Analyze(audio, () => Without(beats: new FakeBeatFollower(Rate, 120, firstBeatSample: 0.25 * Rate)));

        Assert.NotEmpty(expected);
        Assert.Equal(expected, report.BeatSeconds);
    }

    [Fact]
    public void ASongLongerThanThirtyMinutes_IsRefusedBeforeAnyDetectorIsMade()
    {
        const int LowRate = 100;                                    // a long song in few samples: the rule reads the length in seconds
        var samples = new float[((30 * 60) + 1) * LowRate];
        int made = 0;

        var thrown = Assert.Throws<SongTooLongException>(() => SongAnalyzer.Analyze(
            samples, LowRate, () => { made++; return KeyAndTempoOnly(); }, null, CancellationToken.None));

        Assert.Equal(0, made);
        Assert.Equal(1801, thrown.Seconds, precision: 6);
    }

    [Fact]
    public void ASongOfExactlyThirtyMinutes_IsNotRefused()
    {
        var samples = new float[30 * 60 * 100];

        SongReport report = SongAnalyzer.Analyze(
            samples, 100, () => new SongAnalyzerParts(null, new SteadyTempoDetector(100), null, null, null, null), null,
            TestContext.Current.CancellationToken);

        Assert.Equal(1800, report.DurationSeconds);
    }

    [Fact]
    public void ASilentSong_HasNoKeyAndNoTempo_ButStillHasItsLengthAndItsWaveform()
    {
        SongReport report = Analyze(new float[30 * Rate], KeyAndTempoOnly);

        Assert.Null(report.Key);
        Assert.Null(report.Tempo);
        Assert.Empty(report.KeySections);
        Assert.Equal(30, report.DurationSeconds);
        Assert.Equal(3000, report.Waveform.Min.Length);
        Assert.All(report.Waveform.Max, value => Assert.Equal(0f, value));
    }

    [Fact]
    public void Progress_StartsEveryStageInOrder_AndTheStagesWithNoDetectorAreNotReported()
    {
        var all = new List<SongProgress>();
        _ = Analyze(
            Music(CMajor, 20),
            () => new SongAnalyzerParts(
                new FakeKeyDetector(Rate), new SteadyTempoDetector(), new FakeBeatFollower(Rate, 120), new FakeChordDetector(), FlatCrf, null),
            new SyncProgress(all.Add));
        var some = new List<SongProgress>();
        _ = Analyze(Music(CMajor, 20), KeyAndTempoOnly, new SyncProgress(some.Add));

        Assert.Equal(
            [SongStage.KeyAndTempo, SongStage.Beats, SongStage.Chords, SongStage.Notes], all.Where(p => !p.Finished && p.Stage != SongStage.Done)
                .Select(p => p.Stage));
        Assert.Equal([SongStage.KeyAndTempo, SongStage.Notes], some.Where(p => !p.Finished && p.Stage != SongStage.Done).Select(p => p.Stage));
        Assert.Equal(SongStage.Done, all[^1].Stage);
        Assert.Equal(SongStage.Done, some[^1].Stage);
    }

    [Fact]
    public void EveryStage_IsReportedStarted_ThenFinished_AndNotesHasOne()
    {
        var all = new List<SongProgress>();
        _ = Analyze(
            Music(CMajor, 20),
            () => new SongAnalyzerParts(
                new FakeKeyDetector(Rate), new SteadyTempoDetector(), new FakeBeatFollower(Rate, 120), new FakeChordDetector(), FlatCrf, null),
            new SyncProgress(all.Add));

        foreach (SongStage stage in new[] { SongStage.KeyAndTempo, SongStage.Beats, SongStage.Chords, SongStage.Notes })
        {
            int started = all.IndexOf(new SongProgress(stage, Finished: false));
            int finished = all.IndexOf(new SongProgress(stage, Finished: true));
            Assert.True(started >= 0, $"{stage} was never reported started");
            Assert.True(finished > started, $"{stage} was not reported finished after it started");
            Assert.Single(all, p => p.Stage == stage && !p.Finished);
            Assert.Single(all, p => p.Stage == stage && p.Finished);
            Assert.True(finished < all.Count - 1, $"{stage} finished after Done");
        }

        Assert.Equal(new SongProgress(SongStage.Done, Finished: true), all[^1]);
    }

    [Fact]
    public void Cancelling_WhenTheKeyStageIsReported_StopsTheAnalysisWithinASecond()
    {
        using var cancellation = new CancellationTokenSource();
        float[] audio = Music(CMajor, 600);
        var watch = new Stopwatch();

        var progress = new SyncProgress(stage =>
        {
            if (stage is { Stage: SongStage.KeyAndTempo, Finished: false })
            {
                cancellation.Cancel();
                watch.Start();
            }
        });

        Assert.ThrowsAny<OperationCanceledException>(() => Analyze(audio, KeyAndTempoOnly, progress, cancellation.Token));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), $"stopped after {watch.Elapsed}");
    }

    [Fact]
    public void Cancelling_InTheMiddleOfTheReplay_StopsItWithinASecond_NotAtTheEndOfTheSong()
    {
        using var cancellation = new CancellationTokenSource();
        float[] audio = Music(CMajor, 1500);
        var watch = new Stopwatch();
        var detector = new WatchedKeyDetector(new FakeKeyDetector(Rate), () =>
        {
            cancellation.Cancel();
            watch.Start();
        });

        Assert.ThrowsAny<OperationCanceledException>(() => Analyze(
            audio, () => new SongAnalyzerParts(detector, new SteadyTempoDetector(), null, null, null, null), cancellation: cancellation.Token));

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), $"stopped after {watch.Elapsed}");
    }

    [Fact]
    public void AStageThatFails_FailsTheAnalysis_WithItsOwnException_NotTheCancellationItCausedInTheOthers()
    {
        var thrown = Assert.Throws<InvalidOperationException>(() => Analyze(
            Music(CMajor, 60),
            () => new SongAnalyzerParts(
                new FakeKeyDetector(Rate), new SteadyTempoDetector(), new FakeBeatFollower(Rate, 120), new ChordDetectorThatFails(), FlatCrf, null)));

        Assert.Equal("the chord model broke", thrown.Message);
    }

    [Fact]
    public void TheWaveform_HasABucketForEveryTenMilliseconds_AndAFullScaleSineFillsEachOne()
    {
        SongReport report = Analyze(Sine(2.5), () => Without());

        Assert.Equal(250, report.Waveform.Min.Length);
        Assert.Equal(report.Waveform.Min.Length, report.Waveform.Max.Length);
        Assert.All(report.Waveform.Min, value => Assert.InRange(value, -1f, -0.99f));
        Assert.All(report.Waveform.Max, value => Assert.InRange(value, 0.99f, 1f));
    }

    [Fact]
    public void TheWaveformsBucketCount_IsTheLengthInHundredthsOfASecond_RoundedUp()
    {
        var audio = new float[(3 * Rate) + 7];

        SongReport report = Analyze(audio, () => Without());

        Assert.Equal((int)Math.Ceiling(audio.Length * 100.0 / Rate), report.Waveform.Min.Length);
        Assert.Equal(301, report.Waveform.Min.Length);
    }

    [Fact]
    public void TheNotes_AreNullInSilence_AndTheTonesOwnNoteOtherwise()
    {
        SongReport silent = Analyze(new float[10 * Rate], () => Without(notes: new ChromaProfiler(Rate)));
        SongReport tone = Analyze(Sine(10, 440, 0.5), () => Without(notes: new ChromaProfiler(Rate)));

        Assert.Null(silent.Notes.At(5));
        Assert.Null(tone.Notes.At(0));                             // not enough music yet to hear anything
        Assert.Equal(9, tone.Notes.At(5)!.Strongest);              // A
        Assert.Equal(9, tone.Notes.At(9.9)!.Strongest);
        Assert.Equal(9, tone.Notes.At(1000)!.Strongest);           // past the end: the last measurement
    }

    [Fact]
    public void WithoutAPitchProfiler_TheNotesAreNeverThere()
    {
        SongReport report = Analyze(Sine(10), () => Without());

        Assert.Null(report.Notes.At(5));
    }

    [Fact]
    public void EveryDetectorTheFactoryMade_IsDisposedWhenTheAnalysisEnds()
    {
        var made = new List<WatchedKeyDetector>();

        _ = Analyze(Music(CMajor, 20), () =>
        {
            var key = new WatchedKeyDetector(new FakeKeyDetector(Rate));
            lock (made)
            {
                made.Add(key);
            }

            return new SongAnalyzerParts(key, new SteadyTempoDetector(), null, null, null, null);
        });

        Assert.NotEmpty(made);
        Assert.All(made, key => Assert.True(key.Disposed));
    }
}

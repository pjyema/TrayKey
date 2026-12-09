// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Evaluation;

namespace TrayKey.Tests;

public class LiveAnalyzerTests
{
    private const int Rate = 1000;
    private static readonly MusicalKey CMajor = KeyNotation.Parse("C major");
    private static readonly MusicalKey AMinor = KeyNotation.Parse("A minor");
    private static readonly MusicalKey EMajor = KeyNotation.Parse("E major");

    private static float[] Concat(params float[][] parts) => [.. parts.SelectMany(p => p)];

    [Fact]
    public void Analyze_ReportsIdleBeforeAnythingPlays()
    {
        var detector = new FakeKeyDetector(Rate);
        var analyzer = new LiveAnalyzer(new ListeningBuffer(Rate, 15), detector);

        ListeningReading reading = analyzer.Analyze(1000);

        Assert.Equal(ListeningState.Idle, reading.State);
        Assert.Null(reading.Key);
        Assert.Equal(0, detector.Calls);   // idle costs nothing: the model is not run
    }

    /// <summary>A profiler that reports a fixed profile, counts its calls, and can be told to hear nothing.</summary>
    private sealed class FakePitchProfiler(int sampleRate = Rate, double minimumSeconds = 2.0) : IPitchProfiler
    {
        public int Calls { get; private set; }

        public bool HearsNotes { get; set; } = true;

        public int RequiredSampleRate => sampleRate;

        public int MinimumSampleCount => (int)(sampleRate * minimumSeconds);

        public bool TryProfile(ReadOnlySpan<float> monoSamples, out PitchProfile? profile)
        {
            Calls++;
            profile = null;
            return HearsNotes && PitchProfile.TryCreate([1, 0, 0, 0, 0.5, 0, 0, 0.8, 0, 0, 0, 0], out profile);
        }
    }

    [Fact]
    public void ThePitchProfiler_IsNotRun_UnlessTheHostAsksForNotes()
    {
        var detector = new FakeKeyDetector(Rate);
        var profiler = new FakePitchProfiler();
        var buffer = new ListeningBuffer(Rate, 15);
        buffer.Append(detector.Encode(CMajor, 10), 10_000);
        var analyzer = new LiveAnalyzer(buffer, detector, pitchProfiler: profiler);

        ListeningReading reading = analyzer.Analyze(10_000);

        Assert.Equal(ListeningState.Listening, reading.State);
        Assert.Null(reading.Pitch);
        Assert.Equal(0, profiler.Calls);   // a hidden panel costs nothing
    }

    [Fact]
    public void WhenAskedForNotes_TheReadingCarriesThem()
    {
        var detector = new FakeKeyDetector(Rate);
        var profiler = new FakePitchProfiler();
        var buffer = new ListeningBuffer(Rate, 15);
        buffer.Append(detector.Encode(CMajor, 10), 10_000);
        var analyzer = new LiveAnalyzer(buffer, detector, pitchProfiler: profiler) { ProfilesPitch = true };

        ListeningReading reading = analyzer.Analyze(10_000);

        Assert.NotNull(reading.Pitch);
        Assert.Equal(0, reading.Pitch.Strongest);
        Assert.Equal(1, profiler.Calls);
    }

    [Fact]
    public void NotesThatCannotBeHeard_LeaveTheKeyAnswerAlone()
    {
        var detector = new FakeKeyDetector(Rate);
        var buffer = new ListeningBuffer(Rate, 15);
        buffer.Append(detector.Encode(CMajor, 10), 10_000);
        var analyzer = new LiveAnalyzer(buffer, detector, pitchProfiler: new FakePitchProfiler { HearsNotes = false }) { ProfilesPitch = true };

        ListeningReading reading = analyzer.Analyze(10_000);

        Assert.Null(reading.Pitch);
        Assert.Equal(CMajor, reading.Key!.Key);
    }

    [Fact]
    public void TheNotesAreNotMeasured_WhileTheWindowIsShorterThanTheProfilerNeeds()
    {
        var detector = new FakeKeyDetector(Rate, minimumSeconds: 1);
        var profiler = new FakePitchProfiler(minimumSeconds: 5);
        var buffer = new ListeningBuffer(Rate, 15);
        buffer.Append(detector.Encode(CMajor, 3), 3_000);
        var analyzer = new LiveAnalyzer(buffer, detector, pitchProfiler: profiler) { ProfilesPitch = true };

        ListeningReading reading = analyzer.Analyze(3_000);

        Assert.NotNull(reading.Key);       // the key already has an answer
        Assert.Null(reading.Pitch);        // the notes wait for enough audio
        Assert.Equal(0, profiler.Calls);
    }

    [Fact]
    public void AProfilerAtTheWrongRate_IsRefusedAtOnce()
    {
        var detector = new FakeKeyDetector(Rate);

        Assert.Throws<ArgumentException>(() =>
            new LiveAnalyzer(new ListeningBuffer(Rate, 15), detector, pitchProfiler: new FakePitchProfiler(sampleRate: 22050)));
    }

    [Fact]
    public void Analyze_BuffersUntilTheDetectorHasEnoughAudio()
    {
        var detector = new FakeKeyDetector(Rate, minimumSeconds: 3);
        var buffer = new ListeningBuffer(Rate, 15);
        buffer.Append(detector.Encode(CMajor, 2), 2000);

        ListeningReading reading = new LiveAnalyzer(buffer, detector).Analyze(2000);

        Assert.Equal(ListeningState.Buffering, reading.State);
        Assert.Equal(2.0, reading.WindowSeconds, 2);
        Assert.Equal(0, detector.Calls);
    }

    [Fact]
    public void Replay_SettlesOnTheKeyAndSlowsDownOnceSettled()
    {
        var detector = new FakeKeyDetector(Rate);

        IReadOnlyList<TimedReading> readings = AudioReplay.Run(detector.Encode(CMajor, 60), detector, 15);

        ListeningReading last = readings[^1].Reading;
        Assert.Equal(ListeningState.Listening, last.State);
        Assert.Equal(CMajor, last.Key!.Key);
        Assert.True(last.Key.IsSettled);
        Assert.Equal(TimeSpan.FromSeconds(5), last.NextAnalysisDelay);

        // Before settling, readings come at the faster warm-up pace.
        TimedReading firstListening = readings.First(r => r.Reading.State == ListeningState.Listening);
        Assert.False(firstListening.Reading.Key!.IsSettled);
        Assert.Equal(TimeSpan.FromSeconds(2.5), firstListening.Reading.NextAnalysisDelay);

        // A first answer arrives within a few seconds of the music starting.
        Assert.InRange(firstListening.AtSeconds, 3, 6);
    }

    [Fact]
    public void Replay_StartsOverAfterAGapBetweenTracks()
    {
        var detector = new FakeKeyDetector(Rate);
        float[] audio = Concat(detector.Encode(CMajor, 40), new float[2 * Rate], detector.Encode(AMinor, 40));

        IReadOnlyList<TimedReading> readings = AudioReplay.Run(audio, detector, 15);

        TimedReading restart = Assert.Single(readings, r => r.Reading.StartedNewSegment);
        Assert.InRange(restart.AtSeconds, 42, 46);

        // Before the gap, C major. After it, A minor - and never a blend of the two, because the
        // tracker was reset rather than left to decay.
        Assert.All(
            readings.Where(r => r.AtSeconds < 40 && r.Reading.State == ListeningState.Listening),
            r => Assert.Equal(CMajor, r.Reading.Key!.Key));
        Assert.All(
            readings.Where(r => r.AtSeconds > 42 && r.Reading.State == ListeningState.Listening),
            r => Assert.Equal(AMinor, r.Reading.Key!.Key));

        // The first reading after the restart is provisional again.
        ListeningReading afterRestart = readings.First(r => r.AtSeconds > 42 && r.Reading.State == ListeningState.Listening).Reading;
        Assert.False(afterRestart.Key!.IsSettled);
    }

    [Fact]
    public void Replay_StartsOverWhereAMediaSessionAnnouncesTheNextTrack_WithNoGapInTheAudio()
    {
        // What the app does with a player that has a media session: the change is heard at once, not after decay.
        var detector = new FakeKeyDetector(Rate);
        float[] audio = Concat(detector.Encode(CMajor, 60), detector.Encode(EMajor, 60));

        IReadOnlyList<TimedReading> readings = AudioReplay.Run(
            audio, Rate, detector, null, 15, trackStartSeconds: 60, cancellationToken: TestContext.Current.CancellationToken);

        // The announcement ends the wait at once, so the old key goes straight away: the reading at the change has none.
        TimedReading restart = Assert.Single(readings, r => r.Reading.StartedNewSegment);
        Assert.InRange(restart.AtSeconds, 60, 60.05);
        Assert.Null(restart.Reading.Key);
        Assert.All(readings.Where(r => r.AtSeconds > 60 && r.Reading.Key is not null), r => Assert.Equal(EMajor, r.Reading.Key!.Key));
        TimedReading first = readings.First(r => r.AtSeconds > 60 && r.Reading.Key is not null);
        Assert.InRange(first.AtSeconds - 60, 3, 5.1);
    }

    [Fact]
    public void Replay_ReportsIdleDuringTheGap()
    {
        var detector = new FakeKeyDetector(Rate);
        float[] audio = Concat(detector.Encode(CMajor, 20), new float[5 * Rate], detector.Encode(CMajor, 10));

        IReadOnlyList<TimedReading> readings = AudioReplay.Run(audio, detector, 15);

        Assert.Contains(readings, r => r.AtSeconds is > 21.5 and < 25 && r.Reading.State == ListeningState.Idle);
    }

    [Fact]
    public void Replay_FollowsAKeyChangeWithNoGapWithinAReasonableTime()
    {
        // Gapless playback or a DJ mix: no silence, so only the smoothing can notice the change.
        var detector = new FakeKeyDetector(Rate);
        float[] audio = Concat(detector.Encode(CMajor, 60), detector.Encode(EMajor, 60));

        IReadOnlyList<TimedReading> readings = AudioReplay.Run(audio, detector, 15);

        TimedReading switched = readings.First(r => r.AtSeconds > 60 && r.Reading.Key?.Key == EMajor);
        Assert.InRange(switched.AtSeconds - 60, 5, 30);

        // And once switched, it stays switched.
        Assert.All(readings.Where(r => r.AtSeconds > switched.AtSeconds), r => Assert.Equal(EMajor, r.Reading.Key!.Key));
    }

    [Fact]
    public void Constructor_NeedsAtLeastOneDetector()
    {
        Assert.Throws<ArgumentException>(() => new LiveAnalyzer(new ListeningBuffer(Rate, 15), null, null));
    }

    [Fact]
    public void Constructor_RejectsABufferAtTheWrongSampleRate()
    {
        var detector = new FakeKeyDetector(22050);

        Assert.Throws<ArgumentException>(() => new LiveAnalyzer(new ListeningBuffer(48000, 15), detector));
    }
}

public class ReplayStatisticsTests
{
    private static readonly MusicalKey CMajor = KeyNotation.Parse("C major");
    private static readonly MusicalKey AMinor = KeyNotation.Parse("A minor");

    private static TimedReading At(double seconds, MusicalKey key, bool settled = true) =>
        new(seconds, new ListeningReading(
            ListeningState.Listening, new KeyEstimate(key, 0.8, 0.9, settled, 20), null, null, null, 15, -20,
            TimeSpan.Zero, TimeSpan.Zero, false, TimeSpan.FromSeconds(5)));

    [Fact]
    public void From_WeighsEachDisplayedKeyByHowLongItWasShown()
    {
        TimedReading[] readings =
        [
            At(5, AMinor, settled: false),   // warm-up: not counted
            At(10, CMajor),
            At(40, AMinor),
            At(50, CMajor),
        ];

        var statistics = ReplayStatistics.From(readings, durationSeconds: 60);

        Assert.Equal(10, statistics.FirstSettledAtSeconds);
        Assert.Equal(50, statistics.SettledSeconds);
        Assert.Equal(CMajor, statistics.MostDisplayed);
        Assert.Equal(0.8, statistics.ShareOfSettledTime(k => k == CMajor), 3);
    }

    [Fact]
    public void From_ReportsNothingWhenTheDisplayNeverSettled()
    {
        var statistics = ReplayStatistics.From([At(5, CMajor, settled: false)], durationSeconds: 8);

        Assert.Null(statistics.MostDisplayed);
        Assert.Null(statistics.FirstSettledAtSeconds);
        Assert.Equal(0, statistics.ShareOfSettledTime(_ => true));
    }
}

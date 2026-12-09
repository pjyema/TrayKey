// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>
/// The first key comes as soon as there is audio to read it from: while buffering, the next analysis is due when the
/// missing audio will have arrived, not at the next warm-up tick, which used to make it 5 s after music started.
/// </summary>
public class FirstKeyTimingTests
{
    private const int Rate = 1000;
    private static readonly MusicalKey CMajor = KeyNotation.Parse("C major");
    private static readonly MusicalKey AMinor = KeyNotation.Parse("A minor");

    private static float[] Music(MusicalKey key, double seconds) => new FakeKeyDetector(Rate).Encode(key, seconds);

    /// <summary>A tempo detector that needs six seconds, as the real one does, and finds no pulse: only its timing matters here.</summary>
    private sealed class SixSecondTempoDetector : ITempoDetector
    {
        public string Name => "fake tempo";

        public int RequiredSampleRate => Rate;

        public int MinimumSampleCount => 6 * Rate;

        public bool TryAnalyze(ReadOnlySpan<float> monoSamples, out TempoScores? scores)
        {
            scores = null;
            return false;
        }
    }

    private static double FirstKeyAfter(IReadOnlyList<TimedReading> readings, double startSeconds) =>
        readings.First(timed => timed.AtSeconds > startSeconds && timed.Reading.State == ListeningState.Listening).AtSeconds - startSeconds;

    [Fact]
    public void TheFirstKey_ComesThreeSecondsAfterMusicStarts_NotFive()
    {
        IReadOnlyList<TimedReading> readings = AudioReplay.Run(Music(CMajor, 20), new FakeKeyDetector(Rate), 15);

        Assert.InRange(FirstKeyAfter(readings, 0), 3.0, 3.05);
    }

    [Fact]
    public void TheFirstKeyOfAnAnnouncedTrack_ComesThreeSecondsAfterTheAnnouncement()
    {
        float[] twoTracks = [.. Music(CMajor, 20), .. Music(AMinor, 20)];

        IReadOnlyList<TimedReading> readings = AudioReplay.Run(
            twoTracks, Rate, new FakeKeyDetector(Rate), null, 15, trackStartSeconds: 20, cancellationToken: TestContext.Current.CancellationToken);

        Assert.InRange(FirstKeyAfter(readings, 20), 3.0, 3.05);
        Assert.Equal(AMinor, readings.First(timed => timed.AtSeconds > 23 && timed.Reading.Key is not null).Reading.Key!.Key);
    }

    [Fact]
    public void ANoisierWarmUp_GivesTheSameFirstKey_ItOnlyAddsProvisionalReadingsAfterIt()
    {
        var options = new LiveAnalyzerOptions { WarmUpIntervalSeconds = 1.5 };

        IReadOnlyList<TimedReading> readings = AudioReplay.Run(Music(CMajor, 20), new FakeKeyDetector(Rate), 15, options);

        Assert.InRange(FirstKeyAfter(readings, 0), 3.0, 3.05);
        double[] listening = [.. readings.Where(timed => timed.Reading.State == ListeningState.Listening).Select(timed => timed.AtSeconds).Take(3)];
        Assert.InRange(listening[1] - listening[0], 1.49, 1.51);       // then a reading every 1.5 s while it settles
    }

    [Fact]
    public void WhileBuffering_TheDetectorIsNotRun_AndTheNextLookIsWhenEnoughAudioWillHaveArrived()
    {
        var detector = new FakeKeyDetector(Rate);
        var buffer = new ListeningBuffer(Rate, 15);
        var analyzer = new LiveAnalyzer(buffer, detector);
        buffer.Append(Music(CMajor, 1), 1000);

        ListeningReading reading = analyzer.Analyze(1000);

        Assert.Equal(ListeningState.Buffering, reading.State);
        Assert.Equal(0, detector.Calls);                                   // buffering costs nothing
        Assert.Equal(2.0, reading.NextAnalysisDelay.TotalSeconds, 3);       // three seconds are needed, one is there
    }

    [Fact]
    public void TheTempo_WhichNeedsSixSeconds_IsLookedAtTheMomentItHasThem_NotAtTheTickAfter()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        var analyzer = new LiveAnalyzer(buffer, new FakeKeyDetector(Rate), new SixSecondTempoDetector());
        buffer.Append(Music(CMajor, 5.5), 5500);

        ListeningReading reading = analyzer.Analyze(5500);

        Assert.Equal(ListeningState.Listening, reading.State);            // the key has its three seconds
        Assert.Equal(0.5, reading.NextAnalysisDelay.TotalSeconds, 3);     // and the tempo will have its six in half a second
    }

    [Fact]
    public void OnceEveryDetectorHasWhatItNeeds_TheSettledIntervalIsUntouched()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        var analyzer = new LiveAnalyzer(buffer, new FakeKeyDetector(Rate));
        ListeningReading reading = analyzer.Analyze(0);
        for (int second = 1; second <= 40; second++)
        {
            buffer.Append(Music(CMajor, 1), second * 1000L);
            reading = analyzer.Analyze(second * 1000L);
        }

        Assert.True(reading.Key!.IsSettled);
        Assert.Equal(5.0, reading.NextAnalysisDelay.TotalSeconds, 3);       // a key-only analyzer is not made to hurry by a tempo it does not have
    }

    [Theory]
    [InlineData(2.95, 0.1)]      // never sooner than 0.1 s
    [InlineData(0.0, 2.5)]       // never later than the warm-up interval, however much is missing
    public void TheWaitIsClampedBetweenAnEagerTickAndTheWarmUpInterval(double heldSeconds, double expected)
    {
        var buffer = new ListeningBuffer(Rate, 15);
        var analyzer = new LiveAnalyzer(buffer, new FakeKeyDetector(Rate));
        if (heldSeconds > 0)
        {
            buffer.Append(Music(CMajor, heldSeconds), 3000);
        }
        else
        {
            buffer.Append(Music(CMajor, 0.01), 10);      // a first block: nearly all of the three seconds is still missing
        }

        ListeningReading reading = analyzer.Analyze(heldSeconds > 0 ? 3000 : 10);

        Assert.Equal(ListeningState.Buffering, reading.State);
        Assert.Equal(expected, reading.NextAnalysisDelay.TotalSeconds, 3);
    }
}

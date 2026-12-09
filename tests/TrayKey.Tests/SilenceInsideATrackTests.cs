// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Evaluation;

namespace TrayKey.Tests;

/// <summary>
/// A rest inside a slow piece is not the end of it: with a media session playing the track, the key is kept
/// through the silence, and the silence neither ages the evidence nor counts as new music.
/// </summary>
public class SilenceInsideATrackTests
{
    private const int Rate = 1000;
    private static readonly MusicalKey CMajor = KeyNotation.Parse("C major");
    private static readonly MusicalKey AMinor = KeyNotation.Parse("A minor");

    private static float[] Music(MusicalKey key, double seconds) => new FakeKeyDetector(Rate).Encode(key, seconds);

    private static float[] Silence(double seconds) => new float[(int)(seconds * Rate)];

    private static float[] Concat(params float[][] parts) => [.. parts.SelectMany(part => part)];

    /// <summary>Appends in 10 ms blocks with matching timestamps, as a live device would.</summary>
    private static long Feed(ListeningBuffer buffer, float[] audio, long startMilliseconds)
    {
        const int block = Rate / 100;
        long now = startMilliseconds;
        for (int i = 0; i < audio.Length; i += block)
        {
            now += 10;
            buffer.Append(audio.AsSpan(i, Math.Min(block, audio.Length - i)), now);
        }

        return now;
    }

    [Fact]
    public void TheMusicClock_StandsStillThroughARest_SoTheChordsBeforeItAreNotForgotten()
    {
        var buffer = new ListeningBuffer(Rate, 15) { Continuity = TrackContinuity.Playing };
        var analyzer = new LiveAnalyzer(buffer, new FakeKeyDetector(Rate));
        long now = Feed(buffer, Music(CMajor, 12), 0);
        KeyEstimate before = analyzer.Analyze(now).Key!;
        Assert.True(before.IsSettled);

        now = Feed(buffer, Silence(20), now);
        ListeningReading rest = analyzer.Analyze(now);
        Assert.Equal(ListeningState.Quiet, rest.State);    // nothing to analyse in a rest
        Assert.Same(before, rest.Key);                     // and the key is held as it was

        now = Feed(buffer, Music(CMajor, 1), now);
        KeyEstimate after = analyzer.Analyze(now).Key!;

        // One second of music has been heard since: the old evidence aged by that one second, and one second was added,
        // counted for the 13 s of music the key window then holds (12 s before the rest, 1 s after: 13/15 of a full
        // window). The 20 s of rest did neither.
        Assert.Equal((before.EvidenceSeconds * Math.Exp(-1.0 / 15)) + (13.0 / 15), after.EvidenceSeconds, 3);
        Assert.True(after.IsSettled);
    }

    [Fact]
    public void OnContinuousMusic_TheKeyIsWhatTheWallClockWouldHaveGiven()
    {
        // 15 s of C, 15 s of A minor, 10 s of C, no silence anywhere: the music heard is the time that passed, so the
        // tracker must give what a tracker on the wall clock gives, reading by reading.
        float[] track = Concat(Music(CMajor, 15), Music(AMinor, 15), Music(CMajor, 10));
        IReadOnlyList<TimedReading> readings = AudioReplay.Run(track, new FakeKeyDetector(Rate), 15);
        var reference = new KeyTracker(new KeyTrackerOptions { FullWindowSeconds = 15 });

        TimedReading[] withKeys = [.. readings.Where(timed => timed.Reading.KeyRaw is not null)];
        Assert.NotEmpty(withKeys);
        foreach (TimedReading timed in withKeys)
        {
            KeyEstimate expected = reference.Update(timed.Reading.KeyRaw!, timed.AtSeconds, timed.Reading.WindowSeconds)!;

            Assert.Equal(expected.Key, timed.Reading.Key!.Key);
            Assert.Equal(expected.IsSettled, timed.Reading.Key.IsSettled);
            Assert.Equal(expected.EvidenceSeconds, timed.Reading.Key.EvidenceSeconds, 9);
        }
    }

    [Fact]
    public void ARestInATrackASessionIsPlaying_IsQuiet_WithTheKeyAndTempoHeld()
    {
        var buffer = new ListeningBuffer(Rate, 15) { Continuity = TrackContinuity.Playing };
        var analyzer = new LiveAnalyzer(buffer, new FakeKeyDetector(Rate));
        long now = Feed(buffer, Music(CMajor, 12), 0);
        ListeningReading playing = analyzer.Analyze(now);

        now = Feed(buffer, Silence(3), now);
        ListeningReading rest = analyzer.Analyze(now);

        Assert.Equal(ListeningState.Listening, playing.State);
        Assert.Equal(ListeningState.Quiet, rest.State);
        Assert.Same(playing.Key, rest.Key);
        Assert.False(rest.StartedNewSegment);
    }

    [Theory]
    [InlineData(TrackContinuity.None)]
    [InlineData(TrackContinuity.Paused)]
    public void ARestWithNoSessionPlayingTheTrack_IsIdle_AsBefore(TrackContinuity continuity)
    {
        var buffer = new ListeningBuffer(Rate, 15) { Continuity = continuity };
        var analyzer = new LiveAnalyzer(buffer, new FakeKeyDetector(Rate));
        long now = Feed(buffer, Music(CMajor, 12), 0);
        analyzer.Analyze(now);

        now = Feed(buffer, Silence(3), now);

        Assert.Equal(ListeningState.Idle, analyzer.Analyze(now).State);
    }

    [Fact]
    public void ASessionPlayingUnheard_IsIdleNotQuiet_BecauseThereIsNothingToHold()
    {
        // Playing, but no sound has ever come through (exclusive mode, another output): nothing was heard, so nothing
        // is held, and the panel must not look as though it were listening.
        var buffer = new ListeningBuffer(Rate, 15) { Continuity = TrackContinuity.Playing };
        var analyzer = new LiveAnalyzer(buffer, new FakeKeyDetector(Rate));
        long now = Feed(buffer, Silence(3), 0);

        ListeningReading reading = analyzer.Analyze(now);

        Assert.Equal(ListeningState.Idle, reading.State);
        Assert.Null(reading.Key);
    }

    [Fact]
    public void ANewTrackAnnouncedDuringARest_DropsTheOldKeyAtOnce_NotWhenTheNewSoundArrives()
    {
        // The stream is silent and nothing is being delivered: a player between tracks. The session announces the next.
        var buffer = new ListeningBuffer(Rate, 15) { Continuity = TrackContinuity.Playing };
        var analyzer = new LiveAnalyzer(buffer, new FakeKeyDetector(Rate));
        long now = Feed(buffer, Music(CMajor, 12), 0);
        analyzer.Analyze(now);
        Assert.Equal(ListeningState.Quiet, analyzer.Analyze(now + 3000).State);

        buffer.StartNewSegment(SegmentCause.TrackChange);
        ListeningReading afterAnnouncement = analyzer.Analyze(now + 3000);

        Assert.Equal(ListeningState.Idle, afterAnnouncement.State);   // nothing is held for the new track
        Assert.Null(afterAnnouncement.Key);
        Assert.True(afterAnnouncement.StartedNewSegment);

        // And the new track's sound then starts from nothing, not from the old key.
        now = Feed(buffer, Music(AMinor, 6), now + 3000);
        ListeningReading next = analyzer.Analyze(now);
        Assert.Equal(AMinor, next.Key!.Key);
        Assert.False(next.StartedNewSegment);
    }

    [Fact]
    public void ANewTrackAnnouncedDuringARest_OfDigitalSilence_ShowsNothingOfTheOldKeyEither()
    {
        // The stream keeps sending zeros. Right after the restart the buffer holds nothing, so it is buffering.
        var buffer = new ListeningBuffer(Rate, 15) { Continuity = TrackContinuity.Playing };
        var analyzer = new LiveAnalyzer(buffer, new FakeKeyDetector(Rate));
        long now = Feed(buffer, Music(CMajor, 12), 0);
        analyzer.Analyze(now);
        now = Feed(buffer, Silence(3), now);
        Assert.Equal(ListeningState.Quiet, analyzer.Analyze(now).State);

        buffer.StartNewSegment(SegmentCause.TrackChange);
        ListeningReading afterAnnouncement = analyzer.Analyze(now);

        Assert.Null(afterAnnouncement.Key);
        Assert.True(afterAnnouncement.StartedNewSegment);
    }

    [Fact]
    public void QuietReadings_CountAsDisplayTime_WithTheKeyHeld()
    {
        TimedReading At(double seconds, ListeningState state, MusicalKey? key) =>
            new(seconds, new ListeningReading(
                state, key is { } k ? new KeyEstimate(k, 0.8, 0.9, IsSettled: true, 20) : null, null, null, null, 15, -20,
                TimeSpan.Zero, TimeSpan.Zero, false, TimeSpan.FromSeconds(5)));

        TimedReading[] readings =
        [
            At(10, ListeningState.Listening, CMajor),
            At(15, ListeningState.Quiet, CMajor), At(20, ListeningState.Quiet, CMajor),     // a 10 s rest
            At(25, ListeningState.Listening, CMajor),
        ];

        ReplayStatistics statistics = ReplayStatistics.From(readings, 30);

        Assert.Equal(20, statistics.SettledSeconds);                  // 10-30: the rest is on display too
        Assert.Equal(20, statistics.KeyDisplaySeconds);
        Assert.Equal(0, statistics.KeyChanges);
        Assert.Equal(CMajor, statistics.MostDisplayed);

        // Idle in the same place is not: nothing is shown.
        TimedReading[] idle = [readings[0], At(15, ListeningState.Idle, CMajor), At(20, ListeningState.Idle, CMajor), readings[3]];
        Assert.Equal(10, ReplayStatistics.From(idle, 30).SettledSeconds);
    }

    [Fact]
    public void TheKeyDetector_NeedsEnoughMusic_NotEnoughTime()
    {
        // Short rests, none of them the second of silence that makes the buffer idle: 3.3 s of time, 1.5 s of music.
        // The key detector needs three seconds of music.
        var detector = new FakeKeyDetector(Rate);
        var buffer = new ListeningBuffer(Rate, 15) { Continuity = TrackContinuity.Playing };
        var analyzer = new LiveAnalyzer(buffer, detector);
        long now = Feed(buffer, Music(CMajor, 1), 0);
        now = Feed(buffer, Silence(0.9), now);
        now = Feed(buffer, Music(CMajor, 0.5), now);
        now = Feed(buffer, Silence(0.9), now);

        ListeningReading reading = analyzer.Analyze(now);

        Assert.Equal(ListeningState.Buffering, reading.State);
        Assert.Equal(0, detector.Calls);

        now = Feed(buffer, Music(CMajor, 1.5), now);     // three seconds of music in all, inside a longer window of time

        Assert.Equal(ListeningState.Listening, analyzer.Analyze(now).State);
        Assert.Equal(1, detector.Calls);
    }

    [Fact]
    public void ASlowPiece_KeepsItsKeyThroughSixSecondRests_WhenASessionSaysItIsPlaying()
    {
        // A long-rest case, in miniature: a chord, six seconds of nothing, a chord, and so on, all in C major. Nine chords
        // are 27 s of music: about what a normal song needs to settle, though it takes 75 s on the clock.
        float[] chord = Music(CMajor, 3);
        float[] piece = Concat([.. Enumerable.Range(0, 9).SelectMany(i => new[] { chord, Silence(i < 8 ? 6 : 0) })]);

        IReadOnlyList<TimedReading> alone = AudioReplay.Run(
            piece, Rate, new FakeKeyDetector(Rate), null, 15, cancellationToken: TestContext.Current.CancellationToken);
        IReadOnlyList<TimedReading> withSession = AudioReplay.Run(
            piece, Rate, new FakeKeyDetector(Rate), null, 15, continuity: TrackContinuity.Playing,
            cancellationToken: TestContext.Current.CancellationToken);

        ReplayStatistics aloneStatistics = ReplayStatistics.From(alone, piece.Length / (double)Rate);
        ReplayStatistics sessionStatistics = ReplayStatistics.From(withSession, piece.Length / (double)Rate);

        // Alone, every rest starts the analysis over, so the key never settles. With the session it settles and stays.
        Assert.Null(aloneStatistics.FirstSettledAtSeconds);
        Assert.NotNull(sessionStatistics.FirstSettledAtSeconds);
        Assert.Equal(CMajor, sessionStatistics.MostDisplayed);
        Assert.Equal(0, sessionStatistics.KeyChanges);
        Assert.DoesNotContain(withSession, timed => timed.Reading.StartedNewSegment);
    }
}

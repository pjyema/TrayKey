// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

public class TrackHistoryTests
{
    private static readonly NowPlaying First = new("Song One", "Artist A", "Spotify");
    private static readonly NowPlaying Second = new("Song Two", "Artist B", "Spotify");
    private static readonly NowPlaying Third = new("Song Three", "Artist C", "Spotify");

    private static KeyEstimate Key(string name, bool settled = true) =>
        new(KeyNotation.Parse(name), 0.85, 0.9, settled, EvidenceSeconds: settled ? 15 : 3);

    private static TempoEstimate Tempo(double bpm, bool settled = true) => new(bpm, 0.9, settled, EvidenceSeconds: settled ? 15 : 3);

    /// <summary>Time that moves only when told to, in milliseconds.</summary>
    private sealed class SteppedClock : TimeProvider
    {
        private long ticks;

        public override long TimestampFrequency => 1000;

        public override long GetTimestamp() => ticks;

        public void Advance(double seconds) => ticks += (long)(seconds * 1000);
    }

    /// <summary>
    /// A reading whose window holds <paramref name="windowSeconds"/> of audio. It heard something (Listening)
    /// unless it has neither a key nor a tempo.
    /// </summary>
    private static ListeningReading Reading(KeyEstimate? key = null, TempoEstimate? tempo = null, double windowSeconds = 6,
        ListeningState? state = null) =>
        new(state ?? (key is null && tempo is null ? ListeningState.Buffering : ListeningState.Listening), key, KeyRaw: null, tempo, TempoRaw: null,
            windowSeconds, LevelDb: -20, TimeSpan.Zero, TimeSpan.Zero, StartedNewSegment: false, TimeSpan.FromSeconds(2.5));

    private readonly SteppedClock clock = new();

    private TrackHistory NewHistory(int capacity = 20) => new(capacity, clock);

    /// <summary>A track is announced, and a few seconds of it are heard: room for a window of six seconds.</summary>
    private void Play(TrackHistory history, NowPlaying? track)
    {
        history.TrackChanged(track);
        clock.Advance(8);
    }

    [Fact]
    public void ANewTrack_IsNowPlaying_WithNothingKnownAboutItYet()
    {
        var history = NewHistory();

        Assert.True(history.TrackChanged(First));

        Assert.Equal(First, history.Current?.Track);
        Assert.Null(history.Current?.Key);
        Assert.Empty(history.Recent);
    }

    [Fact]
    public void Readings_FillInTheCurrentTracksKeyAndTempo()
    {
        var history = NewHistory();
        Play(history, First);

        Assert.True(history.Observe(Reading(Key("A minor"), Tempo(128))));

        Assert.Equal(KeyNotation.Parse("A minor"), history.Current!.Key!.Key);
        Assert.Equal(128, history.Current.Tempo!.Bpm);
    }

    [Fact]
    public void AReadingComputedForTheOldTrack_ButDeliveredAfterTheChange_IsNotGivenToTheNewOne()
    {
        var history = NewHistory();
        Play(history, First);
        history.Observe(Reading(Key("A minor"), Tempo(128)));

        history.TrackChanged(Second);
        bool changed = history.Observe(Reading(Key("A minor"), Tempo(128), windowSeconds: 15));   // the old track's, arriving late

        Assert.False(changed);
        Assert.Null(history.Current!.Key);
    }

    [Fact]
    public void OnceEnoughOfTheNewTrackHasPlayed_ItsReadingsCount()
    {
        var history = NewHistory();
        Play(history, First);
        history.Observe(Reading(Key("A minor"), Tempo(128)));

        Play(history, Second);
        history.Observe(Reading(Key("C major"), Tempo(100)));

        Assert.Equal(KeyNotation.Parse("C major"), history.Current!.Key!.Key);
    }

    [Fact]
    public void AFinishedTrack_MovesToRecent_WithItsKeyAndTempo_NewestFirst()
    {
        var history = NewHistory();
        Play(history, First);
        history.Observe(Reading(Key("A minor"), Tempo(128)));
        Play(history, Second);
        history.Observe(Reading(Key("C major"), Tempo(100)));
        Play(history, Third);

        Assert.Equal([Second, First], history.Recent.Select(e => e.Track));
        Assert.Equal(KeyNotation.Parse("C major"), history.Recent[0].Key!.Key);
        Assert.Equal(128, history.Recent[1].Tempo!.Bpm);
    }

    [Fact]
    public void ATrackSkippedBeforeAnythingWasHeard_LeavesNoTrace()
    {
        var history = NewHistory();
        Play(history, First);
        Play(history, Second);
        Play(history, Third);

        Assert.Empty(history.Recent);
    }

    [Fact]
    public void RecentKeepsOnlyTheLastTwenty()
    {
        var history = NewHistory();

        for (int i = 0; i < 25; i++)
        {
            Play(history, new NowPlaying($"Song {i}", "Artist", "Spotify"));
            history.Observe(Reading(Key("A minor"), Tempo(120)));
        }

        Assert.Equal(20, history.Recent.Count);
        Assert.Equal("Song 23", history.Recent[0].Track.Title);
        Assert.Equal("Song 4", history.Recent[^1].Track.Title);
    }

    [Fact]
    public void AKeyThatIsSettled_IsNotReplacedByAProvisionalOne_AndByAnotherSettledOne_OnlyOnceItHasBeenOnDisplayLonger()
    {
        var history = NewHistory();
        Play(history, First);
        history.Observe(Reading(Key("A minor"), Tempo(128)));

        clock.Advance(5);
        history.Observe(Reading(Key("C major", settled: false), Tempo(64, settled: false)));
        Assert.Equal(KeyNotation.Parse("A minor"), history.Current!.Key!.Key);
        Assert.Equal(128, history.Current.Tempo!.Bpm);

        clock.Advance(5);
        history.Observe(Reading(Key("D minor"), Tempo(130)));
        Assert.Equal(KeyNotation.Parse("A minor"), history.Current.Key!.Key);       // five seconds of A against none yet of D

        clock.Advance(10);
        history.Observe(Reading(Key("D minor"), Tempo(130)));
        Assert.Equal(KeyNotation.Parse("D minor"), history.Current.Key!.Key);       // ten against five
        Assert.Equal(130, history.Current.Tempo!.Bpm);
    }

    [Fact]
    public void ASongWithAnOutroInAnotherKey_IsFiledInTheKeyItWasInLongest_AndAtTheTempoItKept()
    {
        var history = NewHistory();
        Play(history, First);
        for (int reading = 0; reading < 18; reading++)         // 90 s of G major at 76 BPM
        {
            history.Observe(Reading(Key("G major"), Tempo(76), windowSeconds: 6));
            clock.Advance(5);
        }

        for (int reading = 0; reading < 4; reading++)          // and a 20 s outro the detector reads as C major, at twice the tempo
        {
            history.Observe(Reading(Key("C major"), Tempo(152), windowSeconds: 6));
            clock.Advance(5);
        }

        Assert.Equal(KeyNotation.Parse("G major"), history.Current!.Key!.Key);
        Play(history, Second);

        Assert.Equal(KeyNotation.Parse("G major"), history.Recent[0].Key!.Key);
        Assert.Equal(76, history.Recent[0].Tempo!.Bpm);
    }

    [Fact]
    public void ASongThatMovesToANewKeyForMostOfItsLength_IsFiledInTheNewKey()
    {
        var history = NewHistory();
        Play(history, First);
        for (int reading = 0; reading < 4; reading++)
        {
            history.Observe(Reading(Key("A minor"), Tempo(120), windowSeconds: 6));
            clock.Advance(5);
        }

        for (int reading = 0; reading < 12; reading++)
        {
            history.Observe(Reading(Key("C minor"), Tempo(120), windowSeconds: 6));
            clock.Advance(5);
        }

        Play(history, Second);

        Assert.Equal(KeyNotation.Parse("C minor"), history.Recent[0].Key!.Key);
    }

    [Fact]
    public void ALongGapBetweenReadings_CountsAsTenSeconds_NotAsMusicHeard()
    {
        var history = NewHistory();
        Play(history, First);
        history.Observe(Reading(Key("A minor"), null, windowSeconds: 6));
        clock.Advance(100);                                        // the laptop slept, or the loop stalled
        for (int reading = 0; reading < 3; reading++)
        {
            history.Observe(Reading(Key("D minor"), null, windowSeconds: 6));
            clock.Advance(5);
        }

        history.TrackChanged(Second);

        Assert.Equal(KeyNotation.Parse("D minor"), history.Recent[0].Key!.Key);      // 15 s of D against 10 of A, not 100
    }

    [Fact]
    public void ARestInTheTrack_KeepsTheKeyItShowsOnDisplay()
    {
        var history = NewHistory();
        Play(history, First);
        history.Observe(Reading(Key("A minor"), Tempo(128), windowSeconds: 6));
        clock.Advance(5);
        history.Observe(Reading(Key("D minor"), Tempo(128), windowSeconds: 6));
        clock.Advance(5);

        for (int rest = 0; rest < 3; rest++)
        {
            history.Observe(Reading(Key("A minor"), Tempo(128), windowSeconds: 6, state: ListeningState.Quiet));
            clock.Advance(5);
        }

        history.TrackChanged(Second);

        Assert.Equal(KeyNotation.Parse("A minor"), history.Recent[0].Key!.Key);      // 5 + 15 s of A against 5 of D
    }

    [Fact]
    public void AProvisionalKey_IsKept_UntilASettledOneComes()
    {
        var history = NewHistory();
        Play(history, First);

        history.Observe(Reading(Key("A minor", settled: false), null));
        history.Observe(Reading(Key("E minor", settled: false), null));

        Assert.Equal(KeyNotation.Parse("E minor"), history.Current!.Key!.Key);
        Assert.False(history.Current.Key.IsSettled);
    }

    [Fact]
    public void WhenNoSessionIsAnnouncingATrack_TheCurrentOneIsFiled_AndNothingIsCurrent()
    {
        var history = NewHistory();
        Play(history, First);
        history.Observe(Reading(Key("A minor"), Tempo(128)));

        Assert.True(history.TrackChanged(null));

        Assert.Null(history.Current);
        Assert.Equal(First, Assert.Single(history.Recent).Track);
        Assert.False(history.Observe(Reading(Key("A minor"), Tempo(128))));   // nothing to attach it to
    }

    [Fact]
    public void TheSameTrackAgain_IsNotAChange()
    {
        var history = NewHistory();
        Play(history, First);
        history.Observe(Reading(Key("A minor"), Tempo(128)));

        Assert.False(history.TrackChanged(First));

        Assert.Equal(KeyNotation.Parse("A minor"), history.Current!.Key!.Key);
        Assert.Empty(history.Recent);
    }

    [Fact]
    public void AnAudioOnlyResetOfTheSameTrack_KeepsTheTrack_AndItsNewReadingsCount()
    {
        // A gap or silence inside one track restarts the analysis but not the track.
        var history = NewHistory();
        Play(history, First);
        history.Observe(Reading(Key("A minor"), Tempo(128)));

        history.Observe(Reading(windowSeconds: 1));                          // starting over: nothing heard yet
        history.Observe(Reading(Key("A minor"), Tempo(129), windowSeconds: 4));

        Assert.Equal(First, history.Current!.Track);
        Assert.Equal(129, history.Current.Tempo!.Bpm);
    }

    [Fact]
    public void AWindowCanHoldNoMoreAudioThanHasPlayedSinceTheChange()
    {
        var history = NewHistory();
        history.TrackChanged(First);
        clock.Advance(3);

        Assert.False(history.Observe(Reading(Key("A minor"), Tempo(128), windowSeconds: 5)));   // more than 3 s + slack: older audio
        Assert.True(history.Observe(Reading(Key("A minor"), Tempo(128), windowSeconds: 3)));
    }

    [Fact]
    public void AnIdleReadingAfterASkip_RepeatsTheOldTracksResult_AndIsNotTheNewTracks()
    {
        var history = NewHistory();
        Play(history, First);
        history.Observe(Reading(Key("A minor"), Tempo(128)));
        Play(history, Second);

        bool changed = history.Observe(Reading(Key("A minor"), Tempo(128), windowSeconds: 0, state: ListeningState.Idle));

        Assert.False(changed);
        Assert.Null(history.Current!.Key);
    }

    [Fact]
    public void ACapacityBelowOne_IsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TrackHistory(0, clock));
    }
}

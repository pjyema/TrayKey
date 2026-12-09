// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

public class TrackChangeDetectorTests
{
    private static readonly NowPlaying Song = new("Track 29", "An Artist", "Spotify.exe");
    private static readonly NowPlaying Other = new("Track 30", "Another Artist", "Spotify.exe");

    private static MediaSessionState Playing(NowPlaying track) => new(track, IsPlaying: true);

    private static MediaSessionState Paused(NowPlaying track) => new(track, IsPlaying: false);

    [Fact]
    public void ThePlayingTrackChanging_StartsANewTrack()
    {
        var detector = new TrackChangeDetector();

        Assert.True(detector.Observe(Playing(Song)));
        Assert.True(detector.Observe(Playing(Other)));
        Assert.Equal(Other, detector.Track);
    }

    [Fact]
    public void UnchangedMetadata_IsNotANewTrack_SoASeekOrARepeatedAnnouncementDoesNotReset()
    {
        var detector = new TrackChangeDetector();
        detector.Observe(Playing(Song));

        Assert.False(detector.Observe(Playing(Song)));
        Assert.False(detector.Observe(Playing(Song with { })));
    }

    [Fact]
    public void APauseAndResumeOfTheSameTrack_IsNotANewTrack_AndIsKnownToBeAPause()
    {
        var detector = new TrackChangeDetector();
        detector.Observe(Playing(Song));

        Assert.False(detector.Observe(Paused(Song)));
        Assert.Equal(TrackContinuity.Paused, detector.Continuity);

        Assert.False(detector.Observe(Playing(Song)));
        Assert.Equal(TrackContinuity.Playing, detector.Continuity);
    }

    [Fact]
    public void WhileASessionPlaysATrack_ASilenceIsARestInIt_AndANewTrackWillBeAnnounced()
    {
        var detector = new TrackChangeDetector();
        Assert.Equal(TrackContinuity.None, detector.Continuity);

        detector.Observe(Playing(Song));

        Assert.Equal(TrackContinuity.Playing, detector.Continuity);

        // The next track is what the session says; it is playing that one at once.
        Assert.True(detector.Observe(Playing(Other)));
        Assert.Equal(TrackContinuity.Playing, detector.Continuity);
    }

    [Fact]
    public void AnotherTrackStartedAfterAPause_IsANewTrack()
    {
        var detector = new TrackChangeDetector();
        detector.Observe(Playing(Song));
        detector.Observe(Paused(Song));

        Assert.True(detector.Observe(Playing(Other)));
    }

    [Fact]
    public void MetadataThatChangesWhilePaused_CountsOnlyOncePlaybackStarts()
    {
        var detector = new TrackChangeDetector();
        detector.Observe(Playing(Song));

        Assert.False(detector.Observe(Paused(Other)));
        Assert.Equal(TrackContinuity.None, detector.Continuity);   // the paused track is not the one last played
        Assert.True(detector.Observe(Playing(Other)));
    }

    [Fact]
    public void TheSameTitleInAnotherPlayer_IsAnotherTrack()
    {
        var detector = new TrackChangeDetector();
        detector.Observe(Playing(Song));

        Assert.True(detector.Observe(Playing(Song with { SourceApp = "chrome.exe" })));
    }

    [Fact]
    public void NoSession_ForgetsTheTrack_AndSaysNothing()
    {
        var detector = new TrackChangeDetector();
        detector.Observe(Playing(Song));

        Assert.False(detector.Observe(null));
        Assert.Null(detector.Track);
        Assert.Equal(TrackContinuity.None, detector.Continuity);
    }

    [Fact]
    public void ASessionWithNoTitle_TellsUsNothing()
    {
        var detector = new TrackChangeDetector();

        Assert.False(detector.Observe(Playing(new NowPlaying("  ", "", "chrome.exe"))));
        Assert.Null(detector.Track);
    }
}

public class TrackFollowerTests
{
    private const int Rate = 1000;
    private static readonly NowPlaying Song = new("Track 29", "An Artist", "Spotify.exe");
    private static readonly NowPlaying Other = new("Track 30", "Another Artist", "Spotify.exe");

    /// <summary>Plays <paramref name="seconds"/> of sound into the buffer in 100 ms blocks, as capture would.</summary>
    private static long Play(ListeningBuffer buffer, double seconds, long startMilliseconds)
    {
        float[] block = new FakeKeyDetector(Rate).Encode(KeyNotation.Parse("C major"), 0.1);
        long now = startMilliseconds;
        for (int i = 0; i < (int)(seconds * 10); i++)
        {
            now += 100;
            buffer.Append(block, now);
        }

        return now;
    }

    [Fact]
    public void ANewTrack_StartsANewSegment_EvenWithNoGapInTheAudio()
    {
        var source = new FakeMediaSessionSource();
        var buffer = new ListeningBuffer(Rate, 15);
        using var follower = new TrackFollower(source, buffer);
        source.Report(new MediaSessionState(Song, IsPlaying: true));
        long now = Play(buffer, 5, 0);
        long segment = buffer.Segment;

        Play(buffer, 5, now);   // the next song follows with no silence and no gap at all
        Assert.Equal(segment, buffer.Segment);   // the audio alone cannot tell

        source.Report(new MediaSessionState(Other, IsPlaying: true));

        Assert.Equal(segment + 1, buffer.Segment);
        Assert.Equal(0, buffer.BufferedSeconds);
    }

    [Fact]
    public void APauseOnTheSameTrack_KeepsTheSegment_WhereWithoutASessionItWouldEndIt()
    {
        var source = new FakeMediaSessionSource();
        var buffer = new ListeningBuffer(Rate, 15);
        using var follower = new TrackFollower(source, buffer);
        source.Report(new MediaSessionState(Song, IsPlaying: true));
        long now = Play(buffer, 5, 0);
        long segment = buffer.Segment;

        source.Report(new MediaSessionState(Song, IsPlaying: false));
        Play(buffer, 1, now + 25_000);   // sound returns 25 s later

        Assert.Equal(segment, buffer.Segment);
        Assert.Equal(6, buffer.BufferedSeconds, 1);
    }

    [Fact]
    public void WithoutASession_APauseStillEndsTheSegment()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        long now = Play(buffer, 5, 0);
        long segment = buffer.Segment;

        Play(buffer, 1, now + 25_000);

        Assert.Equal(segment + 1, buffer.Segment);
    }

    [Fact]
    public void WhileASessionPlaysTheTrack_ASilenceInsideItIsNotTheEndOfIt()
    {
        var source = new FakeMediaSessionSource();
        var buffer = new ListeningBuffer(Rate, 15);
        using var follower = new TrackFollower(source, buffer);
        source.Report(new MediaSessionState(Song, IsPlaying: true));
        long now = Play(buffer, 3, 0);
        long segment = buffer.Segment;

        // A slow piece: a chord, six seconds of nothing at all, the next chord. The stream stays open and sends zeros.
        float[] silence = new float[Rate / 10];
        for (int i = 0; i < 60; i++)
        {
            buffer.Append(silence, now += 100);
        }

        Play(buffer, 3, now);

        Assert.Equal(TrackContinuity.Playing, buffer.Continuity);
        Assert.Equal(segment, buffer.Segment);
        Assert.Equal(12, buffer.BufferedSeconds, 1);   // nothing was thrown away
    }

    [Fact]
    public void WithoutASession_TheSameSilenceStillStartsANewSegment()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        long now = Play(buffer, 3, 0);
        long segment = buffer.Segment;

        float[] silence = new float[Rate / 10];
        for (int i = 0; i < 60; i++)
        {
            buffer.Append(silence, now += 100);
        }

        Play(buffer, 3, now);

        Assert.Equal(TrackContinuity.None, buffer.Continuity);
        Assert.Equal(segment + 1, buffer.Segment);
        Assert.Equal(3, buffer.BufferedSeconds, 1);
    }

    [Fact]
    public void ANewTrackAnnouncedWhilePlaying_StillStartsANewSegment_SoTheSessionDecidesWhereATrackEnds()
    {
        var source = new FakeMediaSessionSource();
        var buffer = new ListeningBuffer(Rate, 15);
        using var follower = new TrackFollower(source, buffer);
        source.Report(new MediaSessionState(Song, IsPlaying: true));
        Play(buffer, 5, 0);
        long segment = buffer.Segment;

        source.Report(new MediaSessionState(Other, IsPlaying: true));

        Assert.Equal(segment + 1, buffer.Segment);
        Assert.Equal(TrackContinuity.Playing, buffer.Continuity);
    }

    [Fact]
    public void TrackChanged_IsRaisedForEachNewTrackAndForNone_ButNotForAPause()
    {
        var source = new FakeMediaSessionSource();
        using var follower = new TrackFollower(source, new ListeningBuffer(Rate, 15));
        var seen = new List<NowPlaying?>();
        follower.TrackChanged += (_, track) => seen.Add(track);

        source.Report(new MediaSessionState(Song, IsPlaying: true));
        source.Report(new MediaSessionState(Song, IsPlaying: false));
        source.Report(new MediaSessionState(Other, IsPlaying: true));
        source.Report(null);

        Assert.Equal([Song, Other, null], seen);
        Assert.Null(follower.Track);
    }

    [Fact]
    public void ADisposedFollower_StopsListening()
    {
        var source = new FakeMediaSessionSource();
        var buffer = new ListeningBuffer(Rate, 15);
        var follower = new TrackFollower(source, buffer);
        source.Report(new MediaSessionState(Song, IsPlaying: true));
        source.Report(new MediaSessionState(Song, IsPlaying: false));
        Assert.Equal(TrackContinuity.Paused, buffer.Continuity);

        follower.Dispose();
        long segment = buffer.Segment;
        source.Report(new MediaSessionState(Other, IsPlaying: true));

        Assert.Equal(segment, buffer.Segment);
        Assert.Equal(TrackContinuity.None, buffer.Continuity);   // the silence and gap rules are back
    }
}

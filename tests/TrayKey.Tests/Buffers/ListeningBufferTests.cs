// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

public class ListeningBufferTests
{
    private const int Rate = 1000;

    private static float[] Tone(double seconds, float level = 0.5f) =>
        [.. Enumerable.Repeat(level, (int)(seconds * Rate))];

    private static float[] Silence(double seconds) => new float[(int)(seconds * Rate)];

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
    public void IsIdle_UntilAnythingArrives()
    {
        var buffer = new ListeningBuffer(Rate, 15);

        Assert.True(buffer.IsIdle(0));
    }

    [Fact]
    public void IsIdle_FalseWhileMusicArrivesAndTrueOnceItStops()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        long now = Feed(buffer, Tone(2), 0);

        Assert.False(buffer.IsIdle(now + 500));

        // Loopback simply stops delivering when playback pauses; time passing is the only signal.
        Assert.True(buffer.IsIdle(now + 1500));
    }

    [Fact]
    public void Append_StartsANewSegmentAfterADeliveryGap()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        long now = Feed(buffer, Tone(5), 0);
        long before = buffer.Segment;

        Feed(buffer, Tone(1), now + 3000);   // resumed three seconds later: a pause or a seek

        Assert.Equal(before + 1, buffer.Segment);
        Assert.Equal(1.0, buffer.BufferedSeconds, 2);   // the old song's audio is gone
    }

    [Fact]
    public void Append_TreatsAShortSilenceAsPartOfTheSong()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        long now = Feed(buffer, Tone(3), 0);
        now = Feed(buffer, Silence(0.5), now);
        Feed(buffer, Tone(3), now);

        Assert.Equal(0, buffer.Segment);
        Assert.Equal(6.5, buffer.BufferedSeconds, 2);
    }

    [Fact]
    public void Append_StartsANewSegmentWhenSoundFollowsALongSilence()
    {
        // A player that keeps its stream open between tracks sends silence instead of nothing.
        var buffer = new ListeningBuffer(Rate, 15);
        long now = Feed(buffer, Tone(3), 0);
        now = Feed(buffer, Silence(2), now);

        Assert.True(buffer.IsIdle(now));
        Assert.Equal(0, buffer.Segment);

        Feed(buffer, Tone(1), now);

        Assert.False(buffer.IsIdle(now + 1000));
        Assert.Equal(1, buffer.Segment);
        Assert.Equal(1.0, buffer.BufferedSeconds, 2);
    }

    [Theory]
    [InlineData(TrackContinuity.Paused)]
    [InlineData(TrackContinuity.Playing)]
    public void Continuity_MakesADeliveryGapOrALongSilenceNoBoundary(TrackContinuity continuity)
    {
        var buffer = new ListeningBuffer(Rate, 15) { Continuity = continuity };
        long now = Feed(buffer, Tone(3), 0);
        now = Feed(buffer, Silence(6), now);          // a silence the stream carried
        now = Feed(buffer, Tone(3), now);
        Feed(buffer, Tone(1), now + 8000);            // a delivery gap: nothing arrived for eight seconds

        Assert.Equal(0, buffer.Segment);
        Assert.Equal(13, buffer.BufferedSeconds, 2);
    }

    [Fact]
    public void Continuity_DefaultsToNone_SoTheAudioAloneMarksBoundaries()
    {
        Assert.Equal(TrackContinuity.None, new ListeningBuffer(Rate, 15).Continuity);
    }

    [Fact]
    public void Continuity_DoesNotStopAnExplicitRestart()
    {
        var buffer = new ListeningBuffer(Rate, 15) { Continuity = TrackContinuity.Playing };
        Feed(buffer, Tone(3), 0);

        buffer.StartNewSegment(SegmentCause.TrackChange);

        Assert.Equal(1, buffer.Segment);
        Assert.Equal(0, buffer.BufferedSeconds);
    }

    [Fact]
    public void CopyRecentMusic_GivesTheNewestMusic_OldestFirst_WithNoSilence_AndTheSegment()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        long now = Feed(buffer, Tone(1, 0.2f), 0);
        now = Feed(buffer, Silence(0.5), now);              // a rest inside the track: not music
        Feed(buffer, Tone(1, 0.4f), now);
        var destination = new float[3000];

        int count = buffer.CopyRecentMusic(destination, out long segment);

        Assert.Equal(2000, count);                           // the two seconds of sound, joined; the rest of the span is untouched
        Assert.All(destination[..1000], sample => Assert.Equal(0.2f, sample));
        Assert.All(destination[1000..2000], sample => Assert.Equal(0.4f, sample));
        Assert.Equal(0f, destination[2000]);
        Assert.Equal(buffer.Segment, segment);
    }

    [Fact]
    public void CopyRecentMusic_WithASmallerSpan_GivesTheNewestOfIt()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        long now = Feed(buffer, Tone(1, 0.2f), 0);
        Feed(buffer, Tone(1, 0.4f), now);
        var destination = new float[500];

        Assert.Equal(500, buffer.CopyRecentMusic(destination, out _));
        Assert.All(destination, sample => Assert.Equal(0.4f, sample));
    }

    [Fact]
    public void CopyRecentMusic_DoesNotAnswerARestart_WhereReadMostRecentDoes()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        Feed(buffer, Tone(3), 0);
        buffer.StartNewSegment(SegmentCause.TrackChange);

        buffer.CopyRecentMusic(new float[100], out _);
        Assert.True(buffer.WaitForRestartAsync(TestContext.Current.CancellationToken).IsCompleted);

        buffer.ReadMostRecent(new float[Rate * 15], new float[Rate * 15]);
        Assert.False(buffer.WaitForRestartAsync(TestContext.Current.CancellationToken).IsCompleted);
    }

    [Fact]
    public void CopyRecentMusic_AfterANewSegment_HasNoMusicYet_AndTheNewSegment()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        Feed(buffer, Tone(3), 0);
        buffer.StartNewSegment();

        Assert.Equal(0, buffer.CopyRecentMusic(new float[1000], out long segment));
        Assert.Equal(1, segment);
    }

    [Fact]
    public void Append_EmptyBlocksKeepTheStreamAlive()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        long now = Feed(buffer, Tone(1), 0);

        for (int i = 0; i < 300; i++)
        {
            buffer.Append([], now += 10);
        }

        Assert.False(buffer.IsIdle(now));
        Assert.Equal(0, buffer.Segment);
    }

    [Fact]
    public void ReadMostRecent_ReportsTheSegmentTheSamplesBelongTo()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        long now = Feed(buffer, Tone(2), 0);
        buffer.StartNewSegment();
        Feed(buffer, Tone(1, 0.25f), now);

        var destination = new float[buffer.Capacity];
        WindowRead read = buffer.ReadMostRecent(destination, new float[buffer.Capacity]);

        Assert.Equal(1, read.Segment);
        Assert.Equal(Rate, read.Count);
        Assert.All(destination[..read.Count], sample => Assert.Equal(0.25f, sample));
    }

    [Fact]
    public void ReadMostRecent_CountsTheMusicHeard_NotTheSilenceOrTheTimeThatPassed()
    {
        var buffer = new ListeningBuffer(Rate, 15) { Continuity = TrackContinuity.Playing };
        long now = Feed(buffer, Tone(3), 0);
        now = Feed(buffer, Silence(6), now);
        var destination = new float[buffer.Capacity];

        Assert.Equal(3 * Rate, buffer.ReadMostRecent(destination, new float[buffer.Capacity]).AudibleSamples);

        now = Feed(buffer, Tone(2), now);
        buffer.StartNewSegment();      // the clock is the buffer's own: a new segment does not rewind it
        Feed(buffer, Tone(1), now);

        WindowRead read = buffer.ReadMostRecent(destination, new float[buffer.Capacity]);
        Assert.Equal(6 * Rate, read.AudibleSamples);
        Assert.Equal(1 * Rate, read.Count);
    }

    [Fact]
    public void TheMusicWindow_OnContinuousAudio_IsTheSameAsTheWindowOfTime()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        Feed(buffer, Tone(5, 0.3f), 0);
        var window = new float[buffer.Capacity];
        var music = new float[buffer.Capacity];

        WindowRead read = buffer.ReadMostRecent(window, music);

        Assert.Equal(5 * Rate, read.Count);
        Assert.Equal(read.Count, read.MusicCount);
        Assert.Equal(window[..read.Count], music[..read.MusicCount]);
    }

    [Fact]
    public void TheMusicWindow_JoinsTheChordsAndLeavesTheRestsOut()
    {
        var buffer = new ListeningBuffer(Rate, 15) { Continuity = TrackContinuity.Playing };
        long now = Feed(buffer, Tone(3, 0.3f), 0);
        now = Feed(buffer, Silence(6), now);
        Feed(buffer, Tone(3, 0.4f), now);
        var window = new float[buffer.Capacity];
        var music = new float[buffer.Capacity];

        WindowRead read = buffer.ReadMostRecent(window, music);

        Assert.Equal(12 * Rate, read.Count);                 // the window of time holds the rest too
        Assert.Equal(6 * Rate, read.MusicCount);             // the window of music holds both chords, joined
        Assert.All(music[..(3 * Rate)], sample => Assert.Equal(0.3f, sample));
        Assert.All(music[(3 * Rate)..read.MusicCount], sample => Assert.Equal(0.4f, sample));
    }

    [Fact]
    public void TheMusicWindow_ReachesBackOverMoreChordsThanTheWindowOfTimeCan()
    {
        var buffer = new ListeningBuffer(Rate, 15) { Continuity = TrackContinuity.Playing };
        long now = 0;
        for (int chord = 0; chord < 4; chord++)              // 4 x (3 s of sound, 6 s of rest) = 36 s
        {
            now = Feed(buffer, Tone(3, 0.1f * (chord + 1)), now);
            now = Feed(buffer, Silence(6), now);
        }

        var music = new float[buffer.Capacity];
        WindowRead read = buffer.ReadMostRecent(new float[buffer.Capacity], music);

        Assert.Equal(12 * Rate, read.MusicCount);            // all of it is music: the last four chords fit in 15 s
        Assert.DoesNotContain(0f, music[..read.MusicCount]);
    }

    [Fact]
    public void TheMusicWindow_IsEmptiedAtEveryRestart()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        long now = Feed(buffer, Tone(4), 0);
        buffer.StartNewSegment();
        Feed(buffer, Tone(1, 0.25f), now);
        var music = new float[buffer.Capacity];

        WindowRead read = buffer.ReadMostRecent(new float[buffer.Capacity], music);

        Assert.Equal(1 * Rate, read.MusicCount);
        Assert.All(music[..read.MusicCount], sample => Assert.Equal(0.25f, sample));
    }

    [Fact]
    public void Capacity_CoversTheRequestedHistory()
    {
        var buffer = new ListeningBuffer(22050, 15);

        Assert.Equal(22050 * 15, buffer.Capacity);
    }
}

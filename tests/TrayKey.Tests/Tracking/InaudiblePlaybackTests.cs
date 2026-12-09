// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

public sealed class InaudiblePlaybackWatchTests : IDisposable
{
    private const int Rate = 22050;
    private static readonly NowPlaying Song = new("Track 29", "An Artist", "Spotify.exe");
    private static readonly NowPlaying Other = new("Track 30", "Another Artist", "Spotify.exe");

    private readonly ListeningBuffer buffer = new(Rate, 15);
    private readonly FakeMediaSessionSource source = new();
    private readonly ManualTimeProvider timers = new();
    private readonly List<NowPlaying?> reports = [];
    private long now = 10_000;

    public void Dispose()
    {
        timers.Dispose();
        source.Dispose();
    }

    private InaudiblePlaybackWatch Watch()
    {
        var watch = new InaudiblePlaybackWatch(source, buffer, () => now, timers);
        watch.Changed += (_, unheard) =>
        {
            lock (reports)
            {
                reports.Add(unheard);
            }
        };
        return watch;
    }

    private static MediaSessionState Playing(NowPlaying track) => new(track, IsPlaying: true);

    private void Sound(long at)
    {
        now = at;
        buffer.Append(ToneFixtures.Sine(440, Rate, 0.1), at);
    }

    private void Silence(long at)
    {
        now = at;
        buffer.Append(new float[Rate / 10], at);
    }

    private NowPlaying?[] Reports()
    {
        lock (reports)
        {
            return [.. reports];
        }
    }

    /// <summary>Waits for work the watch hands to the thread pool, or fails the test after a few seconds.</summary>
    private static async Task Eventually(Func<bool> condition)
    {
        for (int i = 0; i < 500 && !condition(); i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(condition(), "The watch did not get there.");
    }

    [Fact]
    public void APlayerThatIsNeverHeard_IsReportedOnceTheGraceIsOver()
    {
        using InaudiblePlaybackWatch watch = Watch();

        source.Report(Playing(Song));
        Assert.Null(watch.Unheard);
        Assert.Equal([InaudiblePlaybackWatch.DefaultGrace], timers.Delays);

        timers.FireAll();

        Assert.Equal(Song, watch.Unheard);
        Assert.Equal([Song], Reports());
    }

    [Fact]
    public async Task SilenceDoesNotCountAsBeingHeard()
    {
        using InaudiblePlaybackWatch watch = Watch();
        source.Report(Playing(Song));

        // A player holding the device open with zeros, which is what protected audio sends to loopback.
        Silence(now + 100);
        Silence(now + 2_000);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        timers.FireAll();

        Assert.Equal(Song, watch.Unheard);
    }

    [Fact]
    public async Task SoundWithinTheGrace_EndsTheLook_AndNothingIsReported()
    {
        using InaudiblePlaybackWatch watch = Watch();
        source.Report(Playing(Song));

        Sound(now + 1_500);
        await Eventually(() => timers.Waiting == 0);
        timers.FireAll();

        Assert.Null(watch.Unheard);
        Assert.Empty(Reports());
    }

    [Fact]
    public async Task SoundHeardBeforeThePlayerStarted_DoesNotCount()
    {
        Sound(now);
        using InaudiblePlaybackWatch watch = Watch();

        source.Report(Playing(Song) with { });
        now += 500;
        await Task.Delay(50, TestContext.Current.CancellationToken);
        timers.FireAll();

        // What played before is not this player's sound: the look needs sound after it said it plays.
        Assert.Equal(Song, watch.Unheard);
    }

    [Fact]
    public async Task AReport_IsClearedByTheFirstSound()
    {
        using InaudiblePlaybackWatch watch = Watch();
        source.Report(Playing(Song));
        timers.FireAll();
        Assert.Equal(Song, watch.Unheard);

        Sound(now + 20_000);
        await Eventually(() => watch.Unheard is null);

        Assert.Equal([Song, null], Reports());
    }

    [Fact]
    public void APause_ClearsTheReport_AndEndsTheLook()
    {
        using InaudiblePlaybackWatch watch = Watch();
        source.Report(Playing(Song));
        timers.FireAll();

        source.Report(new MediaSessionState(Song, IsPlaying: false));

        Assert.Null(watch.Unheard);
        Assert.Equal([Song, null], Reports());
    }

    [Fact]
    public void NoSession_ClearsTheReport()
    {
        using InaudiblePlaybackWatch watch = Watch();
        source.Report(Playing(Song));
        timers.FireAll();

        source.Report(null);

        Assert.Null(watch.Unheard);
    }

    [Fact]
    public void APauseBeforeTheGraceIsOver_MeansNothingIsReported()
    {
        using InaudiblePlaybackWatch watch = Watch();
        source.Report(Playing(Song));
        source.Report(new MediaSessionState(Song, IsPlaying: false));

        timers.FireAll();

        Assert.Null(watch.Unheard);
        Assert.Empty(Reports());
    }

    [Fact]
    public void TheSameTrackAnnouncedAgain_DoesNotStartAnotherLook()
    {
        using InaudiblePlaybackWatch watch = Watch();

        source.Report(Playing(Song));
        source.Report(Playing(Song with { }));

        Assert.Single(timers.Delays);
    }

    [Fact]
    public async Task AnotherTrack_AfterTheLastWasHeard_IsLookedAtAgain()
    {
        using InaudiblePlaybackWatch watch = Watch();
        source.Report(Playing(Song));
        Sound(now + 1_000);
        await Eventually(() => timers.Waiting == 0);

        source.Report(Playing(Other));
        timers.FireAll();

        Assert.Equal(Other, watch.Unheard);
    }

    [Fact]
    public void AnotherTrack_WhileUnheard_KeepsTheReport_AndNamesTheNewTrack()
    {
        using InaudiblePlaybackWatch watch = Watch();
        source.Report(Playing(Song));
        timers.FireAll();

        source.Report(Playing(Other));

        Assert.Equal(Other, watch.Unheard);
        Assert.Equal([Song, Other], Reports());
        Assert.Single(timers.Delays);
    }

    [Fact]
    public void AfterDispose_NothingIsReported()
    {
        InaudiblePlaybackWatch watch = Watch();
        source.Report(Playing(Song));

        watch.Dispose();
        timers.FireAll();
        source.Report(Playing(Other));

        Assert.Null(watch.Unheard);
        Assert.Empty(Reports());
    }
}

public class ListeningBufferSoundTests
{
    private const int Rate = 22050;

    [Fact]
    public void WaitForSound_CompletesOnlyForSoundAfterTheGivenTime()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        buffer.Append(ToneFixtures.Sine(440, Rate, 0.1), 1_000);

        Assert.True(buffer.WaitForSoundAsync(999, TestContext.Current.CancellationToken).IsCompleted);

        Task later = buffer.WaitForSoundAsync(1_000, TestContext.Current.CancellationToken);
        Assert.False(later.IsCompleted);

        buffer.Append(new float[Rate / 10], 1_100);
        Assert.False(later.IsCompleted);
    }

    [Fact]
    public async Task WaitForSound_IsNotFooledByANewSegment()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        buffer.Append(new float[Rate * 2], 1_000);
        buffer.StartNewSegment(SegmentCause.TrackChange);

        // A new segment makes the buffer look not idle for a moment; nothing has been heard, though.
        Assert.False(buffer.IsIdle(1_050));
        Task sound = buffer.WaitForSoundAsync(1_050, TestContext.Current.CancellationToken);
        Assert.False(sound.IsCompleted);

        buffer.Append(ToneFixtures.Sine(440, Rate, 0.1), 1_100);
        await sound.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }
}

public class PlayerNamesTests
{
    [Theory]
    [InlineData("Spotify.exe", "Spotify")]
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "Spotify")]
    [InlineData("MSEdge", "Edge")]
    [InlineData("Chrome", "Chrome")]
    [InlineData("308046B0AF4A39CB", "Firefox")]
    [InlineData("Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic", "Media Player")]
    [InlineData("AppleInc.AppleMusicWin_nzyj5cx40ttqa!App", "Apple Music")]
    [InlineData("foobar2000.exe", "foobar2000")]
    [InlineData("vlc.exe", "VLC")]
    [InlineData("SomePlayer.exe", "SomePlayer")]
    [InlineData("Contoso.Radio_8wekyb3d8bbwe!App", "Radio")]
    [InlineData("Contoso!Radio", "Radio")]
    [InlineData("SoundOperator.exe", "SoundOperator")]
    [InlineData("Opera.GX", "Opera")]
    public void AnAppId_GivesTheNameAPersonKnows(string sourceApp, string expected) =>
        Assert.Equal(expected, PlayerNames.Of(sourceApp));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("0123456789ABCDEF")]
    [InlineData(@"C:\Program Files\Player\player.exe")]
    [InlineData("{6D809377-6AF0-444B-8957-A3773F02200E}")]
    public void AnIdWithNothingReadable_GivesNoName(string sourceApp) =>
        Assert.Null(PlayerNames.Of(sourceApp));
}

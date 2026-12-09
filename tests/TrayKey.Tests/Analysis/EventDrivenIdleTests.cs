// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>
/// An idle app must not be woken by its own timers: while nothing plays, the analysis loop sleeps on
/// the buffer, and the first audible sound wakes it.
/// </summary>
public class EventDrivenIdleTests
{
    private const int Rate = 1000;
    private static readonly MusicalKey CMajor = KeyNotation.Parse("C major");

    private static float[] Silence(double seconds) => new float[(int)(seconds * Rate)];

    // The wait completes off the audio thread, so it is awaited rather than polled.
    private static Task Completes(Task task) => task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

    [Fact]
    public async Task WaitForAudio_BeforeAnythingHasArrived_CompletesOnTheFirstAudibleBlock()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        Task wait = buffer.WaitForAudioAsync(0, TestContext.Current.CancellationToken);

        Assert.False(wait.IsCompleted);

        buffer.Append(new FakeKeyDetector(Rate).Encode(CMajor, 0.1), 100);

        await Completes(wait);
    }

    [Fact]
    public async Task WaitForAudio_IgnoresASilentStreamHeldOpen()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        var detector = new FakeKeyDetector(Rate);
        buffer.Append(detector.Encode(CMajor, 1), 1000);

        // The player pauses but keeps sending digital silence, block after block.
        long now = 1000;
        for (int i = 0; i < 30; i++)
        {
            now += 100;
            buffer.Append(Silence(0.1), now);
        }

        Task wait = buffer.WaitForAudioAsync(now, TestContext.Current.CancellationToken);
        for (int i = 0; i < 20; i++)
        {
            now += 100;
            buffer.Append(Silence(0.1), now);
        }

        Assert.False(wait.IsCompleted);

        buffer.Append(detector.Encode(CMajor, 0.1), now + 100);

        await Completes(wait);
    }

    [Fact]
    public void WaitForAudio_WhileMusicPlays_CompletesAtOnce()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        buffer.Append(new FakeKeyDetector(Rate).Encode(CMajor, 1), 1000);

        Assert.True(buffer.WaitForAudioAsync(1000, TestContext.Current.CancellationToken).IsCompleted);
    }

    [Fact]
    public async Task WaitForAudio_CanBeCancelled()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        using var cancellation = new CancellationTokenSource();
        Task wait = buffer.WaitForAudioAsync(0, cancellation.Token);

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait);
    }

    [Fact]
    public async Task WaitUntilDue_WhileNothingPlays_SleepsOnTheBufferAndStartsNoTimer()
    {
        var detector = new FakeKeyDetector(Rate);
        var buffer = new ListeningBuffer(Rate, 15);
        var analyzer = new LiveAnalyzer(buffer, detector);
        ListeningReading idle = analyzer.Analyze(1000);

        Task due = analyzer.WaitUntilDueAsync(idle, 1000, timers: new NoTimersTimeProvider(),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(ListeningState.Idle, idle.State);
        Assert.False(due.IsCompleted);

        buffer.Append(detector.Encode(CMajor, 0.1), 1100);

        await Completes(due);
    }

    [Fact]
    public async Task WaitUntilDue_InARestOfAPlayingTrack_SleepsOnTheBufferAndStartsNoTimer()
    {
        var detector = new FakeKeyDetector(Rate);
        var buffer = new ListeningBuffer(Rate, 15) { Continuity = TrackContinuity.Playing };
        buffer.Append(detector.Encode(CMajor, 10), 10_000);
        var analyzer = new LiveAnalyzer(buffer, detector);
        analyzer.Analyze(10_000);
        buffer.Append(Silence(3), 13_000);
        ListeningReading rest = analyzer.Analyze(13_000);

        Task due = analyzer.WaitUntilDueAsync(rest, 13_000, timers: new NoTimersTimeProvider(),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(ListeningState.Quiet, rest.State);
        Assert.False(due.IsCompleted);

        buffer.Append(detector.Encode(CMajor, 0.1), 13_100);           // the next chord

        await Completes(due);
    }

    [Fact]
    public async Task WaitUntilDue_InARest_EndsAtOnceWhenTheNextTrackIsAnnounced_SoTheOldKeyCanGo()
    {
        var detector = new FakeKeyDetector(Rate);
        var buffer = new ListeningBuffer(Rate, 15) { Continuity = TrackContinuity.Playing };
        buffer.Append(detector.Encode(CMajor, 10), 10_000);
        var analyzer = new LiveAnalyzer(buffer, detector);
        analyzer.Analyze(10_000);
        buffer.Append(Silence(3), 13_000);
        ListeningReading rest = analyzer.Analyze(13_000);
        Task due = analyzer.WaitUntilDueAsync(rest, 13_000, timers: new NoTimersTimeProvider(),
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.False(due.IsCompleted);

        buffer.StartNewSegment(SegmentCause.TrackChange);              // the session announces the next track

        await Completes(due);
    }

    [Fact]
    public async Task WaitUntilDue_WhileMusicPlays_UsesTheTimerTheReadingAsksFor()
    {
        var detector = new FakeKeyDetector(Rate);
        var buffer = new ListeningBuffer(Rate, 15);
        buffer.Append(detector.Encode(CMajor, 10), 10_000);
        var analyzer = new LiveAnalyzer(buffer, detector);
        ListeningReading playing = analyzer.Analyze(10_000);
        var timers = new ManualTimeProvider();

        Task due = analyzer.WaitUntilDueAsync(playing, 10_000, timers: timers, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(ListeningState.Listening, playing.State);
        Assert.Equal(playing.NextAnalysisDelay, Assert.Single(timers.Delays));
        Assert.False(due.IsCompleted);

        timers.FireAll();

        await Completes(due);
    }

    [Fact]
    public void WaitUntilDue_WhenSoundArrivesButNothingIsHeard_PollsInsteadOfWakingOnEveryBlock()
    {
        // Audible to the buffer (above -60 dBFS) but carrying no key, so the reading is idle while
        // the buffer is not. Sleeping on the buffer would wake at every block, about 100 times a second.
        var detector = new FakeKeyDetector(Rate);
        var buffer = new ListeningBuffer(Rate, 15);
        buffer.Append([.. Enumerable.Repeat(0.02f, 5 * Rate)], 5000);
        var analyzer = new LiveAnalyzer(buffer, detector);
        ListeningReading reading = analyzer.Analyze(5000);
        var timers = new ManualTimeProvider();

        Task due = analyzer.WaitUntilDueAsync(reading, 5000, timers: timers, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(ListeningState.Idle, reading.State);
        Assert.False(buffer.IsIdle(5000));
        Assert.Equal(reading.NextAnalysisDelay, Assert.Single(timers.Delays));
        Assert.False(due.IsCompleted);
    }

    [Fact]
    public async Task WaitUntilDue_WhileMusicPlays_EndsAtOnceWhenTheBufferIsToldToStartOver()
    {
        // A player announced the next track: the old key must leave the screen now, not up to five seconds on.
        var detector = new FakeKeyDetector(Rate);
        var buffer = new ListeningBuffer(Rate, 15);
        buffer.Append(detector.Encode(CMajor, 10), 10_000);
        var analyzer = new LiveAnalyzer(buffer, detector);
        ListeningReading playing = analyzer.Analyze(10_000);
        var timers = new ManualTimeProvider();
        Task due = analyzer.WaitUntilDueAsync(playing, 10_000, timers: timers, cancellationToken: TestContext.Current.CancellationToken);
        Assert.False(due.IsCompleted);

        buffer.StartNewSegment(SegmentCause.TrackChange);

        await Completes(due);
        Assert.Equal(0, timers.Waiting);    // the interval's timer is cancelled, not left to fire
    }

    [Fact]
    public async Task WaitUntilDue_ARestartWhileTheAnalysisRan_IsNotLost()
    {
        var detector = new FakeKeyDetector(Rate);
        var buffer = new ListeningBuffer(Rate, 15);
        buffer.Append(detector.Encode(CMajor, 10), 10_000);
        var analyzer = new LiveAnalyzer(buffer, detector);
        ListeningReading playing = analyzer.Analyze(10_000);

        buffer.StartNewSegment(SegmentCause.TrackChange);      // after the window was read, before the wait
        Task due = analyzer.WaitUntilDueAsync(playing, 10_000, timers: new ManualTimeProvider(),
            cancellationToken: TestContext.Current.CancellationToken);

        await Completes(due);
    }

    [Fact]
    public void WaitForRestart_IsNotEndedByAGapOrASilence_WhichTheAudioShowsItself()
    {
        var detector = new FakeKeyDetector(Rate);
        var buffer = new ListeningBuffer(Rate, 15);
        buffer.Append(detector.Encode(CMajor, 5), 5000);
        buffer.ReadMostRecent(new float[Rate], new float[Rate]);
        Task restart = buffer.WaitForRestartAsync(TestContext.Current.CancellationToken);

        buffer.Append(detector.Encode(CMajor, 1), 8000);            // after a three-second gap
        buffer.Append(new float[2 * Rate], 10_000);                  // two seconds of silence
        buffer.Append(detector.Encode(CMajor, 1), 11_000);           // then sound

        Assert.True(buffer.Segment >= 2);
        Assert.False(restart.IsCompleted);
    }

    /// <summary>Fails the test if anything asks for a timer.</summary>
    private sealed class NoTimersTimeProvider : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            throw new InvalidOperationException("An idle app must not start a timer.");
    }
}

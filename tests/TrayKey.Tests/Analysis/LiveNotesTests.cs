// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.KeyDetection;

namespace TrayKey.Tests;

/// <summary>
/// The notes of the last few seconds of music, measured five times a second for the panel's bars to follow. They must
/// hear only that short window, never swallow the restart that drops the old track's key, and cost no timer while nothing plays.
/// </summary>
public class LiveNotesTests
{
    private const int Rate = 22050;

    private static readonly (int Bass, int[] Chord)[] CMajorChord = [(36, [60, 64, 67])];
    private static readonly (int Bass, int[] Chord)[] FMajorChord = [(41, [65, 69, 72])];

    /// <summary>F, A and C: the notes of the F major chord, as pitch classes.</summary>
    private static readonly int[] FMajorChordNotes = [5, 9, 0];

    /// <summary>A chord struck once a second, for as many seconds: the fixture's chords decay, so a long one would fade to nothing.</summary>
    private static float[] Chords((int Bass, int[] Chord)[] chord, int seconds) =>
        ToneFixtures.RenderProgression(chord, Rate, secondsPerChord: 1.0, repeats: seconds);

    /// <summary>Appends in 100 ms blocks with matching timestamps, as a live device would, and returns the time reached.</summary>
    private static long Feed(ListeningBuffer buffer, float[] audio, long startMilliseconds)
    {
        int block = buffer.SampleRate / 10;
        long now = startMilliseconds;
        for (int i = 0; i < audio.Length; i += block)
        {
            now += 100;
            buffer.Append(audio.AsSpan(i, Math.Min(block, audio.Length - i)), now);
        }

        return now;
    }

    private static PitchProfile ProfileOf(float[] audio)
    {
        Assert.True(new ChromaProfiler(Rate).TryProfile(audio, out PitchProfile? profile));
        return profile!;
    }

    [Fact]
    public void UnderTwoSecondsOfMusic_ItSaysNothingYet()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        var live = new LiveNotes(buffer, new ChromaProfiler(Rate));
        long now = Feed(buffer, Chords(CMajorChord, 2)[..(Rate + (Rate / 2))], 0);       // a second and a half

        LiveNotesReading reading = live.Measure(now);

        Assert.Null(reading.Profile);
        Assert.False(reading.Idle, "music is playing, there is just not enough of it yet");
    }

    [Fact]
    public void ItHearsTheLastThreeSeconds_NotTheFifteenTheKeyReads()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        var live = new LiveNotes(buffer, new ChromaProfiler(Rate));
        float[] audio = [.. Chords(CMajorChord, 10), .. Chords(FMajorChord, 3)];       // 10 s of C major, then 3 s of F major
        long now = Feed(buffer, audio, 0);

        LiveNotesReading reading = live.Measure(now);

        PitchProfile heard = reading.Profile!;
        Assert.NotNull(heard);
        Assert.Contains(heard.Strongest, FMajorChordNotes);        // F, A or C: the notes of the chord that sounds now
        Assert.True(heard[5] > heard[7], "F is above G in what was just played");

        // The same audio read the way the key reads it puts G (in every C chord) above F (in the last three seconds only): a different window.
        PitchProfile longView = ProfileOf(audio);
        Assert.True(longView[7] > longView[5], "over the whole of it, G is above F");
    }

    [Fact]
    public void ReadingTheNotes_NeverAnswersARestart()
    {
        // This is the test that protects the display from keeping the old key after an announced track: a restart counts as
        // answered when the analyzer reads its window, so anything else that read the audio would swallow it.
        var buffer = new ListeningBuffer(Rate, 15);
        var live = new LiveNotes(buffer, new ChromaProfiler(Rate));
        long now = Feed(buffer, Chords(CMajorChord, 4), 0);

        buffer.StartNewSegment(SegmentCause.TrackChange);
        live.Measure(now);
        live.Measure(now + 200);

        Assert.True(buffer.WaitForRestartAsync(TestContext.Current.CancellationToken).IsCompleted,
            "the restart is still waiting to be answered by the analysis");
    }

    [Fact]
    public void TheAnalyzersOwnRead_DoesAnswerTheRestart_SoTheTestAboveCanFail()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        Feed(buffer, Chords(CMajorChord, 4), 0);
        buffer.StartNewSegment(SegmentCause.TrackChange);

        buffer.ReadMostRecent(new float[buffer.Capacity], new float[buffer.Capacity]);

        Assert.False(buffer.WaitForRestartAsync(TestContext.Current.CancellationToken).IsCompleted, "reading the analysis window is what answers it");
    }

    [Fact]
    public void ANewSegment_ForgetsTheOldNotes()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        var live = new LiveNotes(buffer, new ChromaProfiler(Rate));
        long now = Feed(buffer, Chords(CMajorChord, 5), 0);
        LiveNotesReading before = live.Measure(now);
        Assert.NotNull(before.Profile);

        buffer.StartNewSegment(SegmentCause.TrackChange);
        LiveNotesReading after = live.Measure(now);

        Assert.Null(after.Profile);
        Assert.Equal(before.Segment + 1, after.Segment);

        now = Feed(buffer, Chords(FMajorChord, 1), now);
        Assert.Null(live.Measure(now).Profile);                       // a second of the new track is not enough to hear notes in

        now = Feed(buffer, Chords(FMajorChord, 2), now);
        Assert.Contains(live.Measure(now).Profile!.Strongest, FMajorChordNotes);      // and once there is, they are the new track's
    }

    [Fact]
    public async Task WhileNothingPlays_ItIsIdle_AndSleepsOnTheAudio_NotATimer()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        var live = new LiveNotes(buffer, new ChromaProfiler(Rate));
        LiveNotesReading idle = live.Measure(1000);

        Task due = live.WaitUntilDueAsync(idle, 1000, timers: new NoTimersTimeProvider(), cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(idle.Idle);
        Assert.Null(idle.Profile);
        Assert.False(due.IsCompleted);          // and no timer was asked for: a timer would have thrown

        // Ten minutes of any clock end nothing; sound does.
        Feed(buffer, Chords(CMajorChord, 1)[..(Rate / 10)], 600_000);

        await due.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task WhileMusicPlays_ItIsDueFiveTimesASecond()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        var live = new LiveNotes(buffer, new ChromaProfiler(Rate));
        long now = Feed(buffer, Chords(CMajorChord, 3), 0);
        var timers = new ManualTimeProvider();

        Task due = live.WaitUntilDueAsync(live.Measure(now), now, timers, TestContext.Current.CancellationToken);

        Assert.Equal([TimeSpan.FromMilliseconds(200)], timers.Delays);
        Assert.False(due.IsCompleted);
        timers.FireAll();
        await due.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public void TheWindowIsThreeSeconds_UnlessTheBufferIsShorter()
    {
        var profiler = new RecordingProfiler(new ChromaProfiler(Rate));
        var buffer = new ListeningBuffer(Rate, 15);
        var live = new LiveNotes(buffer, profiler);
        long now = Feed(buffer, Chords(CMajorChord, 10), 0);

        live.Measure(now);

        Assert.Equal((int)(LiveNotes.DefaultWindowSeconds * Rate), profiler.LastLength);
        Assert.Equal(3.0, LiveNotes.DefaultWindowSeconds);

        var shortProfiler = new RecordingProfiler(new ChromaProfiler(Rate));
        var shortBuffer = new ListeningBuffer(Rate, 2.5);
        var shortLive = new LiveNotes(shortBuffer, shortProfiler);
        now = Feed(shortBuffer, Chords(CMajorChord, 10), 0);

        shortLive.Measure(now);

        Assert.Equal((int)(2.5 * Rate), shortProfiler.LastLength);
    }

    [Fact]
    public void TheWindowIsNeverShorterThanTheProfilerNeeds()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        var live = new LiveNotes(buffer, new ChromaProfiler(Rate), windowSeconds: 0.5);
        long now = Feed(buffer, Chords(CMajorChord, 4), 0);

        Assert.NotNull(live.Measure(now).Profile);
    }

    [Fact]
    public void AProfilerAtAnotherSampleRate_IsRefused()
    {
        var buffer = new ListeningBuffer(Rate, 15);

        Assert.Throws<ArgumentException>(() => new LiveNotes(buffer, new ChromaProfiler(sampleRate: 44100)));
    }

    /// <summary>Wraps a profiler and keeps how many samples it was last handed: the only honest way to see the window without an internal.</summary>
    private sealed class RecordingProfiler(IPitchProfiler inner) : IPitchProfiler
    {
        public int LastLength { get; private set; }

        public int RequiredSampleRate => inner.RequiredSampleRate;

        public int MinimumSampleCount => inner.MinimumSampleCount;

        public bool TryProfile(ReadOnlySpan<float> monoSamples, out PitchProfile? profile)
        {
            LastLength = monoSamples.Length;
            return inner.TryProfile(monoSamples, out profile);
        }
    }

    private sealed class NoTimersTimeProvider : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            throw new InvalidOperationException("An idle app must not start a timer.");
    }
}

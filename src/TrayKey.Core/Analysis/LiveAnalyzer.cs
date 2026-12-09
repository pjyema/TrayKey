// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;
using TrayKey.Core.Buffers;
using TrayKey.Core.Tracking;

namespace TrayKey.Core.Analysis;

/// <summary>Periodically analyses the most recent audio in a <see cref="ListeningBuffer"/> for key and tempo, and smooths each into
/// something displayable.</summary>
/// <remarks>
/// Hosts own the clock: they call <see cref="Analyze"/> when <see cref="ListeningReading.NextAnalysisDelay"/> says to, so there are no
/// timers or threads here and the console, the tray and the tests (with a fake clock) drive the same logic. Tempo reads the last stretch
/// of <i>time</i>, since a beat needs real time; the key and the notes read the last stretch of <i>music</i> (only the audible blocks,
/// joined), so a slow piece with long rests shows the model several chords and not one chord and zeros, which it misreads. The smoothing
/// runs on the music heard, so a rest neither ages the chords before it nor counts as new audio. Not thread-safe; the buffer it reads is
/// safe to fill concurrently.
/// </remarks>
public sealed class LiveAnalyzer
{
    private readonly ListeningBuffer buffer;
    private readonly IKeyDetector? keyDetector;
    private readonly ITempoDetector? tempoDetector;
    private readonly IPitchProfiler? pitchProfiler;
    private readonly LiveAnalyzerOptions options;
    private readonly float[] window;
    private readonly float[] keyWindow;

    private long currentSegment;
    private volatile bool profilesPitch;

    public LiveAnalyzer(
        ListeningBuffer buffer,
        IKeyDetector? keyDetector,
        ITempoDetector? tempoDetector = null,
        LiveAnalyzerOptions? options = null,
        IPitchProfiler? pitchProfiler = null)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        if (keyDetector is null && tempoDetector is null)
        {
            throw new ArgumentException("At least one detector is needed.", nameof(keyDetector));
        }

        CheckRate(keyDetector?.Name, keyDetector?.RequiredSampleRate, buffer);
        CheckRate(tempoDetector?.Name, tempoDetector?.RequiredSampleRate, buffer);
        CheckRate("The pitch profiler", pitchProfiler?.RequiredSampleRate, buffer);

        this.buffer = buffer;
        this.keyDetector = keyDetector;
        this.tempoDetector = tempoDetector;
        this.pitchProfiler = pitchProfiler;
        this.options = options ?? new LiveAnalyzerOptions();
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(this.options.IntervalSeconds, 0, nameof(options));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(this.options.WarmUpIntervalSeconds, 0, nameof(options));

        double windowSeconds = (double)buffer.Capacity / buffer.SampleRate;
        window = new float[buffer.Capacity];
        keyWindow = new float[buffer.Capacity];

        KeyTracker = keyDetector is null ? null
            : new KeyTracker(this.options.Key with { FullWindowSeconds = windowSeconds });
        TempoTracker = tempoDetector is null ? null
            : new TempoTracker(this.options.Tempo with { FullWindowSeconds = windowSeconds });
        currentSegment = buffer.Segment;
    }

    /// <summary>Key smoothing state, or <c>null</c> without a key detector.</summary>
    public KeyTracker? KeyTracker { get; }

    /// <summary>Tempo smoothing state, or <c>null</c> without a tempo detector.</summary>
    public TempoTracker? TempoTracker { get; }

    /// <summary>Whether each reading also carries the notes heard (<see cref="ListeningReading.Pitch"/>). Off unless a host turns it on (the panel
    /// does, while it is on screen with the notes view showing), which keeps the extra analysis out of an app nobody is looking at. May be
    /// set from any thread.</summary>
    public bool ProfilesPitch
    {
        get => profilesPitch;
        set => profilesPitch = value;
    }

    /// <summary>Analyses whatever has arrived since the last call; <paramref name="nowMilliseconds"/> is the buffer writer's monotonic
    /// clock.</summary>
    public ListeningReading Analyze(long nowMilliseconds)
    {
        TimeSpan warmUp = TimeSpan.FromSeconds(options.WarmUpIntervalSeconds);

        if (buffer.IsIdle(nowMilliseconds))
        {
            return ReadWhileIdle(warmUp);
        }

        WindowRead read = buffer.ReadMostRecent(window, keyWindow);
        int count = read.Count;
        int keyCount = read.MusicCount;
        bool newSegment = read.Segment != currentSegment;
        if (newSegment)
        {
            currentSegment = read.Segment;
            KeyTracker?.Reset();
            TempoTracker?.Reset();
        }

        double seconds = (double)count / buffer.SampleRate;
        bool keyReady = keyDetector is not null && keyCount >= keyDetector.MinimumSampleCount;
        bool tempoReady = tempoDetector is not null && count >= tempoDetector.MinimumSampleCount;
        if (!keyReady && !tempoReady)
        {
            return Reading(ListeningState.Buffering, seconds, newSegment, UntilEnoughAudio(count, keyCount));
        }

        ReadOnlySpan<float> samples = window.AsSpan(0, count);
        ReadOnlySpan<float> keySamples = keyWindow.AsSpan(0, keyCount);
        double keySeconds = (double)keyCount / buffer.SampleRate;

        // The trackers only use differences of this clock, and it is the music heard: a rest inside a track leaves it
        // still. The wall clock paces the analyses and the waits.
        double nowSeconds = (double)read.AudibleSamples / buffer.SampleRate;

        (KeyScores? keyRaw, TimeSpan keyTime) = keyReady ? RunKey(keySamples, nowSeconds, keySeconds) : (null, TimeSpan.Zero);
        (TempoScores? tempoRaw, bool pulse, TimeSpan tempoTime) = tempoReady ? RunTempo(samples, nowSeconds, seconds) : (null, false, TimeSpan.Zero);

        // The notes are measured only when asked, and are never a reason for a reading to fail.
        PitchProfile? pitch = null;
        if (profilesPitch && pitchProfiler is not null && keyCount >= pitchProfiler.MinimumSampleCount)
        {
            pitchProfiler.TryProfile(keySamples, out pitch);
        }

        // A window the buffer did not think silent, in which neither detector heard anything usable, is still "nothing playing" to the person.
        // A missing tempo alone is not: a pad has a key but no pulse.
        bool heard = keyRaw is not null || pulse;
        ListeningState state = heard ? ListeningState.Listening : ListeningState.Idle;

        return new ListeningReading(
            state,
            KeyTracker?.Current,
            keyRaw,
            TempoTracker?.Current,
            tempoRaw,
            seconds,
            SignalLevel.ToDecibels(SignalLevel.Rms(samples)),
            keyTime,
            tempoTime,
            newSegment,
            NextAnalysisIn(heard, keyReady, tempoReady, count, keyCount, warmUp))
        {
            Pitch = pitch,
        };
    }

    /// <summary>A reading while the buffer is idle: a restart asked for during a rest drops what was held; otherwise idle, or a rest in a track a
    /// session plays.</summary>
    private ListeningReading ReadWhileIdle(TimeSpan warmUp)
    {
        // A restart asked for during a rest (a session announced the next track, or the device changed): what was
        // held belongs to the old track, so it goes now rather than when the new track's sound arrives.
        if (buffer.Segment != currentSegment)
        {
            currentSegment = buffer.Segment;
            KeyTracker?.Reset();
            TempoTracker?.Reset();
            return Reading(ListeningState.Idle, buffer.BufferedSeconds, newSegment: true, warmUp);
        }

        // The trackers are deliberately kept: a pause does not reset them here. If the music
        // comes back, the buffer will have started a new segment and that is what resets them.
        // With a session playing the track it is a rest in it, not a pause: the key is held and still on show.
        bool holding = KeyTracker?.Current is not null || TempoTracker?.Current is not null;
        ListeningState resting = holding && buffer.Continuity == TrackContinuity.Playing ? ListeningState.Quiet : ListeningState.Idle;
        return Reading(resting, buffer.BufferedSeconds, newSegment: false, warmUp);
    }

    private (KeyScores? Raw, TimeSpan Time) RunKey(ReadOnlySpan<float> keySamples, double nowSeconds, double keySeconds)
    {
        long started = Stopwatch.GetTimestamp();
        if (keyDetector!.TryAnalyze(keySamples, out KeyScores? raw) && raw is not null)
        {
            KeyTracker!.Update(raw, nowSeconds, keySeconds);
        }

        return (raw, Stopwatch.GetElapsedTime(started));
    }

    /// <summary>Runs the tempo detector and feeds the tracker if there is a pulse. The raw scores may come back even when there is no pulse,
    /// as a diagnostic; only a real pulse reaches the tracker.</summary>
    private (TempoScores? Raw, bool Pulse, TimeSpan Time) RunTempo(ReadOnlySpan<float> samples, double nowSeconds, double seconds)
    {
        long started = Stopwatch.GetTimestamp();
        bool pulse = tempoDetector!.TryAnalyze(samples, out TempoScores? raw) && raw is { HasPulse: true };
        if (pulse)
        {
            TempoTracker!.Update(raw!, nowSeconds, seconds);
        }

        return (raw, pulse, Stopwatch.GetElapsedTime(started));
    }

    /// <summary>How long to wait before the next analysis: the steady interval once the primary estimate has settled, sooner while a
    /// detector lacks audio.</summary>
    private TimeSpan NextAnalysisIn(bool heard, bool keyReady, bool tempoReady, int count, int keyCount, TimeSpan warmUp)
    {
        // The primary estimate decides the pace: the key when there is a key detector. Tempo
        // alone must not hold the analyzer at warm-up pace forever on music with no beat.
        bool settled = KeyTracker is not null
            ? KeyTracker.Current is { IsSettled: true }
            : TempoTracker!.Current is { IsSettled: true };
        TimeSpan next = heard && settled ? TimeSpan.FromSeconds(options.IntervalSeconds) : warmUp;
        if ((keyDetector is not null && !keyReady) || (tempoDetector is not null && !tempoReady))
        {
            // One detector has what it needs and the other does not yet (the key at 3 s, the tempo at 6 s): look again when it will.
            next = TimeSpan.FromTicks(Math.Min(next.Ticks, UntilEnoughAudio(count, keyCount).Ticks));
        }

        return next;
    }

    /// <summary>Sleeps until <paramref name="reading"/> says the next analysis is due. While music plays that is a timer, cut short when the buffer
    /// is told to start over (a track announced, another device) so the old key leaves the screen at once. While nothing plays it is the
    /// buffer instead: the wait ends at the first audible sound and no timer runs, which is what makes an idle app idle.</summary>
    public Task WaitUntilDueAsync(
        ListeningReading reading, long nowMilliseconds, TimeProvider? timers = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reading);

        // Only an idle *buffer* may sleep on the audio. An idle reading over a buffer that is still
        // receiving sound - music too quiet or too featureless to hear - would wake at every block.
        bool asleep = buffer.IsIdle(nowMilliseconds);
        if (asleep && reading.State == ListeningState.Idle)
        {
            return buffer.WaitForAudioAsync(nowMilliseconds, cancellationToken);
        }

        if (asleep && reading.State == ListeningState.Quiet)
        {
            // A rest holds a key that a restart (the next track announced) must be able to drop at once.
            return OrRestartAsync(token => buffer.WaitForAudioAsync(nowMilliseconds, token), cancellationToken);
        }

        return OrRestartAsync(token => Task.Delay(reading.NextAnalysisDelay, timers ?? TimeProvider.System, token), cancellationToken);
    }

    /// <summary><paramref name="wait"/>, or less if the buffer starts over first; the loser is cancelled, so no timer is left behind.</summary>
    private async Task OrRestartAsync(Func<CancellationToken, Task> wait, CancellationToken cancellationToken)
    {
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Task restart = buffer.WaitForRestartAsync(either.Token);
        Task waited = wait(either.Token);
        Task first = await Task.WhenAny(restart, waited).ConfigureAwait(false);
        await either.CancelAsync().ConfigureAwait(false);
        await first.ConfigureAwait(false);      // a cancelled wait still ends in OperationCanceledException
    }

    /// <summary>While a detector still waits for audio: when what it lacks will have arrived, so its first reading comes the moment there is enough
    /// (the key 3 s after music starts, the tempo at 6 s) and not at the next warm-up tick. Never sooner than 0.1 s, and never later than
    /// the warm-up interval.</summary>
    private TimeSpan UntilEnoughAudio(int count, int keyCount)
    {
        double missing = options.WarmUpIntervalSeconds * buffer.SampleRate;
        if (keyDetector is not null && keyDetector.MinimumSampleCount > keyCount)
        {
            missing = Math.Min(missing, keyDetector.MinimumSampleCount - keyCount);
        }

        if (tempoDetector is not null && tempoDetector.MinimumSampleCount > count)
        {
            missing = Math.Min(missing, tempoDetector.MinimumSampleCount - count);
        }

        return TimeSpan.FromSeconds(Math.Clamp(missing / buffer.SampleRate, 0.1, options.WarmUpIntervalSeconds));
    }

    private ListeningReading Reading(ListeningState state, double seconds, bool newSegment, TimeSpan next) =>
        new(state, KeyTracker?.Current, null, TempoTracker?.Current, null, seconds, double.NegativeInfinity,
            TimeSpan.Zero, TimeSpan.Zero, newSegment, next);

    private static void CheckRate(string? name, int? rate, ListeningBuffer buffer)
    {
        if (rate is { } required && required != buffer.SampleRate)
        {
            throw new ArgumentException(
                $"{name} needs {required} Hz but the buffer holds {buffer.SampleRate} Hz.", nameof(buffer));
        }
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Buffers;

namespace TrayKey.Core.Analysis;

/// <summary>The notes of the last few seconds of music, measured five times a second, for the panel's notes view to follow: a window much shorter
/// than the key's 15 s average, so the bars respond to a chord and do not jump every few seconds.</summary>
/// <remarks>
/// It reads through <see cref="ListeningBuffer.CopyRecentMusic(Span{float}, out long)"/>, which unlike <see cref="ListeningBuffer.ReadMostRecent"/>
/// answers no restart, so it can never leave the old track's key on the screen. It reads the music window, as the key does, so a rest in a
/// slow piece does not turn the live notes into silence, and it runs no timer while nothing plays: <see cref="WaitUntilDueAsync"/> sleeps
/// on the buffer's audio wait. Not thread-safe, and it owns its profiler (a profiler is not thread-safe either, and the analyzer has its own).
/// </remarks>
public sealed class LiveNotes
{
    /// <summary>Time between measurements while music plays: five a second.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(200);

    /// <summary>How much of the latest music to measure: 3 s, which costs about 1.5 ms a read (0.75 % of a core at five a second). The profiler
    /// would accept 2 s, but the loudest note of two seconds keeps changing and the bars followed it; three changes about a third less per
    /// reading and removes almost every big jump.</summary>
    public const double DefaultWindowSeconds = 3.0;

    private readonly ListeningBuffer buffer;
    private readonly IPitchProfiler profiler;
    private readonly float[] window;

    public LiveNotes(ListeningBuffer buffer, IPitchProfiler profiler, double windowSeconds = DefaultWindowSeconds)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(profiler);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(windowSeconds, 0);
        if (profiler.RequiredSampleRate != buffer.SampleRate)
        {
            throw new ArgumentException(
                $"The pitch profiler needs {profiler.RequiredSampleRate} Hz but the buffer holds {buffer.SampleRate} Hz.", nameof(profiler));
        }

        this.buffer = buffer;
        this.profiler = profiler;
        int samples = Math.Max((int)Math.Ceiling(windowSeconds * buffer.SampleRate), profiler.MinimumSampleCount);
        window = new float[Math.Min(samples, buffer.Capacity)];
    }

    /// <summary>Measures the notes of the latest music now; <paramref name="nowMilliseconds"/> is the clock the buffer's writer uses.</summary>
    public LiveNotesReading Measure(long nowMilliseconds)
    {
        if (buffer.IsIdle(nowMilliseconds))
        {
            return new LiveNotesReading(null, Idle: true, buffer.Segment);
        }

        int count = buffer.CopyRecentMusic(window, out long segment);
        PitchProfile? profile = null;
        if (count >= profiler.MinimumSampleCount)
        {
            profiler.TryProfile(window.AsSpan(0, count), out profile);
        }

        return new LiveNotesReading(profile, Idle: false, segment);
    }

    /// <summary>Sleeps until the next measurement is due: <see cref="Interval"/> while music plays, but after an idle reading the buffer itself,
    /// which wakes at the first audible sound and starts no timer, so nothing runs while nothing plays.</summary>
    public Task WaitUntilDueAsync(
        LiveNotesReading last, long nowMilliseconds, TimeProvider? timers = null, CancellationToken cancellationToken = default) =>
        last.Idle && buffer.IsIdle(nowMilliseconds)
            ? buffer.WaitForAudioAsync(nowMilliseconds, cancellationToken)
            : Task.Delay(Interval, timers ?? TimeProvider.System, cancellationToken);
}

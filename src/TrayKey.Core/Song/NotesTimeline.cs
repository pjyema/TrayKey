// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Analysis;

namespace TrayKey.Core.Song;

/// <summary>The notes of a song, measured every 0.2 s over the 3 s that end there, as the live notes view measures them: what the window shows at
/// the playhead without keeping any audio.</summary>
public sealed class NotesTimeline
{
    /// <summary>Seconds between two measurements, <see cref="LiveNotes.Interval"/>.</summary>
    public const double IntervalSeconds = 0.2;

    private readonly PitchProfile?[] profiles;

    public NotesTimeline(IReadOnlyList<PitchProfile?> profiles)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        this.profiles = [.. profiles];
    }

    /// <summary>How many measurements there are.</summary>
    public int Count => profiles.Length;

    /// <summary>The notes at <paramref name="seconds"/> into the song: the latest measurement at or before it (the last one past the end), or
    /// <c>null</c> where there was nothing to hear or too little music yet.</summary>
    public PitchProfile? At(double seconds)
    {
        if (profiles.Length == 0)
        {
            return null;
        }

        int index = (int)Math.Floor((seconds / IntervalSeconds) + 1e-9);
        return profiles[Math.Clamp(index, 0, profiles.Length - 1)];
    }

    /// <summary>Measures <paramref name="samples"/> with <paramref name="profiler"/> (<c>null</c>: there are no notes to measure), looking at
    /// <paramref name="cancellationToken"/> about once a second of audio.</summary>
    public static NotesTimeline Measure(
        ReadOnlySpan<float> samples, int sampleRate, IPitchProfiler? profiler, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 1);
        if (profiler is null || samples.IsEmpty)
        {
            return new NotesTimeline([]);
        }

        int windowSamples = (int)Math.Ceiling(LiveNotes.DefaultWindowSeconds * sampleRate);
        int count = (int)Math.Floor(((double)samples.Length / sampleRate / IntervalSeconds) + 1e-9) + 1;
        var profiles = new PitchProfile?[count];
        int perSecond = (int)Math.Round(1 / IntervalSeconds);
        for (int i = 0; i < count; i++)
        {
            if (i % perSecond == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            int end = Math.Min(samples.Length, (int)Math.Round(i * IntervalSeconds * sampleRate));
            int start = Math.Max(0, end - windowSamples);
            if (end - start >= profiler.MinimumSampleCount && profiler.TryProfile(samples[start..end], out PitchProfile? profile))
            {
                profiles[i] = profile;
            }
        }

        return new NotesTimeline(profiles);
    }
}

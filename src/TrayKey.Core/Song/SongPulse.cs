// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Analysis;

namespace TrayKey.Core.Song;

/// <summary>The pulse of a song that was analysed whole, as the key tile's light reads it while the song plays: where the beats near the playhead
/// fall on a clock the caller names, and how loud the music is there. It is what <see cref="PulseState"/> is for live listening, made from the
/// beats and the outline the analysis kept, so the window's tile follows the song as the panel's follows the room. It is made once for a
/// report (the song's loud level is worked out then, not on each frame) and holds no samples.</summary>
public sealed class SongPulse
{
    private const long TicksPerSecond = TimeSpan.TicksPerSecond;

    /// <summary>How much of the outline round the playhead the light's strength is read from, in buckets (half a second).</summary>
    private const int SwingBuckets = Waveform.BucketsPerSecond / 2;

    /// <summary>The share of the song quieter than what the strength is measured against: the loud part, not its single loudest hit.</summary>
    private const double LoudShare = 0.9;

    private readonly IReadOnlyList<double> beats;
    private readonly Waveform outline;
    private readonly double loudSwing;

    public SongPulse(IReadOnlyList<double> beats, Waveform outline)
    {
        ArgumentNullException.ThrowIfNull(beats);
        ArgumentNullException.ThrowIfNull(outline);
        this.beats = beats;
        this.outline = outline;
        loudSwing = LoudSwing(outline);
    }

    /// <summary>Whether there are two beats, the fewest a period can be worked out from: with fewer there is nothing for the light to follow.
    /// </summary>
    public bool HasBeats => beats.Count >= 2;

    /// <summary>The pulse at <paramref name="positionSeconds"/> of the song, when the song's own clock reads <paramref name="nowTicks"/> (100 ns
    /// ticks of whatever clock the tile is drawn on): the last two beats at or before the position and the next two, each as a time on that clock;
    /// the median gap of the eight beats round it as the period; and the outline's swing over the half second before it against the song's
    /// loud part, as the energy. <paramref name="segment"/> is the caller's count of seeks, so the light starts over after one. <c>null</c> with
    /// fewer than two beats.</summary>
    public PulseState? At(double positionSeconds, long nowTicks, long segment)
    {
        if (!HasBeats)
        {
            return null;
        }

        int last = LastAtOrBefore(positionSeconds);
        int from = Math.Max(0, last - 1), to = Math.Min(beats.Count - 1, last + 2);
        var ticks = new List<long>(4);
        int found = 0;
        for (int i = from; i <= to; i++)
        {
            ticks.Add(nowTicks + (long)Math.Round((beats[i] - positionSeconds) * TicksPerSecond));
            if (beats[i] <= positionSeconds)
            {
                found++;
            }
        }

        return new PulseState(ticks, found, MedianGap(last), Stability: 1, Energy(positionSeconds), PeakTicks: null, PeakHeight: 0, segment);
    }

    /// <summary>The index of the last beat at or before <paramref name="seconds"/>, or -1 before the first (a binary search: the beats are in
    /// order).</summary>
    private int LastAtOrBefore(double seconds)
    {
        int low = 0, high = beats.Count - 1, answer = -1;
        while (low <= high)
        {
            int middle = (low + high) / 2;
            if (beats[middle] <= seconds)
            {
                answer = middle;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return answer;
    }

    /// <summary>The median gap between the beats from three before the one at <paramref name="last"/> to four after it: a beat missed or doubled
    /// somewhere does not move it.</summary>
    private double MedianGap(int last)
    {
        int from = Math.Max(0, last - 3), to = Math.Min(beats.Count - 1, last + 4);
        if (to - from < 1)
        {
            from = Math.Max(0, to - 1);
        }

        double[] gaps = [.. Enumerable.Range(from, to - from).Select(i => beats[i + 1] - beats[i]).Order()];
        return gaps.Length % 2 == 1 ? gaps[gaps.Length / 2] : (gaps[(gaps.Length / 2) - 1] + gaps[gaps.Length / 2]) / 2;
    }

    private double Energy(double positionSeconds)
    {
        if (loudSwing <= 0)
        {
            return 0;
        }

        int end = Math.Clamp((int)(positionSeconds * Waveform.BucketsPerSecond), 0, Math.Max(0, outline.Min.Length - 1));
        return Math.Clamp(Swing(outline, Math.Max(0, end - SwingBuckets), end) / loudSwing, 0, 1);
    }

    /// <summary>The swing of the song's loud part: the 90th percentile of its swing over each half second.</summary>
    private static double LoudSwing(Waveform outline)
    {
        int count = outline.Min.Length;
        if (count == 0)
        {
            return 0;
        }

        double[] swings = [.. Enumerable.Range(0, (count + SwingBuckets - 1) / SwingBuckets)
            .Select(window => Swing(outline, window * SwingBuckets, Math.Min(count - 1, ((window + 1) * SwingBuckets) - 1))).Order()];
        return swings[(int)(LoudShare * (swings.Length - 1))];
    }

    /// <summary>The highest sample less the lowest, over the buckets from <paramref name="first"/> to <paramref name="last"/> (both of them
    /// included).</summary>
    private static double Swing(Waveform outline, int first, int last)
    {
        if (outline.Min.Length == 0)
        {
            return 0;
        }

        float low = float.MaxValue, high = float.MinValue;
        for (int i = first; i <= last && i < outline.Min.Length; i++)
        {
            low = Math.Min(low, outline.Min[i]);
            high = Math.Max(high, outline.Max[i]);
        }

        return high >= low ? high - low : 0;
    }
}

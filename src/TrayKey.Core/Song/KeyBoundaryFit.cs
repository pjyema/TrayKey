// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Analysis;
using TrayKey.Core.Music;

namespace TrayKey.Core.Song;

/// <summary>Where, in time, a song changes from one key to another, worked out from the readings around the change.</summary>
/// <remarks>A reading is stamped with the end of the window it read, so the first reading that names the new key says when the window was already
/// mostly new, not when the key changed: put there, a change shows up 9 to 15 s late (median 8.7 s on 190 spliced songs). A window that ends at
/// <c>t</c> and is <c>w</c> long holds a share <c>(t - c) / w</c> of new music if the key changed at <c>c</c>, and its raw probabilities are about
/// that mix of the two keys', so <c>c</c> is the time that makes the readings around the change likeliest under that model. Each key counts
/// together with its relative, since a window that holds both reads as the relative of one of them (F♯ major then A major reads F♯ minor in
/// between), and nothing else is a second pass: the readings are the ones the song's key was read from.</remarks>
internal static class KeyBoundaryFit
{
    /// <summary>How far before the section's first reading the change may be put: a window's length and a little more.</summary>
    private const double SearchBackSeconds = 25;

    /// <summary>How far after it: the reading that began the section was not decided by a window that ended later.</summary>
    private const double SearchForwardSeconds = 5;

    private const double StepSeconds = 0.5;

    /// <summary>Readings further than this from the change say nothing about it.</summary>
    private const double NearSeconds = 40;

    /// <summary>The least a mix may give a reading, so one that rules both keys out does not decide the fit.</summary>
    private const double LeastLikelihood = 1e-3;

    /// <summary>The time of the change from <paramref name="from"/> to <paramref name="to"/> that the readings in <paramref name="evidence"/> near
    /// <paramref name="firstReadingOfNewKey"/> make likeliest, no earlier than <paramref name="earliest"/> and no later than
    /// <paramref name="latest"/>; the earliest of equally likely ones. <paramref name="firstReadingOfNewKey"/> itself when no reading is near
    /// enough to say.</summary>
    public static double Place(
        IReadOnlyList<TimedReading> evidence, MusicalKey from, MusicalKey to, double firstReadingOfNewKey, double earliest, double latest)
    {
        List<TimedReading> near =
        [
            .. evidence.Where(timed => Math.Abs(timed.AtSeconds - firstReadingOfNewKey) <= NearSeconds && timed.Reading.KeyRaw is not null),
        ];
        if (near.Count == 0)
        {
            return Math.Clamp(firstReadingOfNewKey, earliest, Math.Max(earliest, latest));
        }

        double lowest = Math.Max(earliest, firstReadingOfNewKey - SearchBackSeconds);
        double highest = Math.Max(lowest, Math.Min(latest, firstReadingOfNewKey + SearchForwardSeconds));
        double best = double.NegativeInfinity;
        double bestAt = lowest;
        for (double at = lowest; at <= highest + 1e-9; at += StepSeconds)
        {
            double sum = 0;
            foreach (TimedReading timed in near)
            {
                ReadOnlySpan<float> p = timed.Reading.KeyRaw!.AsSpan();
                double window = Math.Max(1, Math.Min(timed.Reading.WindowSeconds, timed.AtSeconds));
                double fromShare = p[from.Index] + p[from.Relative.Index];
                double toShare = p[to.Index] + p[to.Relative.Index];
                double newMusic = Math.Clamp((timed.AtSeconds - at) / window, 0, 1);
                sum += Math.Log(Math.Max(((1 - newMusic) * fromShare) + (newMusic * toShare), LeastLikelihood));
            }

            if (sum > best + 1e-9)
            {
                best = sum;
                bestAt = at;
            }
        }

        return bestAt;
    }
}

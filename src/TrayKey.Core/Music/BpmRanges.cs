// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Music;

/// <summary>Bounds, labels and folding for <see cref="BpmRange"/>.</summary>
/// <remarks>
/// Tempo detection is ambiguous by octaves (87 BPM can be counted at 174), and DJs settle it by choosing the range they mix in. Each range
/// is exactly one octave wide, so exactly one of a tempo's octaves falls in it (both ends count, so 120 stays 120 in "60-120"). This
/// changes what is shown, not what is detected.
/// </remarks>
public static class BpmRanges
{
    /// <summary>The lowest and highest BPM a range shows.</summary>
    public static (double Low, double High) Bounds(BpmRange range) => range switch
    {
        BpmRange.Auto => (40.0, 240.0),
        BpmRange.From60To120 => (60.0, 120.0),
        BpmRange.From70To140 => (70.0, 140.0),
        BpmRange.From80To160 => (80.0, 160.0),
        BpmRange.From90To180 => (90.0, 180.0),
        _ => throw new ArgumentOutOfRangeException(nameof(range), range, "Unknown range."),
    };

    /// <summary>The numbers a range looks between: "40-240", "60-120". The tray puts the word "Auto" round the first in the person's
    /// language.</summary>
    public static string Numbers(BpmRange range)
    {
        (double low, double high) = Bounds(range);
        return $"{low:0}-{high:0}";
    }

    /// <summary>The range in English, for the log: "Auto (40-240)", "60-120".</summary>
    public static string Label(BpmRange range) => range == BpmRange.Auto ? $"Auto ({Numbers(range)})" : Numbers(range);

    /// <summary>The tempo, doubled or halved as many times as it takes to land in the range. <see cref="BpmRange.Auto"/>
    /// and anything that is not a positive, finite tempo come back unchanged.</summary>
    public static double Fold(double bpm, BpmRange range)
    {
        if (range == BpmRange.Auto || !double.IsFinite(bpm) || bpm <= 0)
        {
            return bpm;
        }

        (double low, double high) = Bounds(range);
        while (bpm > high)
        {
            bpm /= 2;
        }

        while (bpm < low)
        {
            bpm *= 2;
        }

        return bpm;
    }
}

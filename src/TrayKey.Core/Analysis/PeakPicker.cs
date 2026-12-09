// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Analysis;

/// <summary>Picks the onsets that stand out of the music, for the light's flashes: a local maximum of the onsets, confirmed one hop later (so it is
/// known 11.6 ms after it happened and cannot be predicted), above their mean plus <see cref="Spreads"/> times their spread over the last
/// two seconds, above a floor, and at most one in every 333 ms (three a second, WCAG's limit). The first second of a start has no history
/// to stand out of, so it makes none.</summary>
/// <remarks>Not thread-safe: one owner feeds it each frame's onset, in order.</remarks>
public sealed class PeakPicker
{
    /// <summary>How many spreads above the mean a peak must be.</summary>
    public const double Spreads = 2.0;

    /// <summary>The least spread counted, so that a flat run of onsets does not make every tiny rise a peak.</summary>
    private const double MinimumSpread = 0.02;

    // Far enough back that no spacing rule holds a first peak, and subtracting from it cannot overflow.
    private const long NoPeakYet = long.MinValue / 2;

    private readonly double[] window;
    private readonly int minimumFrames;
    private readonly int spacingFrames;
    private readonly double floor;
    private int count;
    private int next;
    private double sum;
    private double sumOfSquares;
    private double? twoBack;
    private double? oneBack;
    private long frame = -1;
    private long lastPeakFrame = NoPeakYet;

    /// <param name="framesPerSecond">The onset frames' rate: the app's flux, 86.13 a second.</param>
    /// <param name="windowSeconds">The history a peak must stand out of.</param>
    /// <param name="floor">What no peak may be under, whatever its history: an onset this small is not a hit.</param>
    /// <param name="minimumSpacingSeconds">The shortest time between two peaks.</param>
    public PeakPicker(double framesPerSecond, double windowSeconds = 2.0, double floor = 0.5, double minimumSpacingSeconds = 0.333)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(framesPerSecond, 0);
        window = new double[Math.Max(4, (int)Math.Round(windowSeconds * framesPerSecond))];
        minimumFrames = window.Length / 2;
        spacingFrames = (int)Math.Ceiling(minimumSpacingSeconds * framesPerSecond);
        this.floor = floor;
    }

    public Peak? Add(double onset)
    {
        frame++;
        Peak? found = null;
        if (oneBack is { } candidate && twoBack is { } before && candidate > before && candidate >= onset && count >= minimumFrames)
        {
            double mean = sum / count;
            double spread = Math.Max(Math.Sqrt(Math.Max(0, (sumOfSquares / count) - (mean * mean))), MinimumSpread);
            double standout = (candidate - mean) / spread;
            long candidateFrame = frame - 1;
            if (standout > Spreads && candidate >= floor && candidateFrame - lastPeakFrame >= spacingFrames)
            {
                lastPeakFrame = candidateFrame;
                found = new Peak(candidateFrame, standout, Math.Clamp((standout - Spreads) / 3.0, 0, 1));
            }
        }

        if (oneBack is { } leaving)
        {
            Push(leaving);       // the history a frame stands out of is what came before it: the candidate joins it once it has been judged
        }

        twoBack = oneBack;
        oneBack = onset;
        return found;
    }

    public void Reset()
    {
        Array.Clear(window);
        count = 0;
        next = 0;
        sum = 0;
        sumOfSquares = 0;
        twoBack = null;
        oneBack = null;
        frame = -1;
        lastPeakFrame = NoPeakYet;
    }

    private void Push(double value)
    {
        if (count == window.Length)
        {
            double old = window[next];
            sum -= old;
            sumOfSquares -= old * old;
        }
        else
        {
            count++;
        }

        window[next] = value;
        next = (next + 1) % window.Length;
        sum += value;
        sumOfSquares += value * value;
    }
}

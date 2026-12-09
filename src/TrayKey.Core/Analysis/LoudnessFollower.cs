// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Analysis;

/// <summary>How loud the music is now against how loud it has been: BS.1770 momentary loudness (K-weighting over 400 ms, as EBU R 128 reads it)
/// every 50 ms, against the music's own loud level, the 90th percentile of the last 20 s with silence left out. The energy runs from 0 at
/// 12 LU below that level to 1 at it, eased at a VU meter's pace. It is relative because Windows' volume slider may or may not reach
/// loopback: a quiet track gives the same energy, and a drop after a breakdown gives more until the reference catches up.</summary>
/// <remarks>Not thread-safe: one owner feeds it the samples as they come, in order.</remarks>
public sealed class LoudnessFollower
{
    private const double HopSeconds = 0.05;
    private const int WindowHops = 8;                  // 400 ms
    private const double ReferenceSeconds = 20.0;
    private const double AbsoluteGateLufs = -70.0;
    private const double ReferencePercentile = 0.90;
    private const double RangeLu = 12.0;
    private const double Offset = -0.691;              // BS.1770: so that a 997 Hz sine at full scale in one channel reads -3.01 LUFS
    private const double VuTimeConstantSeconds = 0.065;

    private readonly int hopSamples;
    private readonly double[] shelfB;
    private readonly double[] shelfA;
    private readonly double[] highPassB;
    private readonly double[] highPassA;
    private readonly double[] shelfState = new double[2];
    private readonly double[] highPassState = new double[2];
    private readonly double[] hopSums = new double[WindowHops];
    private readonly List<double> recent = [];          // momentary loudness above the gate, oldest first, the last 20 s of hops
    private readonly int recentCapacity;
    private readonly double[] sortScratch;
    private readonly double easing;

    private double sum;
    private int inHop;
    private int hopsHeard;
    private double energy;

    public LoudnessFollower(int sampleRate)
    {
        hopSamples = (int)Math.Round(sampleRate * HopSeconds);
        (shelfB, shelfA, highPassB, highPassA) = KWeighting.Coefficients(sampleRate);
        recentCapacity = (int)Math.Round(ReferenceSeconds / HopSeconds);
        sortScratch = new double[recentCapacity];
        easing = 1 - Math.Exp(-HopSeconds / VuTimeConstantSeconds);
        MomentaryLufs = double.NaN;
        ReferenceLufs = double.NaN;
    }

    /// <summary>Momentary loudness, LUFS: the last 400 ms, K-weighted. <see cref="double.NaN"/> until 400 ms have been heard.</summary>
    public double MomentaryLufs { get; private set; }

    /// <summary>The music's loud level, LUFS: the 90th percentile of the last 20 s of momentary loudness above -70 LUFS;
    /// <see cref="double.NaN"/> until there is any.</summary>
    public double ReferenceLufs { get; private set; }

    /// <summary>0 at 12 LU below <see cref="ReferenceLufs"/> and 1 at it, eased at a VU meter's pace; 0 before anything is heard and as
    /// silence goes on.</summary>
    public double Energy => energy;

    public void Reset()
    {
        Array.Clear(shelfState);
        Array.Clear(highPassState);
        Array.Clear(hopSums);
        recent.Clear();
        sum = 0;
        inHop = 0;
        hopsHeard = 0;
        energy = 0;
        MomentaryLufs = double.NaN;
        ReferenceLufs = double.NaN;
    }

    public void Add(ReadOnlySpan<float> samples)
    {
        foreach (float sample in samples)
        {
            double weighted = HighPass(Shelf(sample));
            sum += weighted * weighted;
            if (++inHop == hopSamples)
            {
                EndHop();
            }
        }
    }

    private double Shelf(double x) => Biquad(shelfB, shelfA, shelfState, x);

    private double HighPass(double x) => Biquad(highPassB, highPassA, highPassState, x);

    /// <summary>Direct form II transposed.</summary>
    private static double Biquad(double[] b, double[] a, double[] state, double x)
    {
        double y = (b[0] * x) + state[0];
        state[0] = (b[1] * x) - (a[1] * y) + state[1];
        state[1] = (b[2] * x) - (a[2] * y);
        return y;
    }

    private void EndHop()
    {
        hopSums[hopsHeard % WindowHops] = sum / hopSamples;
        hopsHeard++;
        sum = 0;
        inHop = 0;
        if (hopsHeard < WindowHops)
        {
            return;
        }

        double meanSquare = hopSums.Average();
        MomentaryLufs = meanSquare > 0 ? Offset + (10 * Math.Log10(meanSquare)) : double.NegativeInfinity;
        if (MomentaryLufs > AbsoluteGateLufs)
        {
            recent.Add(MomentaryLufs);
            if (recent.Count > recentCapacity)
            {
                recent.RemoveAt(0);
            }

            ReferenceLufs = Percentile();
        }

        double target = double.IsNaN(ReferenceLufs) || MomentaryLufs <= AbsoluteGateLufs
            ? 0
            : Math.Clamp((MomentaryLufs - (ReferenceLufs - RangeLu)) / RangeLu, 0, 1);
        energy += (target - energy) * easing;
    }

    private double Percentile()
    {
        double[] sorted = sortScratch;
        recent.CopyTo(sorted);
        Array.Sort(sorted, 0, recent.Count);
        return Statistics.Percentile(sorted.AsSpan(0, recent.Count), ReferencePercentile);
    }
}

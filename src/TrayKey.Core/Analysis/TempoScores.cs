// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Analysis;

/// <summary>A tempo detector's salience for every candidate tempo on a fixed BPM grid. Like <see cref="KeyScores"/> it is the whole curve and not
/// one number: a single window's tempo is often ambiguous by an octave (87 or 174?), and accumulating curves lets the stronger peak win on
/// evidence. The grid is fixed so that curves from successive windows can be added bin by bin.</summary>
public sealed class TempoScores
{
    public const double MinBpm = 40.0;
    public const double MaxBpm = 240.0;
    public const double StepBpm = 0.25;

    public const int Count = (int)((MaxBpm - MinBpm) / StepBpm) + 1;

    private readonly double[] salience;

    /// <param name="salience">One non-negative value per grid point.</param>
    /// <param name="pulseClarity">
    /// How strongly periodic the audio was, 0-1: near 1 for a click track, near 0 for a sustained pad.
    /// </param>
    /// <param name="onsetStrength">The strongest onset in the window, in the detector's own units.</param>
    public TempoScores(double[] salience, double pulseClarity, double onsetStrength = double.NaN)
        : this(salience, pulseClarity, onsetStrength, hasPulse: true)
    {
    }

    private TempoScores(double[] salience, double pulseClarity, double onsetStrength, bool hasPulse)
    {
        ArgumentNullException.ThrowIfNull(salience);
        if (salience.Length != Count)
        {
            throw new ArgumentException($"Expected {Count} values, got {salience.Length}.", nameof(salience));
        }

        this.salience = salience;
        PulseClarity = pulseClarity;
        OnsetStrength = onsetStrength;
        HasPulse = hasPulse;
    }

    /// <summary>A window the detector judged to have no usable pulse, kept only for its measurements: when
    /// the tempo display stays blank, these say whether the thresholds or the music are to blame.</summary>
    public static TempoScores NoPulse(double pulseClarity, double onsetStrength) =>
        new(new double[Count], pulseClarity, onsetStrength, hasPulse: false);

    public double PulseClarity { get; }

    /// <summary>The strongest onset in the window, or NaN when the detector does not measure it.</summary>
    public double OnsetStrength { get; }

    /// <summary>False for a <see cref="NoPulse"/> diagnostic: the curve is empty and must not be used.</summary>
    public bool HasPulse { get; }

    public ReadOnlySpan<double> AsSpan() => salience;

    public static double BpmAt(double index) => MinBpm + (index * StepBpm);

    public static double IndexOf(double bpm) => (bpm - MinBpm) / StepBpm;

    public double BestBpm => BpmAt(TempoCurve.RefinedPeak(salience, TempoCurve.ArgMax(salience)));

    public IReadOnlyList<(double Bpm, double Salience)> Peaks(int count) =>
        [.. TempoCurve.LocalMaxima(salience)
            .OrderByDescending(i => salience[i])
            .Take(count)
            .Select(i => (BpmAt(TempoCurve.RefinedPeak(salience, i)), salience[i]))];
}

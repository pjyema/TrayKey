// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.TempoDetection;

/// <summary>Tuning for <see cref="SpectralFluxTempoDetector"/>.</summary>
public sealed record TempoDetectorOptions
{
    /// <summary>Centre of the tempo preference, in BPM. Ellis 2007 and librosa both use 120: it is where
    /// listeners' tapping rates cluster, and it decides the octave when the audio cannot.</summary>
    public double PreferredBpm { get; init; } = 120.0;

    public double PreferenceWidthOctaves { get; init; } = 1.0;

    /// <summary>Below this pulse clarity the audio is treated as having no tempo at all, rather than reporting whatever the noise floor of the
    /// autocorrelation favours. 0.05, measured (<c>docs/research/tempo-and-beat.md</c>): the old 0.15 turned away real music whose beat is simply
    /// not crisp, and lowering it raised Accuracy1/Accuracy2 by 7/11 points on Ballroom and GTZAN with GiantSteps Tempo flat; below 0.05
    /// it invents tempos for beatless sound (white noise, rain and speech sit at 0.02-0.045, and 0.03 gave a tempo to 20 of 43 synthetic
    /// beatless signals where 0.05 gives one to 10).</summary>
    public double MinimumPulseClarity { get; init; } = 0.05;

    /// <summary>
    /// The envelope's strongest onset must reach this before any periodicity counts: without it a steady tone or a slow pad, whose
    /// envelope is numerical dust, shows periodicity in that dust. Drum hits and chord changes peak at 1-4; a sine peaks at 0, a pad near 0.1.
    /// </summary>
    public double MinimumOnsetStrength { get; init; } = 0.25;

    /// <summary>Log-compression strength for band energies before differencing. Mild on purpose: strong compression (Ellis and librosa use
    /// decibels) lets quiet hi-hats count as much as kicks and snares, and eighth-note hats then pull the estimate to double time. On
    /// synthetic patterns 10 beat 100 and 1000 (26/36 exact against 24/36), every miss an octave error.</summary>
    public double Compression { get; init; } = SpectralFlux.DefaultCompression;
}

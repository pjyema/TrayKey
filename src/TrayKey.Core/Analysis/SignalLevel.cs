// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Analysis;

/// <summary>Level measurements used to decide whether a buffer is worth analysing at all.</summary>
public static class SignalLevel
{
    /// <summary>Below this RMS (about -60 dBFS) audio counts as silence: under the noise floor of a quiet fade-out but above a true digital zero,
    /// because loopback can deliver near-zero buffers from an idle render stream.</summary>
    public const float SilenceRmsThreshold = 0.001f;

    public static float Rms(ReadOnlySpan<float> samples)
    {
        if (samples.IsEmpty)
        {
            return 0f;
        }

        double sum = 0;
        foreach (float sample in samples)
        {
            sum += (double)sample * sample;
        }

        return (float)Math.Sqrt(sum / samples.Length);
    }

    /// <summary>Converts a linear amplitude to dBFS, floored at -120 dB so silence is printable.</summary>
    public static float ToDecibels(float amplitude) =>
        amplitude <= 1e-6f ? -120f : (float)(20.0 * Math.Log10(amplitude));

    public static bool IsSilent(ReadOnlySpan<float> samples) => Rms(samples) < SilenceRmsThreshold;
}

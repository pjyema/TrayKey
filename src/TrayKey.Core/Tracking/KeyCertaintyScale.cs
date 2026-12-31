// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Analysis;

namespace TrayKey.Core.Tracking;

/// <summary>Turns a <see cref="KeyEstimate"/>'s confidence into a <see cref="KeyCertainty"/>, at thresholds where the words are true for the key
/// detector that produced it: <see cref="Fused"/> or <see cref="SKeyAlone"/>.</summary>
/// <remarks>
/// The confidence is a share of evidence, not a probability, so what a share means was measured: each corpus was replayed through the live
/// pipeline and, per band of the confidence on display, how often the key on display was right was counted
/// (<c>docs/research/key.md</c>). For the fusion of S-KEY and madmom, pooled by time over GiantSteps+, GTZAN and FMAKv2-test, 0.6 and
/// up is right 83 % of the time, 0.4 to 0.6 about 65 %, and below 0.4 about half; when the key's own confidence is below 0.4, a Camelot
/// confidence of 0.4 or more has the key or its relative right 73 % of the time. TrayKey's own networks are right 87 %, 64 % and 70 % of the
/// time at the same thresholds, so they share the scale. S-KEY alone (a copy without the madmom file) needs higher
/// thresholds for the same words, measured over GiantSteps Key, GTZAN and a set of labelled songs: 0.8 and up right 80 % of the time, 0.6
/// to 0.8 about 70 %, and a Camelot confidence of 0.7 or more the key or its relative 78 %. The chroma fallback's confidence means less
/// still, so the UI gives it no grades at all.
/// </remarks>
public sealed record KeyCertaintyScale(double ConfidentAt, double FairlySureAt, double RelativeAt)
{
    /// <summary>TrayKey's own networks (87 %, 64 % and 70 % measured), and the fusion of S-KEY and madmom (83 %, 65 % and 73 %).</summary>
    public static KeyCertaintyScale Fused { get; } = new(0.60, 0.40, 0.40);

    /// <summary>S-KEY alone: 80 %, 70 % and 78 % measured.</summary>
    public static KeyCertaintyScale SKeyAlone { get; } = new(0.80, 0.60, 0.70);

    public KeyCertainty Of(KeyEstimate key)
    {
        ArgumentNullException.ThrowIfNull(key);

        if (!key.IsSettled)
        {
            return KeyCertainty.Settling;
        }

        if (key.Confidence >= ConfidentAt)
        {
            return KeyCertainty.Confident;
        }

        if (key.Confidence >= FairlySureAt)
        {
            return KeyCertainty.FairlySure;
        }

        // Most of the evidence sits on the key and its relative together: say so, because for mixing
        // the two are the same Camelot number.
        return key.CamelotConfidence >= RelativeAt ? KeyCertainty.ProbablyRelative : KeyCertainty.Unsure;
    }
}

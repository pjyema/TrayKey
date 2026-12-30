// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Analysis;

namespace TrayKey.Core.Tracking;

/// <summary>Turns a <see cref="KeyEstimate"/>'s confidence into a <see cref="KeyCertainty"/>, at thresholds where the words are true for the key
/// detectors the app listens with: <see cref="Fused"/>.</summary>
/// <remarks>
/// The confidence is a share of evidence, not a probability, so what a share means was measured: each corpus was replayed through the live
/// pipeline and, per band of the confidence on display, how often the key on display was right was counted
/// (<c>docs/research/key.md</c>). For the fusion of S-KEY and madmom, pooled by time over GiantSteps+, GTZAN and FMAKv2-test, 0.6 and
/// up is right 83 % of the time, 0.4 to 0.6 about 65 %, and below 0.4 about half; when the key's own confidence is below 0.4, a Camelot
/// confidence of 0.4 or more has the key or its relative right 73 % of the time. TrayKey's own networks are right 87 %, 63 % and 67 % of the
/// time at the same thresholds, and madmom's alone (a copy without them) 82 %, 61 % and 72 % over GiantSteps+ and GTZAN, so all
/// share the scale. The chroma fallback's confidence means less still, so the UI gives it no grades at all.
/// </remarks>
public sealed record KeyCertaintyScale(double ConfidentAt, double FairlySureAt, double RelativeAt)
{
    /// <summary>TrayKey's own networks (87 %, 63 % and 67 % measured), and madmom's alone (82 %, 61 % and 72 %).</summary>
    public static KeyCertaintyScale Fused { get; } = new(0.60, 0.40, 0.40);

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

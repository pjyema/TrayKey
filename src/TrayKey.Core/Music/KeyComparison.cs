// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-FileCopyrightText: 2014 Colin Raffel
// SPDX-License-Identifier: GPL-3.0-or-later AND MIT
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Music;

/// <summary>Scoring for key estimates, for evaluation and tests.</summary>
public static class KeyComparison
{
    /// <summary>Classifies <paramref name="estimate"/> relative to <paramref name="reference"/>.</summary>
    public static KeyRelation Classify(MusicalKey reference, MusicalKey estimate)
    {
        if (reference == estimate)
        {
            return KeyRelation.Same;
        }

        if (reference.Mode == estimate.Mode)
        {
            int interval = (estimate.PitchClass - reference.PitchClass + 12) % 12;
            return interval switch
            {
                7 => KeyRelation.FifthAbove,
                5 => KeyRelation.FifthBelow,
                _ => KeyRelation.Other,
            };
        }

        if (reference.Relative == estimate)
        {
            return KeyRelation.Relative;
        }

        return reference.PitchClass == estimate.PitchClass ? KeyRelation.Parallel : KeyRelation.Other;
    }

    /// <summary>The MIREX weighted key score: 1 for correct, 0.5 for a fifth above, 0.3 for relative,
    /// 0.2 for parallel, otherwise 0.</summary>
    /// <remarks>
    /// Matches <c>mir_eval.key.weighted_score</c> with its default of counting only the ascending
    /// fifth, so numbers from here are comparable with published results - including S-KEY's own.
    /// </remarks>
    public static double MirexScore(MusicalKey reference, MusicalKey estimate) =>
        MirexScore(reference, estimate, countFifthBelow: false);

    /// <summary>The MIREX weighted key score, optionally counting a fifth below as 0.5 too: the convention S-KEY's paper and
    /// several others report (mir_eval's <c>allow_descending_fifths</c>). It reads about 0.02-0.03 higher than the default
    /// on our corpora, so a figure is only comparable with one scored the same way.</summary>
    public static double MirexScore(MusicalKey reference, MusicalKey estimate, bool countFifthBelow) =>
        Classify(reference, estimate) switch
        {
            KeyRelation.Same => 1.0,
            KeyRelation.FifthAbove => 0.5,
            KeyRelation.FifthBelow when countFifthBelow => 0.5,
            KeyRelation.Relative => 0.3,
            KeyRelation.Parallel => 0.2,
            _ => 0.0,
        };

    /// <summary>True when the estimate names the right key signature: the key itself or its relative, the same Camelot number with
    /// either letter. It separates "which notes" (S-KEY's strength) from "which tonic among them".</summary>
    public static bool HasRightKeySignature(MusicalKey reference, MusicalKey estimate) =>
        reference.CamelotNumber == estimate.CamelotNumber;

    /// <summary>The keys that mix harmonically with <paramref name="key"/> on the Camelot wheel, most
    /// commonly used first: one step up (a fifth up, the "energy boost"), one step down, and the
    /// relative major/minor.</summary>
    public static IReadOnlyList<MusicalKey> MixableWith(MusicalKey key)
    {
        int number = key.CamelotNumber;
        return
        [
            MusicalKey.FromCamelot((number % 12) + 1, key.Mode),
            MusicalKey.FromCamelot(((number + 10) % 12) + 1, key.Mode),
            key.Relative,
        ];
    }

    /// <summary>True when a DJ could mix the two keys: the same Camelot number, or adjacent numbers with the
    /// same letter. This is the error class a key display for DJs can most afford.</summary>
    public static bool IsHarmonicallyCompatible(MusicalKey a, MusicalKey b)
    {
        if (a.CamelotNumber == b.CamelotNumber)
        {
            return true;
        }

        int distance = Math.Abs(a.CamelotNumber - b.CamelotNumber);
        return a.Mode == b.Mode && (distance == 1 || distance == 11);
    }
}

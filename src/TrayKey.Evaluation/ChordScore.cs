// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-FileCopyrightText: 2014 Colin Raffel
// SPDX-License-Identifier: GPL-3.0-or-later AND MIT
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>
/// How a chord annotation was matched by another, for one track: the major-minor score (the share of the reference's scorable time
/// the chord is right, weighted chord symbol recall), the root score, and the segmentation scores. The same numbers
/// <c>mir_eval.chord.evaluate</c> gives.
/// </summary>
/// <param name="MajMin">Seconds with the right major or minor chord (or the right "no chord"), over the seconds that can be scored; 0 if none
/// can.</param>
/// <param name="Root">Seconds with the right root, over the seconds that can be scored; 0 if none can.</param>
/// <param name="OverSegmentation">1 when the estimate does not cut the reference's chords into pieces; lower the more it does.</param>
/// <param name="UnderSegmentation">1 when the estimate does not hold several of the reference's chords as one; lower the more it does.</param>
/// <param name="ReferenceSeconds">The length of the reference.</param>
/// <param name="ScoredSeconds">The seconds the major-minor score could compare: the reference's major and minor chords and its "no chord".</param>
/// <param name="MajMinSeconds">Of those, the seconds the estimate had right.</param>
/// <param name="RootScoredSeconds">The seconds the root score could compare: everything but the reference's unscored chords.</param>
/// <param name="RootSeconds">Of those, the seconds with the right root.</param>
public sealed record ChordScore(
    double MajMin,
    double Root,
    double OverSegmentation,
    double UnderSegmentation,
    double ReferenceSeconds,
    double ScoredSeconds,
    double MajMinSeconds,
    double RootScoredSeconds,
    double RootSeconds)
{
    /// <summary>The worse of the two segmentation scores (mir_eval's <c>seg</c>).</summary>
    public double Segmentation => Math.Min(OverSegmentation, UnderSegmentation);
}

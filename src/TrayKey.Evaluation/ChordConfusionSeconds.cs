// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>
/// Where an estimate's wrong chords went: the seconds, out of the reference's scorable time, that fall in each kind of mistake. A second is in
/// exactly one kind, the first that fits in the order the properties are listed.
/// </summary>
/// <param name="Parallel">The right root with the other mode (C for Cm).</param>
/// <param name="Relative">A major for its relative minor, or the reverse (C for Am).</param>
/// <param name="Fifth">A root a fifth above or below, in either mode.</param>
/// <param name="Semitone">A root a semitone above or below: the mark of a tuning problem.</param>
/// <param name="MissedChord">"No chord" where the reference has one.</param>
/// <param name="FalseChord">A chord where the reference has none.</param>
/// <param name="Other">Every other mistake.</param>
public sealed record ChordConfusionSeconds(
    double Parallel, double Relative, double Fifth, double Semitone, double MissedChord, double FalseChord, double Other)
{
    /// <summary>All the wrong seconds.</summary>
    public double Wrong => Parallel + Relative + Fifth + Semitone + MissedChord + FalseChord + Other;

    /// <summary>The sum of several tracks' confusions.</summary>
    public static ChordConfusionSeconds Sum(IEnumerable<ChordConfusionSeconds> all)
    {
        ArgumentNullException.ThrowIfNull(all);
        ChordConfusionSeconds[] each = [.. all];
        return new ChordConfusionSeconds(
            each.Sum(c => c.Parallel), each.Sum(c => c.Relative), each.Sum(c => c.Fifth), each.Sum(c => c.Semitone),
            each.Sum(c => c.MissedChord), each.Sum(c => c.FalseChord), each.Sum(c => c.Other));
    }

    /// <summary>Each kind as a share of the wrong time, in the order of the properties; all zero when nothing was wrong.</summary>
    public IReadOnlyList<double> Shares()
    {
        double wrong = Wrong;
        double[] seconds = [Parallel, Relative, Fifth, Semitone, MissedChord, FalseChord, Other];
        return [.. seconds.Select(value => wrong > 0 ? value / wrong : 0)];
    }
}

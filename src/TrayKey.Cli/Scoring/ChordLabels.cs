// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Chords;
using TrayKey.Core.Song;
using TrayKey.Evaluation;

namespace TrayKey.Cli.Scoring;

/// <summary>A song's chords as the labelled intervals a <c>.lab</c> file and the scorer read: Harte's spelling (<c>A:min</c>), <c>N</c> for no
/// chord. Times are rounded to the millisecond so that a file reads cleanly.</summary>
internal static class ChordLabels
{
    public static IReadOnlyList<LabeledInterval> Intervals(IReadOnlyList<ChordSegment> chords) =>
    [
        .. chords.Select(segment => new LabeledInterval(
            Math.Round(segment.StartSeconds, 3), Math.Round(segment.EndSeconds, 3), ChordClasses.Labels[ChordClasses.FromChord(segment.Chord)])),
    ];
}

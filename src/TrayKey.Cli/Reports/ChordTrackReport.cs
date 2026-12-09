// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Evaluation;

namespace TrayKey.Cli.Reports;

/// <summary>One track of a chord evaluation, as it is reported and as it is written to <c>--out</c>. The file's name only, never a path: reports get
/// committed. The scores and the confusion are <c>null</c> for a track with no reference.</summary>
internal sealed record ChordTrackReport(
    string Name, double DurationSeconds, ChordScore? Score, ChordConfusionSeconds? Confusion, ChordSteadinessScore Steadiness);

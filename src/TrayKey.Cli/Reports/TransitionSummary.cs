// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Cli.Reports;

/// <summary>What happened when labelled tracks were spliced back to back (<c>--transitions</c>).</summary>
internal sealed record TransitionSummary
{
    /// <summary>How many pairs were spliced, each once as a hard cut and once as a crossfade.</summary>
    public required int Pairs { get; init; }

    public required double CrossfadeSeconds { get; init; }

    /// <summary>The silence between the two tracks, when <c>--gap</c> spliced them with one. Null for back to back.</summary>
    public double? GapSeconds { get; init; }

    /// <summary>The tracks played on: a hard cut, or with <see cref="GapSeconds"/> of silence between them.</summary>
    public required TransitionModeSummary HardCut { get; init; }

    /// <summary>Null when the pairs were spliced with a gap: a pause and a crossfade do not go together.</summary>
    public TransitionModeSummary? Crossfade { get; init; }

    /// <summary>The hard cut again, with a media session announcing the new track at the cut, as the app follows one.</summary>
    public TransitionModeSummary? HardCutWithSession { get; init; }

    /// <summary>The crossfade again, with the new track announced in the middle of the fade.</summary>
    public TransitionModeSummary? CrossfadeWithSession { get; init; }

    public required IReadOnlyList<TransitionItem> Items { get; init; }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Cli.Reports;

internal sealed record TransitionItem
{
    public required string From { get; init; }
    public required string To { get; init; }
    public required string FromKey { get; init; }
    public required string ToKey { get; init; }
    public required TransitionOutcome HardCut { get; init; }
    public TransitionOutcome? Crossfade { get; init; }
    public TransitionOutcome? HardCutWithSession { get; init; }
    public TransitionOutcome? CrossfadeWithSession { get; init; }
}

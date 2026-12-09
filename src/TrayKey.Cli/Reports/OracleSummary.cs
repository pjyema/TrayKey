// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Cli.Reports;

/// <summary>How often the chroma-template detector agrees with the primary one, run alongside it with no access to the truth labels: a
/// cross-check, not an accuracy measure. <see cref="TrackCount"/> counts tracks where both settled on a key, truth or not, so it also
/// works on tempo-only datasets.</summary>
internal sealed record OracleSummary
{
    public required int TrackCount { get; init; }
    public required int AgreementCount { get; init; }
    public required double AgreementShare { get; init; }
}

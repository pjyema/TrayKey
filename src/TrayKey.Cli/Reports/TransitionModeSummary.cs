// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Cli.Reports;

internal sealed record TransitionModeSummary
{
    public required int Pairs { get; init; }

    /// <summary>Pairs where the display eventually showed the second track's key.</summary>
    public required int Recovered { get; init; }

    public required double RecoveredShare { get; init; }
    public double? MedianSecondsToNewKey { get; init; }
    public double? SlowestSecondsToNewKey { get; init; }

    /// <summary>Median time to the new key first on display, provisional or settled.</summary>
    public double? MedianSecondsToFirstShown { get; init; }

    /// <summary>Mean settled time, per pair, that a key other than the second track's was on display.</summary>
    public required double MeanWrongSeconds { get; init; }
}

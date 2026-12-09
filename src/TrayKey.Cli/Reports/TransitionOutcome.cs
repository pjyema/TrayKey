// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Cli.Reports;

internal sealed record TransitionOutcome
{
    public double? SecondsToNewKey { get; init; }
    public required double WrongSeconds { get; init; }
    public double? SecondsToFirstShown { get; init; }
}

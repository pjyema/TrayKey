// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Updates;

/// <summary>The answer of an <see cref="IUpdateChecker"/>: one of three outcomes, with the release only when there is a newer one.</summary>
public sealed record UpdateCheckResult
{
    private UpdateCheckResult(UpdateOutcome outcome, ReleaseInfo? release)
    {
        Outcome = outcome;
        Release = release;
    }

    public UpdateOutcome Outcome { get; }

    /// <summary>The newer release; <c>null</c> unless <see cref="Outcome"/> is <see cref="UpdateOutcome.NewerAvailable"/>.</summary>
    public ReleaseInfo? Release { get; }

    public static UpdateCheckResult CouldNotCheck { get; } = new(UpdateOutcome.CouldNotCheck, null);

    public static UpdateCheckResult UpToDate { get; } = new(UpdateOutcome.UpToDate, null);

    public static UpdateCheckResult Newer(ReleaseInfo release)
    {
        ArgumentNullException.ThrowIfNull(release);
        return new UpdateCheckResult(UpdateOutcome.NewerAvailable, release);
    }
}

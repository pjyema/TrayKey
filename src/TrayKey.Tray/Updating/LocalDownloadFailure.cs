// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Updates;

namespace TrayKey.Tray.Updating;

/// <summary>How <see cref="LocalUpdateDownloader"/> leaves a step it cannot finish: thrown inside it and turned into an
/// <see cref="UpdateDownload"/> at its one outer <c>catch</c>, so the steps stay straight-line code and the outcome is named where the cause is
/// known.</summary>
internal sealed class LocalDownloadFailure(DownloadOutcome outcome) : Exception($"The copy ended as {outcome}.")
{
    public DownloadOutcome Outcome { get; } = outcome;
}

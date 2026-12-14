// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Updates;

namespace TrayKey.Updates;

/// <summary>How <see cref="UpdateDownloader"/> leaves a step it cannot finish: thrown inside it, turned into an <see cref="UpdateDownload"/> at its
/// one outer <c>catch</c>, so the steps stay straight-line code and the outcome is named where the cause is known (a file error and a network
/// error can both be an <see cref="IOException"/>).</summary>
internal sealed class DownloadFailure(DownloadOutcome outcome) : Exception($"The download ended as {outcome}.")
{
    public DownloadOutcome Outcome { get; } = outcome;
}

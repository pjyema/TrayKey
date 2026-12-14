// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Updates;

/// <summary>What fetching an update's setup program came to.</summary>
public enum DownloadOutcome
{
    /// <summary>The file is on disk and its SHA-256 matched what the release published.</summary>
    Ready,

    /// <summary>The person (or the program closing) cancelled; nothing is left on disk.</summary>
    Cancelled,

    /// <summary>The release has no setup program to download.</summary>
    NoInstaller,

    /// <summary>The connection failed, stalled, was redirected somewhere not allowed, or the file was not the size the release says.</summary>
    NetworkFailed,

    /// <summary>The release has no <c>SHA256SUMS.txt</c>, or it has no line for the setup program: nothing unchecked is ever run.</summary>
    ChecksumMissing,

    /// <summary>The downloaded file did not hash to the published value; it was deleted.</summary>
    ChecksumMismatch,

    /// <summary>The file could not be written: no space, no permission, or the folder is gone.</summary>
    DiskFailed,
}

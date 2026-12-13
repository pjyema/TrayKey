// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Updates;

/// <summary>Fetches the setup program of a release and checks it. Like <see cref="IUpdateChecker"/>, the only implementation is in the optional
/// <c>TrayKey.Updates</c> assembly, so the network code stays in one place the tray does not reference.</summary>
public interface IUpdateDownloader
{
    /// <summary>Downloads <paramref name="release"/>'s setup program into <paramref name="folder"/> and returns it only once its SHA-256
    /// matches what the release published. <paramref name="progress"/> is told how many bytes have arrived. Any failure, cancellation
    /// included, is an outcome: this does not throw, and leaves no partial file behind.</summary>
    Task<UpdateDownload> DownloadAsync(ReleaseInfo release, string folder, IProgress<DownloadProgress> progress,
        CancellationToken cancellationToken);
}

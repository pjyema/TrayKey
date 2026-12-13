// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Updates;

/// <summary>The answer of an <see cref="IUpdateDownloader"/>: an outcome, and the file with its hash and version only when it is
/// <see cref="DownloadOutcome.Ready"/>.</summary>
public sealed record UpdateDownload
{
    private UpdateDownload(DownloadOutcome outcome, string? installerPath, string? sha256, string? version)
    {
        Outcome = outcome;
        InstallerPath = installerPath;
        Sha256 = sha256;
        Version = version;
    }

    public DownloadOutcome Outcome { get; }

    /// <summary>The verified setup program on disk; <c>null</c> unless <see cref="Outcome"/> is <see cref="DownloadOutcome.Ready"/>.</summary>
    public string? InstallerPath { get; }

    /// <summary>The file's SHA-256 as 64 lowercase hex digits; <c>null</c> unless ready.</summary>
    public string? Sha256 { get; }

    /// <summary>The version of the release it came from (<c>1.5.0</c>); <c>null</c> unless ready.</summary>
    public string? Version { get; }

    public static UpdateDownload Ready(string installerPath, string sha256, string version)
    {
        ArgumentException.ThrowIfNullOrEmpty(installerPath);
        ArgumentException.ThrowIfNullOrEmpty(sha256);
        ArgumentException.ThrowIfNullOrEmpty(version);
        return new UpdateDownload(DownloadOutcome.Ready, installerPath, sha256, version);
    }

    /// <summary>A download that did not come to a file. <paramref name="outcome"/> must not be <see cref="DownloadOutcome.Ready"/>.</summary>
    public static UpdateDownload Failed(DownloadOutcome outcome)
    {
        if (outcome == DownloadOutcome.Ready)
        {
            throw new ArgumentException("A ready download needs its file; use Ready.", nameof(outcome));
        }

        return new UpdateDownload(outcome, null, null, null);
    }
}

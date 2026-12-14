// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Security.Cryptography;

namespace TrayKey.Tray.Tests;

/// <summary>A downloader that answers as the test says and, when it succeeds, writes a real file with the right hash into the folder it was given,
/// the way the real one leaves a verified setup program.</summary>
internal sealed class FakeUpdateDownloader : IUpdateDownloader
{
    public const string Content = "pretend setup program";

    public int Calls { get; private set; }

    public CancellationToken Token { get; private set; }

    public string? Folder { get; private set; }

    /// <summary>What to do instead of succeeding, when set.</summary>
    public Func<IProgress<DownloadProgress>, CancellationToken, Task<UpdateDownload?>>? Instead { get; set; }

    /// <summary>Changes the file after it was verified, as an attacker or a faulty disk could, before the hand-off looks at it.</summary>
    public Action<string>? Tamper { get; set; }

    public async Task<UpdateDownload> DownloadAsync(
        ReleaseInfo release, string folder, IProgress<DownloadProgress> progress, CancellationToken cancellationToken)
    {
        Calls++;
        Token = cancellationToken;
        Folder = folder;
        if (Instead is { } instead)
        {
            return (await instead(progress, cancellationToken))!;
        }

        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, $"TrayKey-{release.Version}-setup.exe");
        await File.WriteAllTextAsync(path, Content, cancellationToken);
        progress.Report(new DownloadProgress(Content.Length / 2, Content.Length));
        progress.Report(new DownloadProgress(Content.Length, Content.Length));
        string hash = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Content)));
        Tamper?.Invoke(path);
        return UpdateDownload.Ready(path, hash, release.Version);
    }
}

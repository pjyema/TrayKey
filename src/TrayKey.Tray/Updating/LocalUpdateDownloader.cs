// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Security.Cryptography;
using System.Text;
using TrayKey.Core.Updates;

namespace TrayKey.Tray.Updating;

/// <summary>Copies a setup program out of a folder of release files into the updates folder and refuses it unless it hashes to what the folder's
/// <c>SHA256SUMS.txt</c> lists, as the real downloader does with a download. It is the other half of <see cref="LocalUpdateChecker"/>, for a beta
/// build started with <c>--update-from</c>: it reads and writes files and never the network. Like the real one it never throws, and leaves no
/// partial file behind.</summary>
internal sealed class LocalUpdateDownloader : IUpdateDownloader
{
    /// <summary>Four lines of sums are about 300 bytes; a list this long is not one.</summary>
    private const int MaximumChecksumBytes = 4096;

    private const int ChunkBytes = 80 * 1024;

    private readonly string sourceFolder;
    private readonly TimeSpan pause;

    /// <param name="sourceFolder">Where the release files are.</param>
    /// <param name="pause">How long to wait after each chunk. A copy from a disk is over in a blink, which leaves no time to see the bar or
    /// to press Cancel; the app's default stretches a setup of 53 MB to a few seconds, and a test says zero.</param>
    public LocalUpdateDownloader(string sourceFolder, TimeSpan? pause = null)
    {
        this.sourceFolder = sourceFolder;
        this.pause = pause ?? TimeSpan.FromMilliseconds(10);
    }

    public async Task<UpdateDownload> DownloadAsync(
        ReleaseInfo release, string folder, IProgress<DownloadProgress> progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(release);
        ArgumentNullException.ThrowIfNull(progress);

        string? partialPath = null;
        try
        {
            if (release.Installer is not { } installer
                || !SemanticVersion.TryParse(release.Version, out SemanticVersion? parsed)
                || parsed.ToString() != release.Version
                || installer.Name != LocalUpdateChecker.SetupNameOf(release.Version))
            {
                return UpdateDownload.Failed(DownloadOutcome.NoInstaller);
            }

            if (release.Checksums is null)
            {
                return UpdateDownload.Failed(DownloadOutcome.ChecksumMissing);
            }

            string expected = ReadExpectedHash(installer.Name);
            string directory = Directory.CreateDirectory(Path.GetFullPath(folder)).FullName;
            partialPath = Path.Combine(directory, installer.Name + ".partial");
            string actual = await CopyAsync(Path.Combine(sourceFolder, installer.Name), partialPath, installer.Size, progress, cancellationToken)
                .ConfigureAwait(false);
            if (!string.Equals(actual, expected, StringComparison.Ordinal))
            {
                return UpdateDownload.Failed(DownloadOutcome.ChecksumMismatch);
            }

            string installerPath = Path.Combine(directory, installer.Name);
            File.Move(partialPath, installerPath, overwrite: true);
            partialPath = null;
            return UpdateDownload.Ready(installerPath, actual, release.Version);
        }
        catch (LocalDownloadFailure failure)
        {
            return UpdateDownload.Failed(failure.Outcome);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return UpdateDownload.Failed(DownloadOutcome.Cancelled);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // The updates folder could not be made or written: the same answer the real downloader gives for a disk that would not take the file.
            return UpdateDownload.Failed(DownloadOutcome.DiskFailed);
        }
        finally
        {
            DeleteQuietly(partialPath);
        }
    }

    /// <summary>The hash the folder's sums list for <paramref name="setupName"/>, or the reason there is none.</summary>
    private string ReadExpectedHash(string setupName)
    {
        string text;
        try
        {
            string path = Path.Combine(sourceFolder, LocalUpdateChecker.ChecksumsName);
            if (!File.Exists(path) || new FileInfo(path).Length > MaximumChecksumBytes)
            {
                throw new LocalDownloadFailure(DownloadOutcome.ChecksumMissing);
            }

            text = Encoding.UTF8.GetString(File.ReadAllBytes(path));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new LocalDownloadFailure(DownloadOutcome.ChecksumMissing);
        }

        return ChecksumList.TryFind(text, setupName, out string expected)
            ? expected
            : throw new LocalDownloadFailure(DownloadOutcome.ChecksumMissing);
    }

    /// <summary>Copies the setup chunk by chunk, hashing what is written, and returns the hash once the copy is as long as the release
    /// says.</summary>
    private async Task<string> CopyAsync(
        string sourcePath, string partialPath, long expectedBytes, IProgress<DownloadProgress> progress, CancellationToken cancellationToken)
    {
        FileStream source;
        try
        {
            source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, ChunkBytes, useAsync: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The setup the folder was said to hold is not readable: what a connection that dropped is to the real one.
            throw new LocalDownloadFailure(DownloadOutcome.NetworkFailed);
        }

        await using (source.ConfigureAwait(false))
        {
            if (source.Length != expectedBytes)
            {
                throw new LocalDownloadFailure(DownloadOutcome.NetworkFailed);
            }

            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[ChunkBytes];
            long received = 0;
            progress.Report(new DownloadProgress(0, expectedBytes));
            var target = new FileStream(partialPath, FileMode.Create, FileAccess.Write, FileShare.None, ChunkBytes, useAsync: true);
            await using (target.ConfigureAwait(false))
            {
                int read;
                while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    hash.AppendData(buffer, 0, read);
                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    received += read;
                    progress.Report(new DownloadProgress(received, expectedBytes));
                    if (pause > TimeSpan.Zero)
                    {
                        await Task.Delay(pause, cancellationToken).ConfigureAwait(false);
                    }
                }
            }

            return received == expectedBytes
                ? Convert.ToHexStringLower(hash.GetHashAndReset())
                : throw new LocalDownloadFailure(DownloadOutcome.NetworkFailed);
        }
    }

    private static void DeleteQuietly(string? path)
    {
        if (path is null)
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A leftover .partial is cleared with the updates folder at the next start.
        }
    }
}

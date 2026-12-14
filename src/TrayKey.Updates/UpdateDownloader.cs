// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using TrayKey.Core.Updates;

namespace TrayKey.Updates;

/// <summary>Fetches a release's setup program and refuses to hand it over unless it is exactly what the release published. It runs only when the
/// person has chosen to install, and it sends what the checker sends and nothing more: a <c>User-Agent</c> of the app's name and version, no
/// credentials, no cookies. Every address it requests is built from the release's tag or is one of the few hosts GitHub serves release files from
/// (<see cref="ReleaseLinks.IsAssetRedirect"/>), and it follows the redirects itself, a few at most, looking at each one. It never throws:
/// whatever goes wrong is an <see cref="UpdateDownload"/> with an outcome, and no partial file is left behind.</summary>
public sealed class UpdateDownloader : IUpdateDownloader
{
    /// <summary>Whatever the release says, the setup is nowhere near this big (it is about 53 MB); a reply that goes on is not it.</summary>
    internal const long MaximumInstallerBytes = 256L * 1024 * 1024;

    /// <summary><c>SHA256SUMS.txt</c> has a line per release file; four lines are about 300 bytes.</summary>
    internal const int MaximumChecksumBytes = 4096;

    /// <summary>GitHub answers a release download with one redirect to the asset host; three leaves room for a hop it adds without letting a
    /// loop run.</summary>
    internal const int MaximumRedirects = 3;

    internal static readonly TimeSpan HeaderTimeout = TimeSpan.FromSeconds(15);

    /// <summary>How long a download may go without one byte arriving. The whole download has no limit: a slow line finishes, and the person
    /// can cancel at any time.</summary>
    internal static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(30);

    private const string ProductName = "TrayKey";

    private const int ChunkBytes = 80 * 1024;

    private readonly Func<HttpMessageHandler> makeHandler;
    private readonly bool disposeHandler;
    private readonly string? version;
    private readonly TimeSpan headerTimeout;
    private readonly TimeSpan stallTimeout;
    private readonly long maximumInstallerBytes;

    /// <summary>The downloader the tray loads. <paramref name="currentVersion"/> is the running app's version, which goes into the
    /// <c>User-Agent</c> as the checker's does; one that is not a version leaves the name alone.</summary>
    public UpdateDownloader(string currentVersion)
        : this(UpdateChecker.MakeHandler, disposeHandler: true, currentVersion, HeaderTimeout, StallTimeout, MaximumInstallerBytes)
    {
    }

    /// <summary>For a test: the handler answers in place of GitHub, and the limits can be short.</summary>
    internal UpdateDownloader(Func<HttpMessageHandler> makeHandler, bool disposeHandler, string? currentVersion, TimeSpan headerTimeout,
        TimeSpan stallTimeout, long maximumInstallerBytes)
    {
        this.makeHandler = makeHandler;
        this.disposeHandler = disposeHandler;
        version = SemanticVersion.TryParse(currentVersion, out SemanticVersion? parsed) ? parsed.ToString() : null;
        this.headerTimeout = headerTimeout;
        this.stallTimeout = stallTimeout;
        this.maximumInstallerBytes = maximumInstallerBytes;
    }

    public async Task<UpdateDownload> DownloadAsync(ReleaseInfo release, string folder, IProgress<DownloadProgress> progress,
        CancellationToken cancellationToken)
    {
        // A null here is a mistake in the caller, not something the network or the disk did, so it is the one thing that is not an outcome.
        ArgumentNullException.ThrowIfNull(release);
        ArgumentNullException.ThrowIfNull(progress);

        string? partialPath = null;
        try
        {
            ReleaseAsset installer = Plan(release, out ReleaseAsset checksums, out string installerName);
            string directory = PrepareFolder(folder);
            partialPath = Path.Combine(directory, installerName + ".partial");

            using var client = new HttpClient(makeHandler(), disposeHandler) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
            string expected = await ReadExpectedHashAsync(client, checksums, installer, cancellationToken).ConfigureAwait(false);
            string actual = await DownloadInstallerAsync(client, installer, partialPath, progress, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(actual, expected, StringComparison.Ordinal))
            {
                throw new DownloadFailure(DownloadOutcome.ChecksumMismatch);
            }

            string installerPath = Path.Combine(directory, installerName);
            try
            {
                File.Move(partialPath, installerPath, overwrite: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                throw new DownloadFailure(DownloadOutcome.DiskFailed);
            }

            partialPath = null;
            return UpdateDownload.Ready(installerPath, actual, release.Version);
        }
        catch (DownloadFailure failure)
        {
            return UpdateDownload.Failed(failure.Outcome);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return UpdateDownload.Failed(DownloadOutcome.Cancelled);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Offline, a refused or reset connection, a timeout, a certificate or proxy trouble: the download stopped.
            return UpdateDownload.Failed(DownloadOutcome.NetworkFailed);
        }
        finally
        {
            DeleteQuietly(partialPath);
        }
    }

    /// <summary>The setup and the checksum list to fetch, or the reason there is nothing safe to fetch. The file's name is built from the version
    /// here, so nothing a reply said can put a file anywhere but in the folder it was given.</summary>
    private ReleaseAsset Plan(ReleaseInfo release, out ReleaseAsset checksums, out string installerName)
    {
        checksums = null!;
        installerName = string.Empty;
        if (release.Installer is not { } installer
            || !SemanticVersion.TryParse(release.Version, out SemanticVersion? parsed)
            || parsed.ToString() != release.Version
            || installer.Name != $"TrayKey-{release.Version}-setup.exe")
        {
            throw new DownloadFailure(DownloadOutcome.NoInstaller);
        }

        if (release.Checksums is not { } sums)
        {
            throw new DownloadFailure(DownloadOutcome.ChecksumMissing);
        }

        if (!ReleaseLinks.IsReleaseDownload(installer.DownloadUrl)
            || !ReleaseLinks.IsReleaseDownload(sums.DownloadUrl)
            || installer.Size <= 0
            || installer.Size > maximumInstallerBytes)
        {
            throw new DownloadFailure(DownloadOutcome.NetworkFailed);
        }

        checksums = sums;
        installerName = installer.Name;
        return installer;
    }

    private static string PrepareFolder(string folder)
    {
        try
        {
            string directory = Path.GetFullPath(folder);
            Directory.CreateDirectory(directory);
            return directory;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new DownloadFailure(DownloadOutcome.DiskFailed);
        }
    }

    /// <summary>The hash <c>SHA256SUMS.txt</c> lists for the setup, which must also be the one GitHub's reply listed when it listed one. This is
    /// settled before the setup is fetched, so a list that disagrees with itself costs a few hundred bytes and not 53 MB.</summary>
    private async Task<string> ReadExpectedHashAsync(HttpClient client, ReleaseAsset checksums, ReleaseAsset installer,
        CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await OpenAsync(client, checksums.DownloadUrl, cancellationToken).ConfigureAwait(false);
        if (response.Content.Headers.ContentLength > MaximumChecksumBytes)
        {
            throw new DownloadFailure(DownloadOutcome.NetworkFailed);
        }

        await using Stream body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var received = new MemoryStream();
        await PumpAsync(body, MaximumChecksumBytes, chunk =>
        {
            received.Write(chunk.Span);
            return ValueTask.CompletedTask;
        }, cancellationToken).ConfigureAwait(false);

        if (!ChecksumList.TryFind(Encoding.UTF8.GetString(received.ToArray()), installer.Name, out string expected))
        {
            throw new DownloadFailure(DownloadOutcome.ChecksumMissing);
        }

        if (installer.Sha256 is { } published && !string.Equals(published, expected, StringComparison.OrdinalIgnoreCase))
        {
            throw new DownloadFailure(DownloadOutcome.ChecksumMismatch);
        }

        return expected;
    }

    /// <summary>Streams the setup to <paramref name="partialPath"/>, hashing it as it is written, and returns the hash once the file holds exactly
    /// the size the release states. The file is closed when this returns; the caller renames it only if the hash is the right one.</summary>
    private async Task<string> DownloadInstallerAsync(HttpClient client, ReleaseAsset installer, string partialPath,
        IProgress<DownloadProgress> progress, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await OpenAsync(client, installer.DownloadUrl, cancellationToken).ConfigureAwait(false);
        if (response.Content.Headers.ContentLength is { } length && length != installer.Size)
        {
            throw new DownloadFailure(DownloadOutcome.NetworkFailed);
        }

        await using Stream body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long received = 0;
        await using (FileStream file = CreateFile(partialPath))
        {
            long total = await PumpAsync(body, installer.Size, async chunk =>
            {
                hash.AppendData(chunk.Span);
                await WriteAsync(file, chunk, cancellationToken).ConfigureAwait(false);
                received += chunk.Length;
                progress.Report(new DownloadProgress(received, installer.Size));
            }, cancellationToken).ConfigureAwait(false);

            if (total != installer.Size)
            {
                throw new DownloadFailure(DownloadOutcome.NetworkFailed);
            }

            await FlushAsync(file, cancellationToken).ConfigureAwait(false);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>Reads <paramref name="body"/> to its end, giving each chunk to <paramref name="sink"/>, and returns how many bytes there were. It
    /// stops with a network failure at the first byte past <paramref name="limit"/> and when no byte comes for the stall limit; the clock is
    /// stopped while the sink works, so a slow disk is not a stalled line.</summary>
    private async Task<long> PumpAsync(Stream body, long limit, Func<ReadOnlyMemory<byte>, ValueTask> sink, CancellationToken cancellationToken)
    {
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        byte[] buffer = new byte[ChunkBytes];
        long total = 0;
        while (true)
        {
            stall.CancelAfter(stallTimeout);
            int read = await body.ReadAsync(buffer, stall.Token).ConfigureAwait(false);
            stall.CancelAfter(System.Threading.Timeout.InfiniteTimeSpan);
            if (read == 0)
            {
                return total;
            }

            if (total + read > limit)
            {
                throw new DownloadFailure(DownloadOutcome.NetworkFailed);
            }

            total += read;
            await sink(buffer.AsMemory(0, read)).ConfigureAwait(false);
        }
    }

    /// <summary>The 200 response for <paramref name="first"/>, headers read and body not, after following GitHub's redirects by hand. A hop goes
    /// on only to one of the pinned asset hosts or back to the same release file; anything else, a fourth redirect, or an answer that is not 200
    /// ends the download. Nothing that identifies the person is sent on any hop.</summary>
    private async Task<HttpResponseMessage> OpenAsync(HttpClient client, Uri first, CancellationToken cancellationToken)
    {
        Uri current = first;
        for (int redirects = 0; ; redirects++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue(ProductName, version));

            HttpResponseMessage response;
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                limit.CancelAfter(headerTimeout);
                response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
            }

            if (response.StatusCode == HttpStatusCode.OK)
            {
                return response;
            }

            using (response)
            {
                if (!IsRedirect(response.StatusCode)
                    || redirects == MaximumRedirects
                    || response.Headers.Location is not { } location
                    || Resolve(current, location) is not { } next
                    || !(ReleaseLinks.IsAssetRedirect(next) || IsSameReleaseFile(next, first)))
                {
                    throw new DownloadFailure(DownloadOutcome.NetworkFailed);
                }

                current = next;
            }
        }
    }

    private static bool IsRedirect(HttpStatusCode status) =>
        status is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
            or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;

    private static Uri? Resolve(Uri current, Uri location) =>
        location.IsAbsoluteUri ? location : Uri.TryCreate(current, location, out Uri? next) ? next : null;

    /// <summary>GitHub may send a download back to the release page's own address; it may not send it to another file of the release.</summary>
    private static bool IsSameReleaseFile(Uri next, Uri first) =>
        ReleaseLinks.IsReleaseDownload(next) && string.Equals(next.AbsolutePath, first.AbsolutePath, StringComparison.Ordinal);

    private static FileStream CreateFile(string path)
    {
        try
        {
            return new FileStream(path, new FileStreamOptions
            {
                Mode = FileMode.Create,
                Access = FileAccess.Write,
                Share = FileShare.None,
                Options = FileOptions.Asynchronous,
            });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new DownloadFailure(DownloadOutcome.DiskFailed);
        }
    }

    private static async ValueTask WriteAsync(FileStream file, ReadOnlyMemory<byte> chunk, CancellationToken cancellationToken)
    {
        try
        {
            await file.WriteAsync(chunk, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new DownloadFailure(DownloadOutcome.DiskFailed);
        }
    }

    private static async ValueTask FlushAsync(FileStream file, CancellationToken cancellationToken)
    {
        try
        {
            await file.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new DownloadFailure(DownloadOutcome.DiskFailed);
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
            // Nothing more can be done about a file that cannot be removed; the updates folder is cleared at the next start.
        }
    }
}

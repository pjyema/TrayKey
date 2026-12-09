// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Net;
using System.Net.Http.Headers;
using System.Security.Authentication;
using TrayKey.Core.Updates;

namespace TrayKey.Updates;

/// <summary>Asks GitHub for the repository's latest release (one HTTPS GET; GitHub leaves drafts and prereleases out of it) and says whether it is
/// newer than the running app. This is the only code of the app that touches the network, and it sends nothing about the person or the PC: no
/// credentials, no cookies, no identifier, and a User-Agent that is the app's name and version and nothing else. It never throws: whatever goes
/// wrong (no connection, a timeout, a refusal, a reply too big or not a release) is <see cref="UpdateCheckResult.CouldNotCheck"/>.</summary>
public sealed class UpdateChecker : IUpdateChecker
{
    /// <summary>The release's JSON is a few kilobytes; a reply past this is not one.</summary>
    internal const int MaximumResponseBytes = 256 * 1024;

    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    internal static readonly Uri LatestReleaseUrl =
        new($"https://api.github.com/repos/{ReleaseLinks.Owner}/{ReleaseLinks.Repository}/releases/latest");

    private const string ProductName = "TrayKey";

    private readonly Func<HttpMessageHandler> makeHandler;
    private readonly bool disposeHandler;

    /// <summary>The checker the tray loads: its own handler for each check, closed after it, so no connection stays open between two.</summary>
    public UpdateChecker()
        : this(MakeHandler, disposeHandler: true)
    {
    }

    /// <summary>For a test: the handler answers in place of GitHub.</summary>
    internal UpdateChecker(Func<HttpMessageHandler> makeHandler, bool disposeHandler)
    {
        this.makeHandler = makeHandler;
        this.disposeHandler = disposeHandler;
    }

    public async Task<UpdateCheckResult> CheckAsync(string currentVersion, CancellationToken cancellationToken)
    {
        try
        {
            if (!SemanticVersion.TryParse(currentVersion, out SemanticVersion? current))
            {
                return UpdateCheckResult.CouldNotCheck;
            }

            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(Timeout);
            byte[]? body = await FetchAsync(current, limit.Token).ConfigureAwait(false);
            if (body is null || !LatestRelease.TryParse(body, out ParsedRelease? latest))
            {
                return UpdateCheckResult.CouldNotCheck;
            }

            return latest.Version.IsNewerThan(current) ? UpdateCheckResult.Newer(latest.Info) : UpdateCheckResult.UpToDate;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Offline, a timeout, a cancelled wait, a certificate or proxy trouble, a reply in a shape nobody expected: all "could not check".
            return UpdateCheckResult.CouldNotCheck;
        }
    }

    internal static SocketsHttpHandler MakeHandler() => new()
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        Credentials = null,
        PreAuthenticate = false,
        ConnectTimeout = Timeout,
        SslOptions = { EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13 },
    };

    /// <summary>The response's bytes if GitHub said 200 and the reply is no larger than <see cref="MaximumResponseBytes"/>, else
    /// <c>null</c>.</summary>
    private async Task<byte[]?> FetchAsync(SemanticVersion current, CancellationToken cancellationToken)
    {
        using var client = new HttpClient(makeHandler(), disposeHandler) { Timeout = Timeout };
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseUrl);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue(ProductName, current.ToString()));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

        using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentLength > MaximumResponseBytes)
        {
            return null;
        }

        await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var received = new MemoryStream();
        byte[] chunk = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (received.Length + read > MaximumResponseBytes)
            {
                return null;
            }

            received.Write(chunk, 0, read);
        }

        return received.ToArray();
    }
}

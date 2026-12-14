// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Net;
using System.Security.Cryptography;

namespace TrayKey.Tests;

/// <summary>GitHub's side of a release download, as the real one answered when it was looked at: the setup and <c>SHA256SUMS.txt</c> are each a
/// <c>302</c> from github.com to a signed address on the asset host, which answers <c>200</c>. A test changes a route, or the hashes, to make
/// the answer it wants to see the downloader refuse; nothing here reaches the network.</summary>
internal sealed class FakeReleaseServer
{
    public const string Tag = "v1.5.0";

    public const string Version = "1.5.0";

    public const string InstallerName = "TrayKey-1.5.0-setup.exe";

    public static readonly Uri InstallerUrl = ReleaseLinks.DownloadFor(Tag, InstallerName)!;

    public static readonly Uri SumsUrl = ReleaseLinks.DownloadFor(Tag, "SHA256SUMS.txt")!;

    private const string AssetFolder = "https://release-assets.githubusercontent.com/github-production-release-asset/1/";

    public static readonly Uri InstallerAsset = new(AssetFolder + "setup?sp=r&sig=a%2Fb%3D");

    public static readonly Uri SumsAsset = new(AssetFolder + "sums?sp=r&sig=c%2Fd%3D");

    public FakeReleaseServer()
    {
        Setup = new byte[300_000];
        new Random(7).NextBytes(Setup);
        Sums = $"{Hex(Setup)}  {InstallerName}\n{new string('a', 64)}  TrayKey-1.5.0-win-x64.zip\n";
        Handler = new FakeGitHubHandler(Answer);
        Routes[InstallerUrl] = () => Redirect(InstallerAsset);
        Routes[InstallerAsset] = () => Stream(Setup);
        Routes[SumsUrl] = () => Redirect(SumsAsset);
        Routes[SumsAsset] = () => Bytes(System.Text.Encoding.UTF8.GetBytes(Sums));
    }

    public byte[] Setup { get; }

    public string Sums { get; set; }

    public FakeGitHubHandler Handler { get; }

    public Dictionary<Uri, Func<HttpResponseMessage>> Routes { get; } = [];

    /// <summary>The release the checker would have found: the setup and the sums as assets, with the digest GitHub's reply may have given.</summary>
    public ReleaseInfo Release(string? digest = null, long? size = null) => new(
        Version,
        ReleaseLinks.PageFor(Tag)!,
        string.Empty,
        new ReleaseAsset(InstallerName, InstallerUrl, size ?? Setup.Length, digest),
        new ReleaseAsset("SHA256SUMS.txt", SumsUrl, Sums.Length));

    public static string Hex(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    public static HttpResponseMessage Redirect(Uri location, HttpStatusCode status = HttpStatusCode.Found)
    {
        var response = new HttpResponseMessage(status);
        response.Headers.Location = location;
        return response;
    }

    public static HttpResponseMessage Redirect(string location) => Redirect(new Uri(location, UriKind.RelativeOrAbsolute));

    public static HttpResponseMessage Bytes(byte[] content) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };

    /// <summary>A <c>200</c> whose body arrives in pieces and whose length is not announced.</summary>
    public static HttpResponseMessage Stream(byte[] content, bool stallWhenDone = false) =>
        new(HttpStatusCode.OK) { Content = new StreamContent(new ChunkedStream(content, 50_000, stallWhenDone)) };

    private Task<HttpResponseMessage> Answer(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(Routes.TryGetValue(request.RequestUri!, out Func<HttpResponseMessage>? make)
            ? make()
            : new HttpResponseMessage(HttpStatusCode.NotFound));
}

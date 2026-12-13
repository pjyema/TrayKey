// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.RegularExpressions;

namespace TrayKey.Core.Updates;

/// <summary>The addresses on GitHub that a release has, and the test of whether an address is one of them. A page the app opens is built from a
/// release's tag or checked against this: an address read out of a response is never trusted by itself.</summary>
public static partial class ReleaseLinks
{
    public const string Owner = "pjyema";

    public const string Repository = "TrayKey";

    private const string Host = "github.com";

    private const int LongestName = 64;

    /// <summary>The hosts GitHub serves a release's files from after a redirect: <c>release-assets.githubusercontent.com</c> (seen in use) and
    /// <c>objects.githubusercontent.com</c> (the one it used before). If GitHub moves the files again, a download fails safe instead of
    /// following a host nobody checked.</summary>
    public static IReadOnlyList<string> AssetHosts { get; } = ["release-assets.githubusercontent.com", "objects.githubusercontent.com"];

    /// <summary>The page of the release tagged <paramref name="tag"/>, or <c>null</c> when the tag is not a plain one (letters, digits and
    /// <c>. _ + -</c>).</summary>
    public static Uri? PageFor(string? tag) =>
        IsPlainName(tag) ? new Uri($"https://{Host}/{Owner}/{Repository}/releases/tag/{tag}") : null;

    /// <summary>The address of <paramref name="name"/> among the files of the release tagged <paramref name="tag"/>, or <c>null</c> when either
    /// is not a plain one.</summary>
    public static Uri? DownloadFor(string? tag, string? name) =>
        IsPlainName(tag) && IsPlainName(name) ? new Uri($"https://{Host}/{Owner}/{Repository}/releases/download/{tag}/{name}") : null;

    /// <summary>Whether <paramref name="address"/> is a page under this repository's releases: https, github.com on its usual port, nothing
    /// that names a user or carries a query or a fragment, and a path of the two forms a release has.</summary>
    public static bool IsReleasePage(Uri? address) =>
        address is not null && IsPlainAddress(address) && PagePath().IsMatch(address.AbsolutePath);

    /// <summary>Whether <paramref name="address"/> is a file of one of this repository's releases, in the same plain form.</summary>
    public static bool IsReleaseDownload(Uri? address) =>
        address is not null && IsPlainAddress(address) && DownloadPath().IsMatch(address.AbsolutePath);

    /// <summary>Whether <paramref name="address"/> is where GitHub may send a release download on to: https, one of <see cref="AssetHosts"/> on
    /// its usual port, no user info and no fragment. Unlike every other address here it may carry a query, because the signed address GitHub
    /// redirects to is one; a query on github.com itself is still refused by <see cref="IsReleaseDownload"/>.</summary>
    public static bool IsAssetRedirect(Uri? address) =>
        address is not null
        && address.IsAbsoluteUri
        && address.Scheme == Uri.UriSchemeHttps
        && AssetHosts.Contains(address.Host, StringComparer.OrdinalIgnoreCase)
        && address.IsDefaultPort
        && address.UserInfo.Length == 0
        && address.Fragment.Length == 0;

    private static bool IsPlainAddress(Uri address) =>
        address.IsAbsoluteUri
        && address.Scheme == Uri.UriSchemeHttps
        && string.Equals(address.Host, Host, StringComparison.OrdinalIgnoreCase)
        && address.IsDefaultPort
        && address.UserInfo.Length == 0
        && address.Query.Length == 0
        && address.Fragment.Length == 0;

    private static bool IsPlainName(string? text) => text is { Length: > 0 and <= LongestName } && PlainName().IsMatch(text);

    // Owner and repository are fixed, so the patterns spell them out and the check is one look at the path.
    [GeneratedRegex(@"^/pjyema/TrayKey/releases(?:/tag/[0-9A-Za-z._+-]{1,64})?$", RegexOptions.CultureInvariant)]
    private static partial Regex PagePath();

    [GeneratedRegex(@"^/pjyema/TrayKey/releases/download/[0-9A-Za-z._+-]{1,64}/[0-9A-Za-z._+-]{1,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex DownloadPath();

    [GeneratedRegex(@"^[0-9A-Za-z._+-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex PlainName();
}

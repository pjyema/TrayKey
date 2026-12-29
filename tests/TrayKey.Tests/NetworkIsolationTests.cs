// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.RegularExpressions;

namespace TrayKey.Tests;

/// <summary>The promise that the app cannot reach the network, kept by the code: outside <c>src/TrayKey.Updates</c> (the optional checker, which
/// the portable ZIP leaves out) no source file names a networking API, and no native import is a networking library. A change that needs the network
/// anywhere else fails here and has to be argued for, not slipped in.</summary>
public partial class NetworkIsolationTests
{
    private static string Root()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "TrayKey.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("The repository root (TrayKey.slnx) is above the test's folder.");
    }

    /// <summary>Every source and project file under <c>src</c> that is not the update checker's own, not a build output.</summary>
    private static IEnumerable<string> ShippedFiles()
    {
        string source = Path.Combine(Root(), "src");
        string updates = Path.Combine(source, "TrayKey.Updates") + Path.DirectorySeparatorChar;
        return Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories)
            .Where(path => path.EndsWith(".cs", StringComparison.Ordinal) || path.EndsWith(".csproj", StringComparison.Ordinal))
            .Where(path => !path.StartsWith(updates, StringComparison.OrdinalIgnoreCase))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
    }

    // The namespace says it all (Http, Sockets, WebSockets, Security, NetworkInformation, Dns); the rest are the types a program could use without
    // naming it. Matched against code only: a comment or a string may say "socket" (the self-test's report does).
    [GeneratedRegex(
        @"\bSystem\.Net\b|\b(HttpClient|HttpMessageHandler|SocketsHttpHandler|WebClient|WebRequest|HttpWebRequest|TcpClient|TcpListener|UdpClient|" +
        @"Socket|NetworkStream|SslStream|ClientWebSocket|Dns|IPAddress)\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex NetworkType();

    // The system libraries that make a connection or fetch a file, named in a native import (a string, so matched on the raw line).
    [GeneratedRegex(
        @"""(winhttp|wininet|ws2_32|wsock32|urlmon|dnsapi|mswsock|webservices)(\.dll)?""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NetworkLibrary();

    [GeneratedRegex(@"""(?:[^""\\]|\\.)*""", RegexOptions.CultureInvariant)]
    private static partial Regex StringLiteral();

    [Fact]
    public void OutsideTheUpdateChecker_NoSourceFileNamesANetworkingApi()
    {
        string[] hits =
        [
            .. ShippedFiles().SelectMany(path => File.ReadLines(path)
                .Select((line, index) => (line, index))
                .Where(pair => NetworkType().IsMatch(CodeOf(pair.line)) || NetworkLibrary().IsMatch(pair.line))
                .Select(pair => $"{Path.GetRelativePath(Root(), path)}({pair.index + 1}): {pair.line.Trim()}")),
        ];

        Assert.True(hits.Length == 0, "A networking API outside TrayKey.Updates:\n" + string.Join('\n', hits));
    }

    /// <summary>The line without its strings and its trailing comment.</summary>
    private static string CodeOf(string line)
    {
        string code = StringLiteral().Replace(line, "\"\"");
        int slashes = code.IndexOf("//", StringComparison.Ordinal);
        return slashes >= 0 ? code[..slashes] : code;
    }

    [Fact]
    public void TheOnlyNativeCallAboutTheNetwork_IsTheSelfTestsReadOfTheSocketTables()
    {
        string imports = File.ReadAllText(Path.Combine(Root(), "src", "TrayKey.Tray", "Platform", "Iphlpapi.cs"));

        string[] functions =
        [
            .. Regex.Matches(imports, @"static\s+(?:partial\s+)?\w+\s+(\w+)\(").Select(match => match.Groups[1].Value).Order(StringComparer.Ordinal),
        ];

        // Reads which endpoints this process holds, so the self-test can prove it holds none; it opens nothing.
        Assert.Equal(["GetExtendedTcpTable", "GetExtendedUdpTable"], functions);
    }

    [Fact]
    public void NoProjectOutsideTheUpdateChecker_ReferencesANetworkingPackage()
    {
        string[] packages =
        [
            .. ShippedFiles().Where(path => path.EndsWith(".csproj", StringComparison.Ordinal))
                .SelectMany(path => File.ReadLines(path).Where(line => line.Contains("PackageReference", StringComparison.Ordinal))),
        ];

        // NAudio, ONNX Runtime, the Ogg decoders (NVorbis, Concentus) and the tag library are the app's only packages; none is a networking
        // library.
        Assert.All(packages, line => Assert.Matches("NAudio|OnnxRuntime|NVorbis|Concentus|TagLibSharp", line));
    }

    [Fact]
    public void TheUpdateChecker_IsTheOnlyPlaceThatHasAnHttpClient()
    {
        string updates = Path.Combine(Root(), "src", "TrayKey.Updates");

        Assert.Contains(
            Directory.EnumerateFiles(updates, "*.cs", SearchOption.TopDirectoryOnly),
            path => File.ReadAllText(path).Contains("HttpClient", StringComparison.Ordinal));
    }
}

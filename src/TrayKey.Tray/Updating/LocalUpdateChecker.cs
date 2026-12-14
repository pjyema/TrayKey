// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Updates;

namespace TrayKey.Tray.Updating;

/// <summary>Finds the newest release in a folder of release files, for a beta build started with <c>--update-from</c>. It reads files and nothing
/// else (<c>NetworkIsolationTests</c> keeps it so). The release it describes is shaped like one GitHub would answer with, so everything after it,
/// the window, the downloader's checks, Setup and the relaunch, is the code a real update runs.</summary>
internal sealed class LocalUpdateChecker(string folder) : IUpdateChecker
{
    public const string SetupPrefix = "TrayKey-";

    public const string SetupSuffix = "-setup.exe";

    public const string ChecksumsName = "SHA256SUMS.txt";

    /// <summary>The file name of the setup program of <paramref name="version"/>: the one the release script makes.</summary>
    public static string SetupNameOf(string version) => SetupPrefix + version + SetupSuffix;

    public Task<UpdateCheckResult> CheckAsync(string currentVersion, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Check(currentVersion));
    }

    private UpdateCheckResult Check(string currentVersion)
    {
        if (!SemanticVersion.TryParse(currentVersion, out SemanticVersion? current))
        {
            return UpdateCheckResult.CouldNotCheck;
        }

        try
        {
            (SemanticVersion Version, string Path)? newest = null;
            foreach (string path in Directory.EnumerateFiles(folder, SetupPrefix + "*" + SetupSuffix))
            {
                string name = Path.GetFileName(path);
                string text = name[SetupPrefix.Length..^SetupSuffix.Length];
                // Spelled the way the release script spells it, so that "1.1.0-beta.2-setup.exe.partial" or a copy named "(1)" is not offered.
                if (SemanticVersion.TryParse(text, out SemanticVersion? version) && version.ToString() == text
                    && (newest is null || version.IsNewerThan(newest.Value.Version)))
                {
                    newest = (version, path);
                }
            }

            if (newest is not { } found)
            {
                return UpdateCheckResult.CouldNotCheck;
            }

            return found.Version.IsNewerThan(current) ? Describe(found.Version.ToString(), found.Path) : UpdateCheckResult.UpToDate;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return UpdateCheckResult.CouldNotCheck;
        }
    }

    private UpdateCheckResult Describe(string version, string setupPath)
    {
        string tag = "v" + version;
        string setupName = SetupNameOf(version);
        if (ReleaseLinks.PageFor(tag) is not { } page
            || ReleaseLinks.DownloadFor(tag, setupName) is not { } setupAddress
            || ReleaseLinks.DownloadFor(tag, ChecksumsName) is not { } sumsAddress)
        {
            return UpdateCheckResult.CouldNotCheck;
        }

        // The addresses are never requested here; they only make the description complete. A folder without the sums gets none, as a release
        // without them would, and the downloader then refuses it.
        string sumsPath = Path.Combine(folder, ChecksumsName);
        ReleaseAsset? sums = File.Exists(sumsPath) ? new ReleaseAsset(ChecksumsName, sumsAddress, new FileInfo(sumsPath).Length) : null;
        return UpdateCheckResult.Newer(new ReleaseInfo(
            version, page, Notes: string.Empty, new ReleaseAsset(setupName, setupAddress, new FileInfo(setupPath).Length), sums));
    }
}

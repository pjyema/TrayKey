// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Localization;

namespace TrayKey.Tray.Updating;

/// <summary>The folder updates are downloaded into, <c>%LOCALAPPDATA%\TrayKey\updates</c>: one subfolder per version, and Setup's log beside them.
/// It belongs to the app, so the uninstaller's choice to delete the app's data takes it too. Everything here is best effort: a file Setup
/// still holds open stays until the next start, and nothing here may stop the app.</summary>
internal static class UpdateFolder
{
    /// <summary>Setup's log, kept after a failed update so that the person has something to read; it sits in the root, not in a version's
    /// folder.</summary>
    public const string SetupLogName = "setup.log";

    public static string Root(string localAppData) => Path.Combine(localAppData, DisplayText.AppName, "updates");

    public static string For(string root, string version) => Path.Combine(root, version);

    public static string LogPath(string root) => Path.Combine(root, SetupLogName);

    /// <summary>Deletes a version's folder with what is in it.</summary>
    public static void Delete(string folder) => TryDelete(() => Directory.Delete(folder, recursive: true));

    /// <summary>Empties the updates folder, <paramref name="keepSetupLog"/> sparing the log, and removes the folder itself if that leaves it
    /// empty. Called at every start: a download or a log left by an earlier run does not outlive the next one.</summary>
    public static void Clear(string root, bool keepSetupLog)
    {
        if (!Directory.Exists(root))
        {
            return;
        }

        foreach (string path in TryList(root))
        {
            if (Directory.Exists(path))
            {
                TryDelete(() => Directory.Delete(path, recursive: true));
            }
            else if (!keepSetupLog || !string.Equals(Path.GetFileName(path), SetupLogName, StringComparison.OrdinalIgnoreCase))
            {
                TryDelete(() => File.Delete(path));
            }
        }

        // Only an empty folder goes: a log kept, or a file still in use, is what stops it.
        TryDelete(() =>
        {
            if (!Directory.EnumerateFileSystemEntries(root).Any())
            {
                Directory.Delete(root);
            }
        });
    }

    private static string[] TryList(string folder)
    {
        try
        {
            return Directory.GetFileSystemEntries(folder);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static void TryDelete(Action delete)
    {
        try
        {
            delete();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // In use by Setup, or not ours to delete: the next start tries again.
        }
    }
}

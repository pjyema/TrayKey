// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using TrayKey.Core.Updates;

namespace TrayKey.Tray.Updating;

/// <summary>Starts the setup program an update downloaded. It checks the file's SHA-256 once more, from a handle it keeps open (shared for
/// reading only) until Setup has started, so that the file cannot be swapped between the check and the start. The process is started through a
/// function a test replaces: nothing in a test ever runs a real setup program.</summary>
internal sealed class UpdateHandOff
{
    private readonly Func<ProcessStartInfo, bool> start;
    private readonly Action<string> log;

    public UpdateHandOff(Func<ProcessStartInfo, bool> start, Action<string> log)
    {
        this.start = start;
        this.log = log;
    }

    /// <summary>How the hand-off ended. Only <see cref="Started"/> means the app should quit.</summary>
    public enum Outcome
    {
        /// <summary>Setup is running; the app must end so that Setup can replace it.</summary>
        Started,

        /// <summary>The file is not what was verified: it was deleted and nothing was started.</summary>
        ChecksumMismatch,

        /// <summary>The file is missing, is not in the updates folder, or Windows would not start it.</summary>
        CouldNotStart,
    }

    /// <summary>Starts a program the way an app starts one on its own: it is not run through the shell, so a file with a mark from the web is
    /// not asked about, and it is started as the person, never raised.</summary>
    public static bool StartProcess(ProcessStartInfo info)
    {
        try
        {
            using Process? started = Process.Start(info);
            return started is not null;
        }
        catch (Exception exception) when (exception is Win32Exception or IOException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>Hashes <paramref name="download"/>'s file and, if it is the one that was verified, starts it for the copy in
    /// <paramref name="appFolder"/>. The file must lie inside <paramref name="updatesFolder"/>: the update component is separate
    /// code, and nothing it names outside that folder is run.</summary>
    public Outcome Start(UpdateDownload download, string appFolder, string updatesFolder)
    {
        if (download.Outcome != DownloadOutcome.Ready || download.InstallerPath is not { } path || download.Sha256 is not { } expected
            || !IsFileInside(path, updatesFolder))
        {
            log("update: the downloaded file is not one that may be started");
            return Outcome.CouldNotStart;
        }

        FileStream file;
        try
        {
            file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log($"update: the downloaded file could not be opened ({exception.GetType().Name})");
            return Outcome.CouldNotStart;
        }

        using (file)
        {
            if (!HashMatches(file, expected))
            {
                log("update: the downloaded file changed after it was verified; deleted");
                file.Dispose();
                TryDelete(path);
                return Outcome.ChecksumMismatch;
            }

            return TryStart(path, appFolder, updatesFolder) ? Outcome.Started : Outcome.CouldNotStart;
        }
    }

    private bool TryStart(string path, string appFolder, string updatesFolder)
    {
        string arguments;
        try
        {
            arguments = SetupArguments.For(appFolder, UpdateFolder.LogPath(updatesFolder));
        }
        catch (ArgumentException)
        {
            log("update: Setup's arguments could not be made for this folder");
            return false;
        }

        // Not the updates folder: a process keeps its working folder from being deleted, and Setup runs on after the app has gone.
        var info = new ProcessStartInfo(path, arguments) { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() };
        if (!start(info))
        {
            log("update: Windows would not start Setup");
            return false;
        }

        log("update: Setup started");
        return true;
    }

    private static bool HashMatches(FileStream file, string expected)
    {
        string actual = Convert.ToHexStringLower(SHA256.HashData(file));
        return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsFileInside(string path, string updatesFolder)
    {
        string root = Path.GetFullPath(updatesFolder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string full = Path.GetFullPath(path);
        return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(full);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The next start clears the updates folder.
        }
    }
}

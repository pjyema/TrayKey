// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Updating;

/// <summary>The development switch that makes the app read its updates from a folder instead of from GitHub: <c>TrayKey.exe --update-from
/// &lt;folder&gt;</c>. It exists so that a whole update (the window, the download, Setup, the relaunch) can be tried in a disposable Windows
/// without publishing a release, and it works only in a beta build: a release ignores it, so no one can be told to point their copy at a
/// folder.</summary>
internal static class UpdateSource
{
    public const string Switch = "--update-from";

    /// <summary>The folder named by the switch, made absolute, when <paramref name="args"/> is exactly the switch and a folder and this is a beta
    /// build. Anything else (a release, a missing folder, other arguments) is no source, and the app starts as it always does.</summary>
    public static bool TryRead(string[] args, bool beta, out string folder)
    {
        folder = string.Empty;
        if (!beta || args is not [Switch, var given] || string.IsNullOrWhiteSpace(given))
        {
            return false;
        }

        try
        {
            folder = Path.GetFullPath(given);
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}

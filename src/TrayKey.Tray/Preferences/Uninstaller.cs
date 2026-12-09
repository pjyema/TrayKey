// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Preferences;

/// <summary>The installer's uninstall program, which Inno Setup puts beside the app. A copy that was only unpacked (the portable ZIP) has none,
/// and Settings then offers no way to uninstall: there is nothing to run, and deleting the folder is the whole of it.</summary>
internal static class Uninstaller
{
    private const string FileName = "unins000.exe";

    /// <summary>The path of the uninstall program in <paramref name="appFolder"/>, or null when it is not there.</summary>
    public static string? Find(string appFolder)
    {
        string path = Path.Combine(appFolder, FileName);
        return File.Exists(path) ? path : null;
    }
}

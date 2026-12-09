// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using Microsoft.Win32;
using TrayKey.Tray.Localization;

namespace TrayKey.Tray.App;

/// <summary>"Start with Windows", via the current user's Run key: no installer, no admin rights, and removable from Task Manager's Startup tab like
/// any other app. The rules are in
/// <see cref="StartupRules"/>, where they are tested; this class only reads and writes the two registry keys.</summary>
internal static class StartupRegistration
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    // Where the Startup tab of Task Manager records that a person switched an entry off.
    private const string ApprovedKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private static readonly string ValueName = DisplayText.AppName;

    public static bool IsEnabled => ReadCommand() is not null && !IsDisabledByUser();

    /// <summary>Turns it on or off. Turning it on also clears a switch-off made in Task Manager: the person has just asked for it here.</summary>
    public static void Set(bool enabled)
    {
        using RegistryKey run = Registry.CurrentUser.CreateSubKey(RunKeyPath);
        using RegistryKey approved = Registry.CurrentUser.CreateSubKey(ApprovedKeyPath);
        if (enabled && Environment.ProcessPath is { } path)
        {
            run.SetValue(ValueName, StartupRules.CommandFor(path));
        }
        else
        {
            run.DeleteValue(ValueName, throwOnMissingValue: false);
        }

        approved.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    /// <summary>At start-up: if the app was turned on for a folder it has since left, points the entry at where it is now, so moving the portable
    /// copy does not quietly stop it starting. An entry whose file still exists belongs to another copy and is left alone. Does nothing if
    /// it was never turned on or was switched off in Task Manager. Returns whether the entry was rewritten.</summary>
    public static bool RefreshPath()
    {
        if (Environment.ProcessPath is not { } path || !StartupRules.NeedsRewrite(ReadCommand(), IsDisabledByUser(), path, File.Exists))
        {
            return false;
        }

        using RegistryKey run = Registry.CurrentUser.CreateSubKey(RunKeyPath);
        run.SetValue(ValueName, StartupRules.CommandFor(path));
        return true;
    }

    private static string? ReadCommand()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
        return key?.GetValue(ValueName) as string;
    }

    private static bool IsDisabledByUser()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(ApprovedKeyPath);
        return StartupRules.IsDisabledByUser(key?.GetValue(ValueName) as byte[]);
    }
}

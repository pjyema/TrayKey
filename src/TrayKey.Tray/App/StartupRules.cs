// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.App;

/// <summary>What "start with Windows" means, apart from the registry: when an entry counts as switched off, and when it has to be pointed at this
/// copy of the app again. The app is portable, so its folder can move and an entry written for the old path would silently start nothing;
/// and Task Manager's Startup tab lets a person switch any entry off without deleting it, which the app has to honour.</summary>
internal static class StartupRules
{
    /// <summary>Whether Task Manager's switch is off for an entry, from its <c>StartupApproved</c> value: the first byte
    /// is 02 or 06 while the entry is on and 03 or 07 once it is off. No value means on.</summary>
    public static bool IsDisabledByUser(byte[]? approval) => approval is { Length: > 0 } && (approval[0] & 1) == 1;

    public static string CommandFor(string executablePath) => $"\"{executablePath}\"";

    public static bool PointsAt(string command, string executablePath)
    {
        string trimmed = command.Trim();
        string target;
        if (trimmed.StartsWith('"'))
        {
            int close = trimmed.IndexOf('"', 1);
            if (close < 0)
            {
                return false;
            }

            target = trimmed[1..close];
        }
        else
        {
            target = trimmed;
        }

        return string.Equals(target, executablePath, StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith(executablePath + " ", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether the app should point its Run entry at itself at start-up: only if one exists, it is not switched off in Task
    /// Manager, it names some other path, and that path no longer holds a file. An entry whose file is still there belongs to another copy
    /// (the installed one, say) that a beta or a development build must not take it from; a moved or deleted copy is what this repairs.</summary>
    public static bool NeedsRewrite(string? existingCommand, bool disabledByUser, string executablePath, Func<string, bool> fileExists) =>
        existingCommand is not null && !disabledByUser && !PointsAt(existingCommand, executablePath) && !fileExists(TargetOf(existingCommand));

    /// <summary>The program an entry starts: the quoted part, or the text up to the first space when it is not quoted.</summary>
    public static string TargetOf(string command)
    {
        string trimmed = command.Trim();
        if (trimmed.StartsWith('"'))
        {
            int close = trimmed.IndexOf('"', 1);
            return close < 0 ? trimmed[1..] : trimmed[1..close];
        }

        int space = trimmed.IndexOf(' ');
        return space < 0 ? trimmed : trimmed[..space];
    }
}

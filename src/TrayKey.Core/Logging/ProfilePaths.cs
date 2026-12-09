// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Logging;

/// <summary>
/// Hides the user's profile folder in text meant for a log or a bug report: a path in a stack trace names the Windows account, and a report is
/// meant to be pasted in public.
/// </summary>
public static class ProfilePaths
{
    /// <summary>The text with the current user's profile folder written as <c>%USERPROFILE%</c>.</summary>
    public static string Hide(string text) =>
        Hide(text, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    /// <summary>The text with <paramref name="profile"/>, wherever it appears (in any case), written as <c>%USERPROFILE%</c>.</summary>
    public static string Hide(string text, string profile)
    {
        ArgumentNullException.ThrowIfNull(text);
        return string.IsNullOrEmpty(profile) ? text : text.Replace(profile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
    }
}

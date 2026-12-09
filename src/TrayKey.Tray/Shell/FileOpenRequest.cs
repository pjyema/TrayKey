// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Analysis;

namespace TrayKey.Tray.Shell;

/// <summary>What a start of the app asks for besides starting: a song to analyse, given on the command line (Explorer's <i>Open with</i> passes one
/// path), as a function of the arguments so it can be tested without starting anything.</summary>
internal static class FileOpenRequest
{
    /// <summary>Whether <paramref name="args"/> is one path and nothing else. A flag (every one starts with two dashes) is not a path, and two
    /// arguments are not one file. The path is made absolute here, from this copy's working folder: a copy that forwards it to the running one
    /// would otherwise be read from that one's.</summary>
    public static bool TryParse(string[] args, out string? path)
    {
        path = null;
        if (args is not [var only] || string.IsNullOrWhiteSpace(only) || only.StartsWith("--", StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            path = Path.GetFullPath(only);
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>Whether <paramref name="path"/> is a song to analyse: the one rule the picker, a drop and a second copy answer to.</summary>
    public static bool IsAcceptable(string path) => AnalysisHost.IsAcceptable(path);
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Updating;

/// <summary>The command line Setup is started with for an update. Pure, so that a folder with a space in it is tested, not hoped for.</summary>
internal static class SetupArguments
{
    /// <summary>Setup's own words for what it should do: show only its small progress window (<c>/SILENT</c>), answer any box with its default,
    /// let nobody cancel half-way, never restart Windows, skip the "this will install" page, and note that the app asked
    /// (<c>/UPDATEDBYAPP</c>), which makes Setup wait for the old copy to end and start the new one afterwards.</summary>
    private static readonly string QuoteInPath = "A path for Setup cannot contain a double quote.";

    private const string Fixed = "/SILENT /SUPPRESSMSGBOXES /NOCANCEL /NORESTART /SP-";

    /// <summary>The arguments for updating the copy in <paramref name="appFolder"/> and writing Setup's log to <paramref name="logPath"/>. No
    /// <c>/TASKS</c>: Setup keeps every choice the earlier install made, the update checker's included.</summary>
    /// <exception cref="ArgumentException">A path is empty or has a double quote in it, which Setup's own parser could not tell from the end of
    /// the value (Windows allows neither in a path).</exception>
    public static string For(string appFolder, string logPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(logPath);
        if (appFolder.Contains('"', StringComparison.Ordinal) || logPath.Contains('"', StringComparison.Ordinal))
        {
            throw new ArgumentException(QuoteInPath);
        }

        return $"{Fixed} /DIR=\"{WithoutTrailingSeparator(appFolder)}\" /LOG=\"{logPath}\" /UPDATEDBYAPP";
    }

    /// <summary>A folder as the app knows it ends in a backslash, and a backslash before the closing quote is read as escaping it by the usual
    /// command-line rules; a drive root keeps its one, since <c>C:</c> is another thing.</summary>
    private static string WithoutTrailingSeparator(string folder)
    {
        string trimmed = folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return trimmed.Length == 0 || trimmed.EndsWith(':') ? folder : trimmed;
    }
}

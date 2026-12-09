// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.App;

/// <summary>The rules for setup's one-time request to show the tray icon by the clock instead of under the ^ arrow. Windows has no API for it:
/// the choice is Explorer's own value <c>IsPromoted</c>, kept per program path, and the entry exists only once the icon has been shown. So setup
/// leaves a request naming the exe it installed, and that exe, once its icon is up, finds its entry and sets it. Nothing here touches the
/// registry or a file.</summary>
internal static class TrayIconPromotion
{
    public const string RequestFileName = "show-tray-icon.request";

    // KNOWNFOLDERID values: Explorer writes a program under one of these folders as the folder's GUID and the rest of the path.
    private static readonly (string Guid, Environment.SpecialFolder Folder)[] KnownFolders =
    [
        ("{6D809377-6AF0-444B-8957-A3773F02200E}", Environment.SpecialFolder.ProgramFiles),
        ("{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}", Environment.SpecialFolder.ProgramFilesX86),
        ("{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}", Environment.SpecialFolder.System),
        ("{F38BF404-1D43-42F2-9305-67DE0B28FC23}", Environment.SpecialFolder.Windows),
    ];

    /// <summary>Whether Explorer's <paramref name="stored"/> path names the program at <paramref name="exePath"/>, ignoring case, with a known
    /// folder's GUID read as that folder (<paramref name="folderOf"/>).</summary>
    internal static bool SamePath(string stored, string exePath, Func<Environment.SpecialFolder, string> folderOf)
    {
        if (string.Equals(stored, exePath, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach ((string guid, Environment.SpecialFolder folder) in KnownFolders)
        {
            if (stored.StartsWith(guid + @"\", StringComparison.OrdinalIgnoreCase))
            {
                string root = folderOf(folder);
                return root.Length > 0
                    && string.Equals(Path.Combine(root, stored[(guid.Length + 1)..]), exePath, StringComparison.OrdinalIgnoreCase);
            }
        }

        return false;
    }

    /// <summary>The entries that belong to the program at <paramref name="exePath"/> (one, as the app has one icon).</summary>
    internal static IReadOnlyList<NotifyIconEntry> Ours(
        IReadOnlyList<NotifyIconEntry> entries, string exePath, Func<Environment.SpecialFolder, string> folderOf) =>
        [.. entries.Where(entry => SamePath(entry.ExecutablePath, exePath, folderOf))];

    /// <summary>What to do now. <paramref name="requestedPath"/> is the request's text (null with no request): it names the exe setup installed, so a
    /// portable copy started meanwhile leaves it for that one.</summary>
    internal static PromotionStep Next(
        string? requestedPath, string exePath, bool storeExists, IReadOnlyList<NotifyIconEntry> entries,
        Func<Environment.SpecialFolder, string> folderOf)
    {
        if (string.IsNullOrWhiteSpace(requestedPath) || !string.Equals(requestedPath.Trim(), exePath, StringComparison.OrdinalIgnoreCase))
        {
            return PromotionStep.Nothing;
        }

        if (!storeExists)
        {
            return PromotionStep.Unsupported;
        }

        return Ours(entries, exePath, folderOf).Count > 0 ? PromotionStep.Promote : PromotionStep.Wait;
    }
}

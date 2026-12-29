// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.IO.Enumeration;
using TrayKey.Audio;

namespace TrayKey.Tray.Batch;

/// <summary>Finds the songs in a folder.</summary>
internal static class BatchFolder
{
    /// <summary>Every file in <paramref name="folder"/> and its subfolders of a kind the song window takes, in order of path. Hidden and
    /// system entries are left out, as are folders that may not be opened, and links to folders are not followed (one that points at a folder
    /// above itself would never end). Throws when the folder itself cannot be read.</summary>
    public static IReadOnlyList<string> Songs(string folder, CancellationToken cancellation)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
        };
        var found = new FileSystemEnumerable<string>(folder, (ref FileSystemEntry entry) => entry.ToFullPath(), options)
        {
            ShouldIncludePredicate = (ref FileSystemEntry entry) =>
            {
                cancellation.ThrowIfCancellationRequested();
                return !entry.IsDirectory
                    && AudioFileMonoSource.SupportedExtensions.Contains(Path.GetExtension(entry.FileName).ToString().ToLowerInvariant());
            },

            // Not by the reparse-point attribute, which a folder a cloud drive syncs has as well.
            ShouldRecursePredicate = (ref FileSystemEntry entry) => new DirectoryInfo(entry.ToFullPath()).LinkTarget is null,
        };
        return [.. found.Order(StringComparer.OrdinalIgnoreCase)];
    }
}

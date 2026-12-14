// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Updates;

namespace TrayKey.Tray.Updating;

/// <summary>What became of an update the app started and then quit for. The app cannot read Setup's exit code, so it reads the answer from
/// the version that is running now. Pure.</summary>
/// <param name="Version">The version the update was for.</param>
/// <param name="Installed">Whether the running app is that version.</param>
internal sealed record UpdateAftermath(string Version, bool Installed)
{
    /// <summary>The aftermath of <paramref name="pending"/>, or <c>null</c> when no update was pending. Versions are compared as versions
    /// (build metadata does not count); text that is not one is compared as text.</summary>
    public static UpdateAftermath? Of(string? pending, string running)
    {
        if (string.IsNullOrEmpty(pending))
        {
            return null;
        }

        bool same = SemanticVersion.TryParse(pending, out SemanticVersion? wanted) && SemanticVersion.TryParse(running, out SemanticVersion? now)
            ? SemanticVersion.Compare(wanted, now) == 0
            : string.Equals(pending, running, StringComparison.Ordinal);
        return new UpdateAftermath(pending, same);
    }
}

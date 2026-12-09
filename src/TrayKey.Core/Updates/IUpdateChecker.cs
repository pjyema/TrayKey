// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Updates;

/// <summary>Looks for a newer release of the app. The only implementation is <c>TrayKey.Updates</c>, an optional assembly the tray loads from
/// its own folder when it is there; the contract lives in Core so that the tray needs no reference to it (a reference would put the DLL, and the
/// network code in it, in every copy).</summary>
public interface IUpdateChecker
{
    /// <summary>Compares the latest published release with <paramref name="currentVersion"/>. Any failure is
    /// <see cref="UpdateCheckResult.CouldNotCheck"/>: this does not throw.</summary>
    Task<UpdateCheckResult> CheckAsync(string currentVersion, CancellationToken cancellationToken);
}

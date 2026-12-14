// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Updating;

/// <summary>Why an update did not go ahead. Each one has a sentence of its own in the prompt, and the ones a second try could mend say so.</summary>
internal enum UpdateFailure
{
    /// <summary>The download stopped or could not be written; trying again may work.</summary>
    DownloadStopped,

    /// <summary>The file did not match what the release published, or the release published nothing to match it with; it was deleted.</summary>
    ChecksumFailed,

    /// <summary>The setup program could not be started, or the release has none.</summary>
    SetupNotStarted,

    /// <summary>This copy was not put here by Setup (the portable ZIP), so Setup has nothing to update.</summary>
    NotInstalledCopy,
}

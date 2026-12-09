// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.App;

/// <summary>What the tray does about an error it cannot recover from.</summary>
internal enum CrashResponse
{
    /// <summary>Start a new copy and let this one end, with nothing shown.</summary>
    Restart,

    /// <summary>Say so in a dialog.</summary>
    ShowDialog,
}

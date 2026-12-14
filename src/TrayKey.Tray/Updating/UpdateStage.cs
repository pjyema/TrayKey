// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Updating;

/// <summary>What the update window is showing: it is one window that changes with the update, not one dialog after another.</summary>
internal enum UpdateStage
{
    /// <summary>A version to install, with what is new in it and the buttons that answer.</summary>
    Offer,

    /// <summary>The download is under way, with a progress bar and the one button that stops it.</summary>
    Downloading,

    /// <summary>The download is complete and is being checked.</summary>
    Verifying,

    /// <summary>Setup has started and the app is about to close.</summary>
    Closing,

    /// <summary>The update did not go ahead, with the reason in the colour of a problem and a way forward.</summary>
    Failed,
}

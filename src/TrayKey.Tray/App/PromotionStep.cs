// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.App;

/// <summary>What to do about setup's request to show the tray icon by the clock (<see cref="TrayIconPromotion.Next"/>).</summary>
internal enum PromotionStep
{
    /// <summary>No request for this copy: leave everything, the file too (it may be another copy's).</summary>
    Nothing,

    /// <summary>This Windows keeps no per-icon settings (Windows 10, or a later change): the request cannot be met, so it is dropped.</summary>
    Unsupported,

    /// <summary>Explorer has not written this copy's entry yet: it does so only once the icon has been shown. Try again a little later.</summary>
    Wait,

    /// <summary>This copy's entry is there: set it to show, then drop the request.</summary>
    Promote,
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Platform;

namespace TrayKey.Tray.Animation;

/// <summary>Whether Windows' energy saver (battery saver) is on, which is when the panel's motion is held to sixty frames a second.</summary>
internal static class EnergySaver
{
    /// <summary>True while <c>SYSTEM_POWER_STATUS.SystemStatusFlag</c> says it is on; false if Windows cannot say.</summary>
    public static bool IsOn() => Kernel32.GetSystemPowerStatus(out Kernel32.SystemPowerStatus status) && status.SystemStatusFlag == 1;
}

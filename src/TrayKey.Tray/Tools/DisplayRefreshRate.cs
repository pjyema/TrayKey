// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.InteropServices;
using TrayKey.Tray.Platform;

namespace TrayKey.Tray.Tools;

/// <summary>The refresh rate a monitor is running at now, which the motion tool reports beside the frame rate it measured.</summary>
internal static class DisplayRefreshRate
{
    /// <summary>ENUM_CURRENT_SETTINGS: the mode the display is in now, not one it could be put in.</summary>
    private const int CurrentSettings = -1;

    /// <summary>Hertz of the monitor <paramref name="deviceName"/> (a <see cref="Screen.DeviceName"/>), or null if Windows cannot say.</summary>
    internal static int? Of(string deviceName)
    {
        var mode = new User32.DeviceMode { Size = (ushort)Marshal.SizeOf<User32.DeviceMode>() };
        // A display that runs at "the hardware default" reports 0 or 1: that is no rate to quote.
        return User32.EnumDisplaySettingsW(deviceName, CurrentSettings, ref mode) && mode.DisplayFrequency > 1 ? (int)mode.DisplayFrequency : null;
    }
}

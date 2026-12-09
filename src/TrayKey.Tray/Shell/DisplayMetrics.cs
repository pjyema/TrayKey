// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Platform;

namespace TrayKey.Tray.Shell;

/// <summary>Sizes that depend on the monitor the taskbar is on, read fresh each time.</summary>
internal static class DisplayMetrics
{
    private const int SmallIconWidthMetric = 49;   // SM_CXSMICON
    private const uint PrimaryMonitor = 1;         // MONITOR_DEFAULTTOPRIMARY: with no window, the primary monitor
    private const int EffectiveDpi = 0;            // MDT_EFFECTIVE_DPI

    /// <summary>The width, in pixels, of a small icon on the primary monitor at its current scale (16 at 100 %, 24 at 150 %, 32 at 200 %),
    /// asked for each time since the scale can change while the app runs.</summary>
    public static int TrayIconSize()
    {
        nint monitor = User32.MonitorFromWindow(0, PrimaryMonitor);   // no window: the primary monitor
        if (monitor != 0 && Shcore.GetDpiForMonitor(monitor, EffectiveDpi, out uint dpi, out _) == 0 && dpi > 0)
        {
            int size = User32.GetSystemMetricsForDpi(SmallIconWidthMetric, dpi);
            if (size > 0)
            {
                return size;
            }
        }

        return SystemInformation.SmallIconSize.Width;
    }
}

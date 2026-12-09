// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Styling;

/// <summary>Logical pixels (a 96 DPI screen's) to device pixels, as a function of the DPI: what WinForms' own <c>LogicalToDeviceUnits</c> does for
/// a control, so that a test can ask a control what it would measure at 96, 144 and 192 DPI without changing the screen's. Sizes are stored
/// logical and converted when they are laid out or painted, never kept converted.</summary>
internal static class LogicalUnits
{
    public static int ToDevice(int logical, int dpi) => (int)Math.Round(logical * dpi / 96.0);

    public static float ToDevice(float logical, int dpi) => logical * dpi / 96f;
}

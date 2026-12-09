// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>Panels shown the way the tray shows them, but invisible and off screen, so nothing flashes on anyone's desktop.</summary>
internal static class OffScreen
{
    /// <summary>
    /// A window shown off screen and invisible, so that it is laid out as it is for a person: a form that was never shown has the sizes
    /// its controls were given, not the ones its layout works out, and a test that measures them measures nothing.
    /// </summary>
    public static T Shown<T>(T window)
        where T : Form
    {
        window.StartPosition = FormStartPosition.Manual;
        window.Location = new Point(-32000, -32000);
        window.ShowInTaskbar = false;
        window.Opacity = 0;
        window.Show();
        return window;
    }

    public static InfoPanel Panel(bool pinned = false)
    {
        var panel = new InfoPanel
        {
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000),
            ShowInTaskbar = false,
            Opacity = 0,
            Pinned = pinned,
        };
        panel.Show();
        return panel;
    }
}

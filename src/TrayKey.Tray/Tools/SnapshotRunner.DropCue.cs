// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Flyout;

namespace TrayKey.Tray.Tools;

internal static partial class SnapshotRunner
{
    /// <summary>A pinned panel with a song dragged over it: the ring and the pill (motion is off, so the cue is whole).</summary>
    private static void SavePanelDropCue(string path, bool dark)
    {
        using var panel = new InfoPanel(windowsAnimation: () => false) { StaysOpen = true, Pinned = true };
        panel.ShowState(Playing());
        Capture(path, dark, show: origin =>
        {
            panel.Location = origin;
            panel.Show();
            panel.ShowDropCue(true);
            return panel;
        });
    }
}

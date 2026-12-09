// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Localization;
using TrayKey.Tray.Shell;

namespace TrayKey.Tray.Tools;

internal static partial class SnapshotRunner
{
    /// <summary>The shorter sheets (<c>--only</c>): each flashes fewer windows than the whole app.</summary>
    private static void SaveOnly(string only, string folder, bool dark, string theme)
    {
        if (only == "updates")
        {
            SaveUpdateWindows(folder, dark, theme);
            return;
        }

        if (only == "welcome")
        {
            SaveWelcomeWindows(folder, dark, theme);
            return;
        }

        if (only == "settings")
        {
            SaveSettingsWindow(Path.Combine(folder, $"settings-sound-{theme}.png"), dark, hotkeyProblem: false, soundCard: true);
            return;
        }

        SaveAnalysisWindows(folder, dark, theme);
        SavePanelDropCue(Path.Combine(folder, $"panel-drop-cue-{theme}.png"), dark);
    }

    /// <summary>What the optional update check adds to the interface, drawn by hand with no component loaded and no check made: Settings with its
    /// row, the tray menu with both items (a newer version known), and the toast that announces a newer version (a long version number, to see it
    /// wrap).</summary>
    private static void SaveUpdateWindows(string folder, bool dark, string theme)
    {
        SaveSettingsWindow(Path.Combine(folder, $"settings-updates-{theme}.png"), dark, hotkeyProblem: false, offersUpdates: true);

        using TrayContextMenu menu = SampleMenu(updates: true);
        menu.ShowAvailableUpdate("1.5.0");
        Capture(Path.Combine(folder, $"menu-updates-{theme}.png"), dark, show: origin =>
        {
            menu.Menu.Show(origin);
            return menu.Menu;
        });

        using var toast = new ToastWindow();
        Capture(Path.Combine(folder, $"toast-update-{theme}.png"), dark, show: origin =>
        {
            toast.ShowText(Words.Format(Strings.Toast_UpdateAvailable, "1.5.0-beta.12"), origin, lingerMilliseconds: 60000);
            toast.Location = origin;      // it placed itself at the real taskbar; the shot is taken on the stage
            return toast;
        });
    }
}

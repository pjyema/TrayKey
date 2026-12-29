// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Updates;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Shell;
using TrayKey.Tray.Updating;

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
        SaveBatchWindows(folder, dark, theme);
        SavePanelDropCue(Path.Combine(folder, $"panel-drop-cue-{theme}.png"), dark);
    }

    /// <summary>What the optional update check adds to the interface, drawn by hand with no component loaded and no check made: Settings with its
    /// row, the tray menu with both items (a newer version known), the toast that announces a newer version (a long version number, to see it
    /// wrap) and the update window at each stage of an update.</summary>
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

        ReleaseInfo release = SampleRelease();
        SaveUpdateWindow(Path.Combine(folder, $"update-offer-{theme}.png"), dark, window => window.ShowOffer(release, installable: true));
        SaveUpdateWindow(Path.Combine(folder, $"update-offer-unpacked-{theme}.png"), dark, window => window.ShowOffer(release, installable: false));
        SaveUpdateWindow(Path.Combine(folder, $"update-downloading-{theme}.png"), dark, window =>
        {
            window.ShowOffer(release, installable: true);
            window.ShowDownloading(new DownloadProgress(21_115_552, release.Installer!.Size));
        });
        SaveUpdateWindow(Path.Combine(folder, $"update-checking-{theme}.png"), dark, window =>
        {
            window.ShowOffer(release, installable: true);
            window.ShowVerifying();
        });
        SaveUpdateWindow(Path.Combine(folder, $"update-failed-{theme}.png"), dark,
            window => window.ShowFailed(UpdateFailure.DownloadStopped, release));
        SaveUpdateWindow(Path.Combine(folder, $"update-failed-checksum-{theme}.png"), dark,
            window => window.ShowFailed(UpdateFailure.ChecksumFailed, release));
    }

    /// <summary>A release of the kind the update window shows: a version, a setup program of a believable size and notes long enough to
    /// scroll.</summary>
    private static ReleaseInfo SampleRelease()
    {
        string notes = string.Join('\n', Enumerable.Range(1, 3).Select(group =>
            $"Version 1.{group}.0\n- The key tile follows the beat more closely.\n- Chord names in the analysis window use the song's own key.\n"
            + "- A track change shows its new key sooner."));
        const string Name = "TrayKey-1.5.0-setup.exe";
        return new ReleaseInfo(
            "1.5.0", ReleaseLinks.PageFor("v1.5.0")!, notes, new ReleaseAsset(Name, ReleaseLinks.DownloadFor("v1.5.0", Name)!, 52_788_881), null);
    }

    private static void SaveUpdateWindow(string path, bool dark, Action<UpdateWindow> state)
    {
        using var window = new UpdateWindow("1.0.1")
        {
            StartPosition = FormStartPosition.Manual,
            TopMost = true,      // above the backdrop, as the settings window is
        };
        state(window);

        Capture(path, dark, show: origin =>
        {
            window.Location = origin;
            window.Show();
            Pump(200);
            return window;
        });
    }
}

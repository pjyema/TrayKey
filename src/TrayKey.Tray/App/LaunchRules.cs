// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.App;

/// <summary>The rule for what opens at launch, apart from the window handling that acts on it, so it can be tested without a window.</summary>
internal static class LaunchRules
{
    /// <summary>The settings a run starts with: the saved ones, with the panel unpinned. Pinning is a choice for one run: a pinned panel belongs to
    /// the screen the person had arranged, and once the PC was turned off or the app closed that screen is gone, so the panel comes back as
    /// the flyout it is by default. The place is forgotten with the pin, as when the pin is pressed. The file is left as it is; the next save
    /// writes this.</summary>
    public static TraySettings AtStart(TraySettings saved) => saved with { PanelPinned = false, PinnedPlace = null };

    /// <summary>The welcome on the person's first run, instead of the panel (shown once, never again by itself); after that the panel opens only if
    /// the person asked for it. An upgrade is not a first run: a settings file from before the flag counts as done.</summary>
    public static LaunchSurface AtLaunch(bool firstRunDone, bool showPanelOnStart) =>
        !firstRunDone ? LaunchSurface.Welcome
        : showPanelOnStart ? LaunchSurface.Panel
        : LaunchSurface.Nothing;

    /// <summary>Does what <see cref="AtLaunch"/> says and returns the settings as they are after launch. The first run is marked done and saved
    /// before the welcome shows, so a crash inside it or a quick Quit does not greet the person on every start: the order is the point,
    /// which is why it is here, where a test can check it.</summary>
    public static TraySettings Show(TraySettings settings, Action<TraySettings> save, Action showWelcome, Action showPanel)
    {
        switch (AtLaunch(settings.FirstRunDone, settings.ShowPanelOnStart))
        {
            case LaunchSurface.Welcome:
                TraySettings done = settings with { FirstRunDone = true };
                save(done);
                showWelcome();
                return done;

            case LaunchSurface.Panel:
                showPanel();
                break;
        }

        return settings;
    }
}

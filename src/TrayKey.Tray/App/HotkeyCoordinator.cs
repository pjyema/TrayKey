// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Hotkeys;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Shell;

namespace TrayKey.Tray.App;

/// <summary>The app's global hotkeys as the settings hold them: registers them with Windows, says when one is pressed, and tells the person once
/// when Windows would not give one (a hotkey that silently does nothing needs saying). The panel's default is the exception: the person
/// never chose it, so a program that already holds it costs a log line and no balloon, and Settings says why in the hotkey line. Created,
/// used and disposed on the UI thread, like the <see cref="HotkeyManager"/> it owns.</summary>
internal sealed class HotkeyCoordinator : IDisposable
{
    private readonly HotkeyManager hotkeys = new();
    private readonly RollingFileLog log;
    private readonly NotificationPolicy notifications;
    private readonly Action<string, string> unavailable;

    public HotkeyCoordinator(RollingFileLog log, NotificationPolicy notifications, Action<string, string> unavailable, Action<HotkeyAction> pressed)
    {
        this.log = log;
        this.notifications = notifications;
        this.unavailable = unavailable;
        hotkeys.Pressed += (_, action) => pressed(action);
    }

    /// <summary>Why Windows would not give the panel its default hotkey, for the settings window to say, or <c>null</c>.</summary>
    public string? PanelHotkeyProblem { get; private set; }

    public Hotkey? Of(HotkeyAction action) => hotkeys.Of(action);

    public void Register(TraySettings settings)
    {
        (HotkeyAction Action, Hotkey? Wanted)[] wanted =
        [
            (HotkeyAction.TogglePanel, settings.PanelHotkey),
            (HotkeyAction.CopyKeyAndBpm, settings.CopyHotkey),
        ];

        foreach ((HotkeyAction action, Hotkey? hotkey) in wanted)
        {
            if (hotkeys.Set(action, hotkey) is { } problem)
            {
                log.Record("app", $"hotkey for {action} not registered: {hotkeys.LastProblemInEnglish}");
                if (action == HotkeyAction.TogglePanel && hotkey == TraySettings.DefaultPanelHotkey)
                {
                    PanelHotkeyProblem = Words.Format(Strings.Settings_DefaultHotkeyTaken, problem);
                }
                else if (notifications.ShouldNotify("hotkey-" + action, DateTimeOffset.UtcNow))
                {
                    unavailable(Strings.Balloon_HotkeyUnavailableTitle, Words.Format(Strings.Balloon_HotkeyUnavailableText, problem));
                }
            }
        }
    }

    /// <summary>What the settings window asks Windows for: the reason it cannot be had, or <c>null</c>. Once the panel has a hotkey
    /// Windows accepts, the default's reason is history.</summary>
    public string? TryRegister(HotkeyAction action, Hotkey? hotkey)
    {
        string? problem = hotkeys.Set(action, hotkey);
        if (problem is null && action == HotkeyAction.TogglePanel)
        {
            PanelHotkeyProblem = null;
        }

        return problem;
    }

    public void Dispose() => hotkeys.Dispose();
}

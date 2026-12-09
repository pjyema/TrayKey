// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Localization;

namespace TrayKey.Tray.Onboarding;

/// <summary>The one welcome window the app keeps: made when it is asked for, brought forward when it is asked for again (there is never a second),
/// kept up to date while it is open, and gone when it is closed, with nothing held on to. What the tray hears and does reaches the window
/// only through here and only while it is open; the window never asks for either. Page 1 moves with the music, so the host also says whether
/// the app should follow the music for it (<see cref="WantsMotion"/>) and passes on the notes and the pulse the app follows. A test gives the
/// window a frame clock time it steps by hand, says whether Windows' <i>Animation effects</i> are on and which language Windows' display language
/// gives.</summary>
internal sealed class WelcomeHost(
    WelcomeBindings bindings, Action<WelcomeWindow>? placeForTest = null, TimeProvider? time = null, Func<bool>? windowsAnimation = null,
    Func<UiLanguage>? windowsLanguage = null)
    : IDisposable
{
    private WelcomeWindow? window;

    public bool IsOpen => window is not null;

    /// <summary>Whether the app should follow the music for the welcome: it is open on page 1, on screen, and motion is allowed.</summary>
    public bool WantsMotion => window is { WantsMotion: true };

    /// <summary>The answer to <see cref="WantsMotion"/> may have changed: the welcome opened, closed, changed page, or was minimised, or a setting
    /// that allows motion changed.</summary>
    public event EventHandler? WantsMotionChanged;

    public void Open()
    {
        if (window is { } open)
        {
            if (open.WindowState == FormWindowState.Minimized)
            {
                open.WindowState = FormWindowState.Normal;
            }

            open.Activate();
            return;
        }

        var created = new WelcomeWindow(bindings.Facts(), bindings.Settings(), bindings.StartWithWindows(), time: time,
            windowsAnimation: windowsAnimation, windowsLanguage: windowsLanguage);
        created.ShowHeard(bindings.Heard());
        created.UseLightDelay(LightDelay());
        created.Changed += (_, change) => bindings.Change(change);
        created.StartWithWindowsChanged += (_, on) => bindings.SetStartWithWindows(on);
        created.SettingsRequested += (_, _) => bindings.OpenSettings();
        created.WantsMotionChanged += (_, _) => WantsMotionChanged?.Invoke(this, EventArgs.Empty);
        created.FormClosed += (_, _) =>
        {
            window = null;
            created.Dispose();
            WantsMotionChanged?.Invoke(this, EventArgs.Empty);
        };
        window = created;
        placeForTest?.Invoke(created);
        created.Show();
        created.Activate();
    }

    /// <summary>Brings an open welcome up to date with what the app knows now, for when the menu or Settings changed something it shows.</summary>
    public void Sync()
    {
        window?.SyncFrom(bindings.Facts(), bindings.Settings(), bindings.StartWithWindows());
        SyncLightDelay();
    }

    /// <summary>The light's delay may have changed with the output or the source (not only the setting): an open welcome takes the new one.</summary>
    public void SyncLightDelay() => window?.UseLightDelay(LightDelay());

    private int LightDelay() => bindings.LightDelayMilliseconds?.Invoke()
        ?? (bindings.Settings() is { AutomaticLightDelay: false } chosen ? chosen.LightDelayMilliseconds : 0);

    public void ApplyText() => window?.ApplyText();

    public void ShowHeard(ListeningReading? reading) => window?.ShowHeard(reading);

    /// <summary>The notes of the last three seconds, or none, for page 1: nothing while the welcome is closed or not moving.</summary>
    public void ShowLiveNotes(PitchProfile? live) => window?.ShowLiveNotes(live);

    /// <summary>The pulse page 1's tile follows, or <c>null</c> for none.</summary>
    public void UsePulse(LivePulse? pulse) => window?.UsePulse(pulse);

    public void NotePanelShown() => window?.NotePanelShown();

    public void Dispose()
    {
        window?.Dispose();
        window = null;
    }
}

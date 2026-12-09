// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using Microsoft.Win32;

namespace TrayKey.Tray.App;

/// <summary>
/// What Windows says about the machine that the app must answer: it woke from sleep (listening starts again), and the scale or resolution changed
/// (the tray icon is drawn again at the size the taskbar now wants). Both are raised on a thread of Windows' own, so what is handed in is
/// called there and must marshal to the UI thread itself if it touches a control.
/// </summary>
internal sealed class PowerEvents : IDisposable
{
    private readonly Action resumed;
    private readonly Action displayChanged;

    public PowerEvents(Action resumed, Action displayChanged)
    {
        this.resumed = resumed;
        this.displayChanged = displayChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    internal void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            resumed();
        }
    }

    internal void OnDisplaySettingsChanged(object? sender, EventArgs e) => displayChanged();

    public void Dispose()
    {
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
    }
}

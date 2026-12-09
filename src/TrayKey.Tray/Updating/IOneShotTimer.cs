// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Updating;

/// <summary>A timer that fires once, when asked to, and then does nothing: there is no tick to wake the app until the next <see cref="Arm"/>. A test
/// gives the controller one it fires by hand.</summary>
internal interface IOneShotTimer : IDisposable
{
    /// <summary>Calls <paramref name="elapsed"/> once, on the UI thread, after <paramref name="delay"/>. Arming again replaces what was
    /// armed.</summary>
    void Arm(TimeSpan delay, Action elapsed);

    /// <summary>Forgets what was armed.</summary>
    void Cancel();
}

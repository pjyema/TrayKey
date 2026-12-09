// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.App;
using TrayKey.Tray.Platform;

namespace TrayKey.Tray.Animation;

/// <summary>Whether the panel may move: Windows' own <i>Animation effects</i> switch (Settings > Accessibility > Visual effects), which people with
/// vestibular disorders, or a slow machine, turn off for every app. The person's own setting (<see cref="TraySettings.AnimatePanel"/>) is
/// the other half: motion needs both. The panel re-reads this when Windows says a preference changed.</summary>
internal static class MotionPreference
{
    private const uint GetClientAreaAnimation = 0x1042;

    /// <summary>Whether Windows lets programs animate. If it cannot say, yes: an unreadable switch is not a person's choice to stop.</summary>
    internal static bool WindowsAnimates() =>
        User32.SystemParametersInfoW(GetClientAreaAnimation, 0, out int on, 0) ? on != 0 : true;
}

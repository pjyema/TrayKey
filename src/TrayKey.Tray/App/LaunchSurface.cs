// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.App;

/// <summary>What the app puts on screen by itself when it starts.</summary>
internal enum LaunchSurface
{
    Nothing,

    /// <summary>The panel, at the tray: the person asked for it (<see cref="TraySettings.ShowPanelOnStart"/>).</summary>
    Panel,

    Welcome,
}

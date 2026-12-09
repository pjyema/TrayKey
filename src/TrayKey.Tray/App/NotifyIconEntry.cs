// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.App;

/// <summary>One icon Explorer remembers under <c>HKCU\Control Panel\NotifyIconSettings</c>: the subkey's name (an opaque number of Explorer's), the
/// program it belongs to, and <c>IsPromoted</c> (1 by the clock, 0 under the ^ after a choice, absent when nobody ever chose).</summary>
internal sealed record NotifyIconEntry(string Id, string ExecutablePath, int? IsPromoted);

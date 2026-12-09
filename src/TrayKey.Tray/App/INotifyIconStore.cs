// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.App;

/// <summary>Explorer's per-icon settings, as far as the app touches them: read the entries, and set one to show by the clock. A test gives a
/// fake.</summary>
internal interface INotifyIconStore
{
    /// <summary>Whether this Windows keeps per-icon settings at all.</summary>
    bool Exists { get; }

    IReadOnlyList<NotifyIconEntry> Entries();

    /// <summary>Sets the entry named <paramref name="id"/> to show by the clock.</summary>
    void Promote(string id);
}

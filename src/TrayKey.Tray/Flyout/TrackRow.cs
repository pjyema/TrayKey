// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Flyout;

/// <summary>One line of the track list: the track it stands for (handed back when it is chosen), its "Title — Artist" cut to fit a menu,
/// and "8A · 128 BPM" or empty for what was heard.</summary>
internal sealed record TrackRow(TrackEntry Entry, string Title, string Detail)
{
    public override string ToString() => Detail.Length == 0 ? Title : $"{Title}, {Detail}";
}

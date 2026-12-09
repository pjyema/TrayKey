// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Flyout;

/// <summary>A short message the panel shows above everything else (the missing-model banner, a player that plays unheard, a microphone Windows
/// does not let the app use): a title line, one paragraph for each of the lines and, perhaps, a link.</summary>
internal sealed record PanelNotice(string Title, IReadOnlyList<string> Lines, NoticeLink? Link = null);

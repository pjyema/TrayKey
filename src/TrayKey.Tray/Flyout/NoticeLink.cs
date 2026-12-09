// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Flyout;

/// <summary>A way out a notice offers: a link under its text, and what pressing it does (open a page of Windows' settings).</summary>
internal sealed record NoticeLink(string Text, Action Open);

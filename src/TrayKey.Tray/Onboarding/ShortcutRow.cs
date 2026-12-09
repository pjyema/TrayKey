// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Onboarding;

/// <summary>One row of the shortcut table: what to do, what it does, and the word in <paramref name="What"/> that opens Settings, if one
/// does.</summary>
internal sealed record ShortcutRow(string How, string What, string? Link = null);

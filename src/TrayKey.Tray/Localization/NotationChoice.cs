// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Localization;

internal sealed record NotationChoice(KeyNotationStyle Style, string Text)
{
    public override string ToString() => Text;
}

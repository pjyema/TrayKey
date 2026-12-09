// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Localization;

/// <summary>One entry of the language box: the tag it chooses (<c>null</c>: follow Windows) and the words it shows.</summary>
internal sealed record LanguageChoice(string? Tag, string Text)
{
    public override string ToString() => Text;
}

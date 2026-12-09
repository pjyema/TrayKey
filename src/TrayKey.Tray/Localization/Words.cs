// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;

namespace TrayKey.Tray.Localization;

/// <summary>Puts values into a text from the resources (<c>Strings</c>).</summary>
internal static class Words
{
    /// <summary><paramref name="format"/> with its <c>{0}</c>, <c>{1}</c> filled in. Always the invariant culture: a number keeps its
    /// point whatever the language ("128.0 BPM"), and the words around it come from the resource.</summary>
    public static string Format(string format, params object?[] arguments) => string.Format(CultureInfo.InvariantCulture, format, arguments);
}

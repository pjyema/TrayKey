// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;

namespace TrayKey.Tray.Tests;

/// <summary>
/// Makes a language the calling thread's UI culture for the length of a <c>using</c>, and puts back the one it found. Only the thread:
/// a test runs on one, so another test, running on its own, is never in this language. Keep what is inside synchronous, because
/// the culture belongs to a thread and an <c>await</c> may continue on another.
/// </summary>
internal static class LanguageScope
{
    public static IDisposable Use(UiLanguage language)
    {
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(language.Tag);
        return new Restore(before);
    }

    private sealed class Restore(CultureInfo before) : IDisposable
    {
        public void Dispose() => CultureInfo.CurrentUICulture = before;
    }
}

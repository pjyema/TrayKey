// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;

namespace TrayKey.Tray.Localization;

/// <summary>A language the app can show its words in, and how that language names a key. The tag is a neutral BCP-47 name ("es", never "es-ES")
/// because the runtime is globalization-invariant: every culture's parent is the invariant culture, so "es-ES" would never fall back to
/// the "es" satellite and would show English. Windows' own tags are mapped by <see cref="Resolve"/>, and making the culture at all needs
/// <c>PredefinedCulturesOnly=false</c> (<c>Directory.Build.props</c>). Nothing here reads Windows (<see cref="WindowsLanguages"/> does,
/// once, at start), so a test never depends on the machine.</summary>
internal sealed record UiLanguage(string Tag, string Name, KeyNameLanguage NameLanguage)
{
    public static readonly UiLanguage English = new("en", "English", KeyNameLanguage.English);

    public static readonly UiLanguage Spanish = new("es", "Español", KeyNameLanguage.Spanish);

    /// <summary>Accented, bracketed and about a third longer than English (<c>tools/l10n/make-pseudo.ps1</c>): it shows a word that was never
    /// moved to the resources and a label that cannot grow. For tests and the snapshot tool; never offered to a person.</summary>
    public static readonly UiLanguage Pseudo = new("qps-ploc", "Pseudo", KeyNameLanguage.English);

    public static IReadOnlyList<UiLanguage> Supported { get; } = [English, Spanish];

    public static UiLanguage? FromTag(string? tag) =>
        Supported.FirstOrDefault(language => string.Equals(language.Tag, tag, StringComparison.OrdinalIgnoreCase));

    /// <summary>As <see cref="FromTag"/>, and <see cref="Pseudo"/> too: for the developer tools' <c>--language</c>.</summary>
    public static UiLanguage? ForTools(string? tag) =>
        string.Equals(tag, Pseudo.Tag, StringComparison.OrdinalIgnoreCase) ? Pseudo : FromTag(tag);

    /// <summary>The language to show: the one chosen, if it is supported; otherwise the first of Windows' display languages (in the order
    /// the person ranks them) whose primary subtag is supported ("es-MX" is Spanish); otherwise English. A choice that is not
    /// supported, as from a file edited by hand, means "follow Windows".</summary>
    public static UiLanguage Resolve(string? chosen, IReadOnlyList<string> windows)
    {
        if (FromTag(chosen) is { } picked)
        {
            return picked;
        }

        foreach (string tag in windows)
        {
            int cut = tag.IndexOfAny(['-', '_']);
            if (FromTag(cut < 0 ? tag : tag[..cut]) is { } match)
            {
                return match;
            }
        }

        return English;
    }

    /// <summary>Makes this the language of the app's words: the calling thread now and every thread made after it. Call it before anything is
    /// shown. The culture is the neutral one, so its resources are found (see the remarks).</summary>
    public static void Apply(UiLanguage language)
    {
        var culture = new CultureInfo(language.Tag);
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }

    /// <summary>The language the calling thread's words are in now. A culture that is not one of ours (the invariant one, before
    /// <see cref="Apply"/>) is English.</summary>
    public static UiLanguage Current => ForTools(CultureInfo.CurrentUICulture.Name) ?? English;
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Music;

/// <summary>The language a key's <em>name</em> is written in: a convention, not a phrase (a person who reads "Sol mayor" thinks
/// of G major). Codes, the Camelot wheel, Open Key and the note letters under the bars are not names and never change.</summary>
public enum KeyNameLanguage
{
    /// <summary>Letters: "A minor", "D♭ major".</summary>
    English,

    /// <summary>Fixed do: "La menor", "Re♭ mayor". The same for Italian, French and Portuguese with their own words.</summary>
    Spanish,
}

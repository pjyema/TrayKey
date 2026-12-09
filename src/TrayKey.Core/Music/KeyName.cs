// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Music;

/// <summary>A key's name in one language, as parts, because the panel draws the tonic, its sign and the mode separately and the
/// screen, the clipboard and a screen reader want different forms of the same name.</summary>
/// <param name="Tonic">The note's name without its sign: "D", "Re", "Sol".</param>
/// <param name="Accidental">"♭" or "♯", or <c>null</c> for a natural note.</param>
/// <param name="Mode">"major", "mayor".</param>
/// <param name="Plain">With the sign in ASCII or in words, for the clipboard and a plain-text log: "Db major", "Re bemol mayor".</param>
/// <param name="Spoken">With the sign in words, for a screen reader: "D flat major", "Re bemol mayor".</param>
/// <param name="InSentence">As it reads in the middle of a sentence: Spanish writes a note's name in lower case there ("la menor").</param>
public sealed record KeyName(string Tonic, char? Accidental, string Mode, string Plain, string Spoken, string InSentence)
{
    /// <summary>For the screen, where the sign is drawn as the tile draws it: "D♭ major", "Si♭ menor".</summary>
    public string Display => Join(Tonic, Accidental, Mode);

    internal static string Join(string tonic, char? accidental, string mode) =>
        accidental is { } sign ? $"{tonic}{sign} {mode}" : $"{tonic} {mode}";
}

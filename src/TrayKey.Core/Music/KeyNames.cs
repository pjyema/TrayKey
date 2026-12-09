// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Music;

/// <summary>Writes keys the way musicians and DJ software do: the counterpart of <see cref="KeyNotation"/>, which
/// reads them.</summary>
/// <remarks>
/// The spelling is the conventional one, not S-KEY's (that is <see cref="MusicalKey.Name"/>, kept as data):
/// a major key takes the flat side for D♭, E♭, A♭ and B♭ and F♯ on the sharp side, a minor key takes C♯,
/// F♯ and G♯ but E♭ and B♭; <see cref="Accidentals"/> overrides that with sharps or flats throughout. Every notation this writes,
/// <see cref="KeyNotation.TryParse"/> reads back.
/// </remarks>
public static class KeyNames
{
    private static readonly string[] MajorTonics = ["C", "D♭", "D", "E♭", "E", "F", "F♯", "G", "A♭", "A", "B♭", "B"];
    private static readonly string[] MinorTonics = ["C", "C♯", "D", "E♭", "E", "F", "F♯", "G", "G♯", "A", "B♭", "B"];

    private static readonly System.Collections.ObjectModel.ReadOnlyCollection<string> SharpNotes =
        Array.AsReadOnly<string>(["C", "C♯", "D", "D♯", "E", "F", "F♯", "G", "G♯", "A", "A♯", "B"]);
    private static readonly System.Collections.ObjectModel.ReadOnlyCollection<string> FlatNotes =
        Array.AsReadOnly<string>(["C", "D♭", "D", "E♭", "E", "F", "G♭", "G", "A♭", "A", "B♭", "B"]);

    // The tonics whose key signature has flats. F♯ major and the sharp minors (E, B, F♯, C♯, G♯) do not, and
    // C major and A minor have none at all, which then take sharps for the notes outside the scale.
    private static readonly HashSet<int> FlatMajorTonics = [1, 3, 5, 8, 10];
    private static readonly HashSet<int> FlatMinorTonics = [0, 2, 3, 5, 7, 10];

    /// <summary>The twelve notes as a key would spell them, C first: flats in a key that has flats in its signature, sharps
    /// otherwise, so A♭ major reads "B♭, C, D♭" and not "A♯, C, C♯". <c>null</c> when no key is known: sharps. A chosen
    /// <paramref name="accidentals"/> other than <see cref="Accidentals.Automatic"/> names all twelve that way.</summary>
    public static IReadOnlyList<string> NoteNames(MusicalKey? key, bool ascii = false, Accidentals accidentals = Accidentals.Automatic)
    {
        bool flats = accidentals switch
        {
            Accidentals.Sharps => false,
            Accidentals.Flats => true,
            _ => key is { } known && (known.Mode == KeyMode.Major ? FlatMajorTonics : FlatMinorTonics).Contains(known.PitchClass),
        };
        IReadOnlyList<string> names = flats ? FlatNotes : SharpNotes;
        return ascii ? [.. names.Select(name => name.Replace('♭', 'b').Replace('♯', '#'))] : names;
    }

    /// <summary>The key in the chosen notation. <paramref name="ascii"/> spells accidentals with # and b.</summary>
    public static string Format(MusicalKey key, KeyNotationStyle style, bool ascii = false, Accidentals accidentals = Accidentals.Automatic) =>
        style switch
        {
            KeyNotationStyle.Musical => Musical(key, ascii, accidentals),
            KeyNotationStyle.Camelot => key.Camelot,
            KeyNotationStyle.OpenKey => key.OpenKey,
            _ => throw new ArgumentOutOfRangeException(nameof(style), style, "Unknown notation."),
        };

    /// <summary>"A minor" or "D♭ major"; with <paramref name="ascii"/>, "Db major". English: <see cref="Name"/> says it in another
    /// language.</summary>
    public static string Musical(MusicalKey key, bool ascii = false, Accidentals accidentals = Accidentals.Automatic)
    {
        KeyName name = Name(key, KeyNameLanguage.English, accidentals);
        return ascii ? name.Plain : name.Display;
    }

    // Fixed do, indexed by the letter's distance from A (La Si Do Re Mi Fa Sol): the notes are the same ones, only called
    // another way, so the spelling (which keys take flats) stays the table above's and only the words change.
    private static readonly string[] SpanishNotes = ["La", "Si", "Do", "Re", "Mi", "Fa", "Sol"];

    /// <summary>The key's name the way a musician who speaks <paramref name="language"/> writes it: "G major" in English and "Sol
    /// mayor" in Spanish. The tonic is the key's own spelling, never respelled; codes are not names and do not come from here.</summary>
    public static KeyName Name(MusicalKey key, KeyNameLanguage language, Accidentals accidentals = Accidentals.Automatic)
    {
        string tonic = Tonic(key, accidentals: accidentals);
        char letter = tonic[0];
        char? sign = tonic.Length > 1 ? tonic[1] : null;
        bool major = key.Mode == KeyMode.Major;

        switch (language)
        {
            case KeyNameLanguage.English:
                {
                    string mode = major ? "major" : "minor";
                    string display = KeyName.Join(tonic[..1], sign, mode);
                    return new KeyName(
                        tonic[..1], sign, mode, Plain: Tonic(key, ascii: true, accidentals) + " " + mode,
                        Spoken: $"{SpokenWords(tonic, language)} {mode}", InSentence: display);
                }

            case KeyNameLanguage.Spanish:
                {
                    string note = SpanishNotes[letter - 'A'];
                    string mode = major ? "mayor" : "menor";
                    string spoken = $"{SpokenWords(tonic, language)} {mode}";
                    return new KeyName(
                        note, sign, mode, Plain: spoken, Spoken: spoken, InSentence: KeyName.Join(note.ToLowerInvariant(), sign, mode));
                }

            default:
                throw new ArgumentOutOfRangeException(nameof(language), language, "Unknown language.");
        }
    }

    /// <summary>One of the twelve notes as a screen reader says it, spelled the way <paramref name="key"/> spells its notes: "F sharp", "Re bemol".
    /// For a chord's root, where the key is the section of the song the chord is in.</summary>
    public static string SpokenNote(MusicalKey? key, int pitchClass, KeyNameLanguage language, Accidentals accidentals = Accidentals.Automatic) =>
        SpokenWords(NoteNames(key, accidentals: accidentals)[pitchClass], language);

    /// <summary>A note's name with its sign in words: "D flat", "Fa sostenido".</summary>
    private static string SpokenWords(string tonic, KeyNameLanguage language)
    {
        char? sign = tonic.Length > 1 ? tonic[1] : null;
        return language switch
        {
            KeyNameLanguage.English => tonic[..1] + (sign switch { '♭' => " flat", '♯' => " sharp", _ => string.Empty }),
            KeyNameLanguage.Spanish => SpanishNotes[tonic[0] - 'A'] + (sign switch { '♭' => " bemol", '♯' => " sostenido", _ => string.Empty }),
            _ => throw new ArgumentOutOfRangeException(nameof(language), language, "Unknown language."),
        };
    }

    /// <summary>The short form musicians write in a chord chart: "Am", "F♯m", "D♭" (a major key is its tonic alone).</summary>
    public static string ChordName(MusicalKey key, bool ascii = false, Accidentals accidentals = Accidentals.Automatic) =>
        Tonic(key, ascii, accidentals) + (key.Mode == KeyMode.Minor ? "m" : string.Empty);

    /// <summary>The compact code a badge, a chip or an icon can hold: "8A" on the Camelot wheel, "1m" on Open Key, or the
    /// short musical name ("Am") for someone who does not think in wheels.</summary>
    public static string Code(MusicalKey key, KeyNotationStyle style, bool ascii = false, Accidentals accidentals = Accidentals.Automatic) =>
        style switch
        {
            KeyNotationStyle.Musical => ChordName(key, ascii, accidentals),
            KeyNotationStyle.Camelot => key.Camelot,
            KeyNotationStyle.OpenKey => key.OpenKey,
            _ => throw new ArgumentOutOfRangeException(nameof(style), style, "Unknown notation."),
        };

    /// <summary>Just the tonic: "D♭"; with <paramref name="ascii"/>, "Db". For where the mode is shown apart.</summary>
    public static string Tonic(MusicalKey key, bool ascii = false, Accidentals accidentals = Accidentals.Automatic)
    {
        string tonic = accidentals switch
        {
            Accidentals.Sharps => SharpNotes[key.PitchClass],
            Accidentals.Flats => FlatNotes[key.PitchClass],
            _ => (key.Mode == KeyMode.Major ? MajorTonics : MinorTonics)[key.PitchClass],
        };
        return ascii ? tonic.Replace('♭', 'b').Replace('♯', '#') : tonic;
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Music;

namespace TrayKey.Core.Chords;

/// <summary>
/// Writes chords the way a chart does: "Am", "D♭", "F♯m". The root is spelled as the key on show spells it
/// (<see cref="KeyNames.NoteNames"/>), so a chord agrees with the labels under the notes view's bars: in A♭ major, D♭ minor is
/// "D♭m", never "C♯m". Never Camelot or Open Key: those name keys, and an A minor chord shown as "8A" would read as a key. The words
/// around a chord belong to the app's resources, not here.
/// </summary>
public static class ChordNames
{
    /// <summary>What a chord that is not there looks like: a dash, where a chart writes N.</summary>
    public const string NoChord = "—";

    /// <summary>The same for the log and the command line, which write ASCII.</summary>
    public const string NoChordAscii = "N";

    /// <summary>
    /// "Am", "B♭", "F♯m". With a <paramref name="key"/> the root is spelled as that key spells its notes; with none, as the key of the
    /// same name is (<see cref="KeyNames.ChordName"/>: "B♭", "C♯m", "E♭m"). <paramref name="accidentals"/> chooses sharps or flats throughout,
    /// as it does for keys. <c>null</c> is no chord.
    /// </summary>
    public static string Name(Chord? chord, MusicalKey? key = null, bool ascii = false, Accidentals accidentals = Accidentals.Automatic)
    {
        if (chord is not { } known)
        {
            return ascii ? NoChordAscii : NoChord;
        }

        return key is null
            ? RootOfTheSameName(known, ascii, accidentals) + Suffix(known.Quality)
            : KeyNames.NoteNames(key, ascii, accidentals)[known.Root] + Suffix(known.Quality);
    }

    /// <summary>The root spelled as the key of the same name is. <see cref="KeyNames.ChordName"/> writes a minor key with its "m",
    /// which is the suffix's to say, not the root's.</summary>
    private static string RootOfTheSameName(Chord chord, bool ascii, Accidentals accidentals)
    {
        string name = KeyNames.ChordName(KeyOfTheSameName(chord), ascii, accidentals);
        return chord.Mode == KeyMode.Minor && name.EndsWith('m') ? name[..^1] : name;
    }

    /// <summary>The key a chart writes this chord's root the way: the spelling to use when no key is on show.</summary>
    private static MusicalKey KeyOfTheSameName(Chord chord) =>
        new(chord.Root, chord.Mode);

    /// <summary>What follows the root: nothing for major, "m" for minor, and the usual chart suffixes for the rest (the same in ASCII).</summary>
    private static string Suffix(ChordQuality quality) => quality switch
    {
        ChordQuality.Major => string.Empty,
        ChordQuality.Minor => "m",
        ChordQuality.Seventh => "7",
        ChordQuality.MajorSeventh => "maj7",
        ChordQuality.MinorSeventh => "m7",
        ChordQuality.Sus2 => "sus2",
        ChordQuality.Sus4 => "sus4",
        ChordQuality.Diminished => "dim",
        ChordQuality.Augmented => "aug",
        _ => throw new ArgumentOutOfRangeException(nameof(quality), quality, null),
    };
}

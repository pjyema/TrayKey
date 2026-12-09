// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Chords;

namespace TrayKey.Evaluation;

/// <summary>
/// Chord labels in Harte's syntax (<c>A:min</c>, <c>Bb:maj7</c>, <c>C:7/3</c>, <c>N</c>, <c>X</c>), read the way <c>mir_eval</c> reads them, so
/// that the scores here equal its. A label that the grammar allows but mir_eval cannot encode (<c>C:aug7</c>, <c>C:maj11</c>) is refused
/// here too: reading it as something else would score differently.
/// </summary>
public static class HarteLabel
{
    // mir_eval's QUALITIES, as the semitones above the root that sound. The shorthands of Harte's grammar that are missing here
    // (aug7, maj11) are the ones mir_eval refuses.
    private static readonly Dictionary<string, int> Qualities = new()
    {
        ["maj"] = Bits(0, 4, 7),
        ["min"] = Bits(0, 3, 7),
        ["aug"] = Bits(0, 4, 8),
        ["dim"] = Bits(0, 3, 6),
        ["sus4"] = Bits(0, 5, 7),
        ["sus2"] = Bits(0, 2, 7),
        ["7"] = Bits(0, 4, 7, 10),
        ["maj7"] = Bits(0, 4, 7, 11),
        ["min7"] = Bits(0, 3, 7, 10),
        ["minmaj7"] = Bits(0, 3, 7, 11),
        ["maj6"] = Bits(0, 4, 7, 9),
        ["min6"] = Bits(0, 3, 7, 9),
        ["dim7"] = Bits(0, 3, 6, 9),
        ["hdim7"] = Bits(0, 3, 6, 10),
        ["maj9"] = Bits(0, 4, 7, 11),
        ["min9"] = Bits(0, 3, 7, 10),
        ["9"] = Bits(0, 4, 7, 10),
        ["min11"] = Bits(0, 3, 7, 10),
        ["11"] = Bits(0, 4, 7, 10),
        ["maj13"] = Bits(0, 4, 7, 11),
        ["min13"] = Bits(0, 3, 7, 10),
        ["13"] = Bits(0, 4, 7, 10),
        ["1"] = Bits(0),
        ["5"] = Bits(0, 7),
        [string.Empty] = 0,
    };

    // When extended chords are folded (mir_eval's reduce_extended_chords): the plain quality they stand on, and the upper voices they add.
    private static readonly Dictionary<string, (string Quality, string[] Added)> Reduced = new()
    {
        ["minmaj7"] = ("min", ["7"]),
        ["maj9"] = ("maj7", ["9"]),
        ["min9"] = ("min7", ["9"]),
        ["9"] = ("7", ["9"]),
        ["11"] = ("7", ["9", "11"]),
        ["min11"] = ("min7", ["9", "11"]),
        ["13"] = ("7", ["9", "11", "13"]),
        ["maj13"] = ("maj7", ["9", "11", "13"]),
        ["min13"] = ("min7", ["9", "11", "13"]),
    };

    // Scale degrees 1 to 13 in semitones above the root.
    private static readonly int[] DegreeSemitones = [0, 2, 4, 5, 7, 9, 11, 12, 14, 16, 17, 19, 21];

    // The pitch classes of A B C D E F G.
    private static readonly int[] LetterSemitones = [9, 11, 0, 2, 4, 5, 7];

    /// <summary>
    /// Reads a label. <paramref name="reduceExtended"/> folds ninths, elevenths and thirteenths into the octave the way mir_eval does when it
    /// merges neighbouring intervals for the segmentation scores; the comparisons are made without it.
    /// </summary>
    /// <returns>Whether it is a label mir_eval would encode.</returns>
    public static bool TryParse(string? label, out HarteChord chord, bool reduceExtended = false)
    {
        chord = default;
        if (string.IsNullOrEmpty(label))
        {
            return false;
        }

        if (label is "N" or "X")
        {
            chord = new HarteChord(-1, 0, -1, IsUnscored: label == "X");
            return true;
        }

        string body = label;
        int bass = 0;
        int slash = label.IndexOf('/', StringComparison.Ordinal);
        if (slash >= 0)
        {
            body = label[..slash];
            if (!TryDegree(label[(slash + 1)..], allowOmission: false, out int bassSemitone, out _))
            {
                return false;
            }

            bass = Mod12(bassSemitone);
        }

        if (!TryRoot(body, out int root, out int used))
        {
            return false;
        }

        if (!TryQualityAndDegrees(body[used..], out string quality, out HashSet<string> degrees))
        {
            return false;
        }

        if (reduceExtended && Reduced.TryGetValue(quality, out (string Quality, string[] Added) reduced))
        {
            quality = reduced.Quality;
            degrees.UnionWith(reduced.Added);
        }

        if (!Qualities.TryGetValue(quality, out int notes))
        {
            return false;
        }

        // The quality's notes, plus the root, plus each added degree and minus each omitted one, then every note that is left sounding.
        var counts = new int[12];
        for (int semitone = 0; semitone < 12; semitone++)
        {
            counts[semitone] = (notes >> semitone) & 1;
        }

        counts[0] = 1;
        foreach (string degree in degrees)
        {
            TryDegree(degree, allowOmission: true, out int semitones, out bool omitted);
            if (semitones < 12 || reduceExtended)
            {
                counts[Mod12(semitones)] += omitted ? -1 : 1;
            }
        }

        int intervals = 0;
        for (int semitone = 0; semitone < 12; semitone++)
        {
            if (counts[semitone] > 0)
            {
                intervals |= 1 << semitone;
            }
        }

        chord = new HarteChord(root, intervals | (1 << bass), bass, IsUnscored: false);
        return true;
    }

    /// <summary>The label for a chord of the app: <c>A:min</c>, <c>C#:maj</c>, or <c>N</c> for none. Roots are written with sharps.</summary>
    public static string Format(Chord? chord) =>
        chord is { } known ? $"{KeyNames.NoteNames(null, ascii: true)[known.Root]}:{(known.Quality == ChordQuality.Minor ? "min" : "maj")}" : "N";

    private static int Bits(params int[] semitones) => semitones.Aggregate(0, (bits, semitone) => bits | (1 << semitone));

    private static int Mod12(int value) => ((value % 12) + 12) % 12;

    /// <summary>A root: a letter A-G and then flats or sharps, not both.</summary>
    private static bool TryRoot(string text, out int root, out int used)
    {
        root = 0;
        used = 0;
        if (text.Length == 0 || text[0] is < 'A' or > 'G')
        {
            return false;
        }

        root = LetterSemitones[text[0] - 'A'];
        used = 1;
        if (text.Length > 1 && text[1] is 'b' or '#')
        {
            char accidental = text[1];
            while (used < text.Length && text[used] == accidental)
            {
                root += accidental == '#' ? 1 : -1;
                used++;
            }
        }

        root = Mod12(root);
        return true;
    }

    /// <summary>What follows the root: nothing (a major chord), <c>:quality</c>, <c>:quality(degrees)</c> or <c>:(degrees)</c>.</summary>
    private static bool TryQualityAndDegrees(string text, out string quality, out HashSet<string> degrees)
    {
        degrees = [];
        quality = "maj";
        if (text.Length == 0)
        {
            return true;
        }

        if (text[0] != ':' || text.Length == 1)
        {
            return false;
        }

        string rest = text[1..];
        int open = rest.IndexOf('(', StringComparison.Ordinal);
        string name = open < 0 ? rest : rest[..open];
        if (open >= 0)
        {
            if (!rest.EndsWith(')') || !TryDegrees(rest[(open + 1)..^1], degrees))
            {
                return false;
            }
        }

        if (name.Length == 0)
        {
            // Degrees with no quality: the chord is only those notes (and the root).
            quality = string.Empty;
            return open >= 0;
        }

        quality = name;
        return Qualities.ContainsKey(name);
    }

    /// <summary>A comma-separated list of scale degrees, each with an optional leading <c>*</c> that takes it out.</summary>
    private static bool TryDegrees(string text, HashSet<string> degrees)
    {
        foreach (string degree in text.Split(','))
        {
            if (!TryDegree(degree, allowOmission: true, out _, out _))
            {
                return false;
            }

            degrees.Add(degree);
        }

        return degrees.Count > 0;
    }

    /// <summary>A scale degree, 1 to 13, with flats or sharps before it: <c>3</c>, <c>b7</c>, <c>#11</c>, and with
    /// <paramref name="allowOmission"/> <c>*3</c>.</summary>
    private static bool TryDegree(string text, bool allowOmission, out int semitones, out bool omitted)
    {
        semitones = 0;
        omitted = allowOmission && text.StartsWith('*');
        string rest = omitted ? text[1..] : text;

        int offset = 0;
        int digits = 0;
        if (rest.Length > 0 && rest[0] is 'b' or '#')
        {
            char accidental = rest[0];
            while (digits < rest.Length && rest[digits] == accidental)
            {
                offset += accidental == '#' ? 1 : -1;
                digits++;
            }
        }

        string number = rest[digits..];
        if (number.Length is 0 or > 2 || number[0] == '0' || !number.All(char.IsAsciiDigit)
            || !int.TryParse(number, out int degree) || degree is < 1 or > 13)
        {
            return false;
        }

        semitones = DegreeSemitones[degree - 1] + offset;
        return true;
    }
}

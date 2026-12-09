// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Music;

/// <summary>A major or minor key, identified by tonic pitch class and mode. <see cref="Index"/> defines this project's <b>canonical</b> 0-23
/// ordering (majors 0-11, then minors 12-23, both from C); a detector with another ordering, S-KEY notably
/// (<c>TrayKey.KeyDetection.SKeyLabelMap</c>), translates at its boundary.</summary>
public readonly record struct MusicalKey(int PitchClass, KeyMode Mode)
{
    /// <summary>Number of distinct keys: 12 pitch classes x 2 modes.</summary>
    public const int Count = 24;

    /// <summary>Pitch-class spellings, matching the labels S-KEY itself ships in <c>skey-keys.json</c>
    /// (sharps throughout except B-flat) so that our display never contradicts the model's own
    /// vocabulary.</summary>
    private static readonly string[] PitchClassNames =
        ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "Bb", "B"];

    /// <summary>Tonic pitch class, 0 = C through 11 = B.</summary>
    public int PitchClass { get; } = PitchClass is >= 0 and < 12
        ? PitchClass
        : throw new ArgumentOutOfRangeException(nameof(PitchClass), PitchClass, "Pitch class must be 0-11.");

    /// <summary>Position in this project's canonical 0-23 ordering.</summary>
    public int Index => PitchClass + (Mode == KeyMode.Minor ? 12 : 0);

    /// <summary>The name as data: "A minor", spelled the way S-KEY's own labels are (sharps, and B-flat). It is what
    /// the eval files, the logs and the CLI carry, so it never changes with the display notation. For the
    /// screen, use <see cref="KeyNames"/>.</summary>
    public string Name => $"{PitchClassNames[PitchClass]} {(Mode == KeyMode.Major ? "major" : "minor")}";

    /// <summary>Camelot wheel notation, e.g. "8A" for A minor. Harmonic mixing moves between adjacent
    /// numbers or between the A/B of the same number, which is why DJs prefer it to key names.</summary>
    public string Camelot => $"{CamelotNumber}{(Mode == KeyMode.Major ? 'B' : 'A')}";

    /// <summary>The number part of <see cref="Camelot"/>, 1-12. A key and its relative share it; adjacent
    /// numbers are a fifth apart.</summary>
    public int CamelotNumber
    {
        get
        {
            // The wheel is the circle of fifths rotated so that C major lands on 8B. A minor key
            // shares its number with its relative major, whose tonic is three semitones higher.
            int pitchClassOfRelativeMajor = Mode == KeyMode.Major ? PitchClass : (PitchClass + 3) % 12;
            return (((pitchClassOfRelativeMajor * 7) + 7) % 12) + 1;
        }
    }

    /// <summary>Open Key notation, e.g. "1m" for A minor and "1d" for C major (d for dur, m for moll). The same
    /// wheel as Camelot, numbered from C major instead of from B major.</summary>
    public string OpenKey => $"{OpenKeyNumber}{(Mode == KeyMode.Major ? 'd' : 'm')}";

    /// <summary>The number part of <see cref="OpenKey"/>, 1-12: C major and A minor are 1.</summary>
    public int OpenKeyNumber => ((CamelotNumber + 4) % 12) + 1;

    /// <summary>Steps from the tonic to each note of the major scale, and of the natural minor scale.</summary>
    private static readonly int[] MajorSteps = [0, 2, 4, 5, 7, 9, 11];
    private static readonly int[] MinorSteps = [0, 2, 3, 5, 7, 8, 10];

    /// <summary>The seven pitch classes of the key's scale, tonic first: the major scale, or the natural minor (which has
    /// exactly the notes of the relative major, so A minor and C major share a set). Real minor-key music also
    /// raises the seventh now and then; that note is an accidental, and this is the scale.</summary>
    public IReadOnlyList<int> Scale
    {
        get
        {
            int[] steps = Mode == KeyMode.Major ? MajorSteps : MinorSteps;
            var notes = new int[steps.Length];
            for (int i = 0; i < steps.Length; i++)
            {
                notes[i] = (PitchClass + steps[i]) % 12;
            }

            return notes;
        }
    }

    /// <summary>Whether a pitch class is one of the seven notes of the key's <see cref="Scale"/>.</summary>
    public bool IsInScale(int pitchClass) => Scale.Contains(((pitchClass % 12) + 12) % 12);

    /// <summary>The relative minor of a major key, or the relative major of a minor key.</summary>
    public MusicalKey Relative => Mode == KeyMode.Major
        ? new MusicalKey((PitchClass + 9) % 12, KeyMode.Minor)
        : new MusicalKey((PitchClass + 3) % 12, KeyMode.Major);

    /// <summary>The key with a given Camelot number (1-12) and mode (A = minor, B = major).</summary>
    public static MusicalKey FromCamelot(int number, KeyMode mode)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(number, 12);

        // Inverse of CamelotNumber: number = ((pc * 7 + 7) mod 12) + 1, and 7 is its own inverse
        // mod 12, so the relative major's pc = 7 * (number - 8) mod 12.
        int majorPitchClass = (((7 * (number - 8)) % 12) + 12) % 12;
        return mode == KeyMode.Major
            ? new MusicalKey(majorPitchClass, KeyMode.Major)
            : new MusicalKey((majorPitchClass + 9) % 12, KeyMode.Minor);
    }

    /// <summary>The key with a given Open Key number (1-12) and mode (d = major, m = minor).</summary>
    public static MusicalKey FromOpenKey(int number, KeyMode mode)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(number, 12);
        return FromCamelot(((number + 6) % 12) + 1, mode);
    }

    /// <summary>Reconstructs a key from its canonical <see cref="Index"/>.</summary>
    public static MusicalKey FromIndex(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
        return new MusicalKey(index % 12, index < 12 ? KeyMode.Major : KeyMode.Minor);
    }

    /// <summary>All 24 keys in canonical order.</summary>
    public static IEnumerable<MusicalKey> All() => Enumerable.Range(0, Count).Select(FromIndex);

    public override string ToString() => Name;
}

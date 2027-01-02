// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Chords;

/// <summary>
/// The 25 classes a chord model scores, TrayKey's own and madmom's: the twelve majors from A, the twelve minors from A, then no chord. This is
/// the models' own order, not <see cref="Chord"/>'s (which starts at C): the translation is here, at the boundary, and nowhere else.
/// </summary>
public static class ChordClasses
{
    /// <summary>Number of classes: 24 chords and no chord.</summary>
    public const int Count = 25;

    /// <summary>The class of "no chord".</summary>
    public const int NoChord = 24;

    private static readonly string[] RootsFromA = ["A", "A#", "B", "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#"];

    /// <summary>The class names as the model's own file writes them (Harte's syntax): <c>A:maj</c> ... <c>G#:min</c>, then <c>N</c>.</summary>
    public static IReadOnlyList<string> Labels { get; } =
    [
        .. RootsFromA.Select(root => $"{root}:maj"),
        .. RootsFromA.Select(root => $"{root}:min"),
        "N",
    ];

    /// <summary>The chord of class <paramref name="index"/>, or <c>null</c> for no chord.</summary>
    public static Chord? ToChord(int index)
    {
        if (index is < 0 or >= Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, "A chord class is 0-24.");
        }

        if (index == NoChord)
        {
            return null;
        }

        return new Chord((index + 9) % 12, index < 12 ? ChordQuality.Major : ChordQuality.Minor);
    }

    /// <summary>The class of <paramref name="chord"/>, or <see cref="NoChord"/> for <c>null</c>.</summary>
    public static int FromChord(Chord? chord) =>
        chord is { } value ? ((value.Root + 3) % 12) + (value.Quality == ChordQuality.Minor ? 12 : 0) : NoChord;
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-FileCopyrightText: 2014 Colin Raffel
// SPDX-License-Identifier: GPL-3.0-or-later AND MIT
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Chords;

namespace TrayKey.Evaluation;

/// <summary>
/// A chord label as <c>mir_eval</c> encodes it: the root, which semitones above the root sound, and the bass. Equality is mir_eval's:
/// two labels are the same chord when all three agree, however they were written.
/// </summary>
/// <param name="Root">The root's pitch class, 0-11, or -1 for <c>N</c> and <c>X</c>.</param>
/// <param name="Intervals">Bit <c>i</c> is set when the semitone <c>i</c> above the root sounds, i from 0 to 11.</param>
/// <param name="Bass">The bass, in semitones above the root (0 for a root position chord), or -1 for <c>N</c> and <c>X</c>.</param>
/// <param name="IsUnscored"><c>X</c>: a chord that was left out of the annotation. mir_eval encodes it unlike any real chord.</param>
public readonly record struct HarteChord(int Root, int Intervals, int Bass, bool IsUnscored)
{
    // The first eight semitones above the root are all the major-minor score looks at: up to the fifth.
    private const int ThroughTheFifth = 0xFF;
    private const int MajorTriad = (1 << 0) | (1 << 4) | (1 << 7);
    private const int MinorTriad = (1 << 0) | (1 << 3) | (1 << 7);

    /// <summary>The semitones through the fifth, which the major-minor comparison is made on.</summary>
    internal int ThroughFifth => Intervals & ThroughTheFifth;

    /// <summary>Whether this is no chord, a major or minor chord, or something the major-minor score leaves out.</summary>
    public HarteKind Kind =>
        IsUnscored ? HarteKind.NotScored
        : Root < 0 ? HarteKind.NoChord
        : ThroughFifth == MajorTriad ? HarteKind.Major
        : ThroughFifth == MinorTriad ? HarteKind.Minor
        : HarteKind.NotScored;

    /// <summary>The chord, if it is major or minor; <c>null</c> for no chord and for anything the app does not name.</summary>
    public Chord? AsChord => Kind switch
    {
        HarteKind.Major => new Chord(Root, ChordQuality.Major),
        HarteKind.Minor => new Chord(Root, ChordQuality.Minor),
        _ => null,
    };
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Music;

namespace TrayKey.Core.Chords;

/// <summary>
/// One of the 24 chords the app can show: a root and whether it is major or minor. "No chord" is not one of them: a reading that
/// has none says so by having no chord (<c>null</c>), the way a key estimate that is not known is <c>null</c>.
/// </summary>
/// <remarks>The ordering follows <see cref="Music.MusicalKey"/>: majors 0-11 then minors 12-23, both starting at C. A model with another ordering
/// translates at its own boundary.</remarks>
public readonly record struct Chord(int Root, ChordQuality Quality)
{
    /// <summary>Number of distinct chords: 12 roots x 2 qualities.</summary>
    public const int Count = 24;

    /// <summary>Root pitch class, 0 = C through 11 = B.</summary>
    public int Root { get; } = Root is >= 0 and < 12
        ? Root
        : throw new ArgumentOutOfRangeException(nameof(Root), Root, "Root must be a pitch class, 0-11.");

    /// <summary>Position in the canonical 0-23 ordering.</summary>
    /// <remarks>Only major and minor have one; -1 for a quality outside the network's 24 chords (a seventh, say).</remarks>
    public int Index => Quality switch
    {
        ChordQuality.Major => Root,
        ChordQuality.Minor => Root + 12,
        _ => -1,
    };

    /// <summary>The tonality the colour and spoken name use: minor for a minor, minor seventh or diminished chord, major for the rest.</summary>
    public KeyMode Mode => Quality is ChordQuality.Minor or ChordQuality.MinorSeventh or ChordQuality.Diminished ? KeyMode.Minor : KeyMode.Major;

    /// <summary>The chord at <paramref name="index"/> in the canonical ordering.</summary>
    public static Chord FromIndex(int index) =>
        index is >= 0 and < Count
            ? new Chord(index % 12, index < 12 ? ChordQuality.Major : ChordQuality.Minor)
            : throw new ArgumentOutOfRangeException(nameof(index), index, "Chord index must be 0-23.");
}

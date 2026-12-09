// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

public class MusicalKeyTests
{
    [Fact]
    public void Index_RoundTripsForAllKeys()
    {
        for (int index = 0; index < MusicalKey.Count; index++)
        {
            Assert.Equal(index, MusicalKey.FromIndex(index).Index);
        }
    }

    // Scales written out by hand, tonic first: the notes a musician would list for the key.
    [Theory]
    [InlineData("C major", new[] { 0, 2, 4, 5, 7, 9, 11 })]
    [InlineData("A minor", new[] { 9, 11, 0, 2, 4, 5, 7 })]
    [InlineData("G major", new[] { 7, 9, 11, 0, 2, 4, 6 })]        // F sharp
    [InlineData("E minor", new[] { 4, 6, 7, 9, 11, 0, 2 })]        // one sharp: the same notes as G major
    [InlineData("Bb major", new[] { 10, 0, 2, 3, 5, 7, 9 })]       // B flat and E flat
    [InlineData("F# minor", new[] { 6, 8, 9, 11, 1, 2, 4 })]
    public void ScaleIsTheSevenNotesOfTheKey_TonicFirst(string key, int[] expected)
    {
        Assert.Equal(expected, KeyNotation.Parse(key).Scale);
    }

    [Fact]
    public void ARelativePair_SharesOneSetOfNotes()
    {
        foreach (MusicalKey key in MusicalKey.All())
        {
            Assert.Equal(key.Scale.Order(), key.Relative.Scale.Order());
        }
    }

    [Fact]
    public void EveryScale_HasSevenDistinctNotes_AndStartsOnItsTonic()
    {
        foreach (MusicalKey key in MusicalKey.All())
        {
            Assert.Equal(7, key.Scale.Distinct().Count());
            Assert.Equal(key.PitchClass, key.Scale[0]);
            Assert.All(key.Scale, note => Assert.InRange(note, 0, 11));
        }
    }

    [Theory]
    [InlineData("A minor", 9, true)]
    [InlineData("A minor", 8, false)]   // G sharp is an accidental in A minor, not part of its scale
    [InlineData("A minor", 0, true)]
    [InlineData("C major", 11, true)]
    [InlineData("C major", 1, false)]
    [InlineData("C major", 12, true)]   // an octave up is the same note
    [InlineData("C major", -1, true)]   // and down: B
    public void IsInScale_AnswersForAnyOctave(string key, int pitchClass, bool expected)
    {
        Assert.Equal(expected, KeyNotation.Parse(key).IsInScale(pitchClass));
    }

    [Fact]
    public void All_ReturnsEveryKeyExactlyOnce()
    {
        var keys = MusicalKey.All().ToList();

        Assert.Equal(MusicalKey.Count, keys.Count);
        Assert.Equal(MusicalKey.Count, keys.Distinct().Count());
    }

    [Theory]
    [InlineData(0, KeyMode.Major, "C major")]
    [InlineData(9, KeyMode.Minor, "A minor")]
    [InlineData(10, KeyMode.Major, "Bb major")]
    [InlineData(6, KeyMode.Minor, "F# minor")]
    public void Name_UsesTheSameSpellingsAsTheModel(int pitchClass, KeyMode mode, string expected) =>
        Assert.Equal(expected, new MusicalKey(pitchClass, mode).Name);

    // Reference values read off the Camelot wheel. These are the anchors DJs will notice
    // immediately if the mapping is rotated, so they are worth pinning explicitly rather than
    // deriving from the same formula the implementation uses.
    [Theory]
    [InlineData(0, KeyMode.Major, "8B")]   // C major
    [InlineData(9, KeyMode.Minor, "8A")]   // A minor, relative of C major: same number
    [InlineData(7, KeyMode.Major, "9B")]   // G major, one fifth up from C
    [InlineData(5, KeyMode.Major, "7B")]   // F major, one fifth down from C
    [InlineData(11, KeyMode.Major, "1B")]  // B major
    [InlineData(8, KeyMode.Minor, "1A")]   // G# minor
    [InlineData(1, KeyMode.Minor, "12A")]  // C# minor
    [InlineData(0, KeyMode.Minor, "5A")]   // C minor
    public void Camelot_MatchesTheWheel(int pitchClass, KeyMode mode, string expected) =>
        Assert.Equal(expected, new MusicalKey(pitchClass, mode).Camelot);

    [Fact]
    public void Camelot_AssignsEveryKeyADistinctPosition()
    {
        var positions = MusicalKey.All().Select(key => key.Camelot).ToList();

        Assert.Equal(MusicalKey.Count, positions.Distinct().Count());
    }

    [Fact]
    public void Relative_KeysShareACamelotNumberAndArePairedBothWays()
    {
        foreach (MusicalKey key in MusicalKey.All())
        {
            MusicalKey relative = key.Relative;

            Assert.NotEqual(key.Mode, relative.Mode);
            Assert.Equal(key, relative.Relative);
            Assert.Equal(key.Camelot[..^1], relative.Camelot[..^1]);
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(12)]
    public void Constructor_RejectsPitchClassesOutsideAnOctave(int pitchClass) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new MusicalKey(pitchClass, KeyMode.Major));
}

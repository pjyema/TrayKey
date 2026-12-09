// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

public class ChordNamesTests
{
    private static Chord Major(int root) => new(root, ChordQuality.Major);

    private static Chord Minor(int root) => new(root, ChordQuality.Minor);

    [Fact]
    public void ThereAreTwentyFourChords_InTheKeysOwnOrder()
    {
        Assert.Equal(24, Chord.Count);
        Assert.Equal(Major(0), Chord.FromIndex(0));
        Assert.Equal(Major(11), Chord.FromIndex(11));
        Assert.Equal(Minor(0), Chord.FromIndex(12));
        Assert.Equal(Minor(9), Chord.FromIndex(21));
        Assert.All(Enumerable.Range(0, Chord.Count), index => Assert.Equal(index, Chord.FromIndex(index).Index));
        Assert.All(Enumerable.Range(0, MusicalKey.Count), index => Assert.Equal(MusicalKey.FromIndex(index).Index, Chord.FromIndex(index).Index));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(24)]
    public void AnIndexOutsideTheTwentyFour_IsRefused(int index) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Chord.FromIndex(index));

    [Fact]
    public void ARootOutsideThePitchClasses_IsRefused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new Chord(12, ChordQuality.Major));

    [Fact]
    public void EveryChordInEveryKey_IsSpelledAsThatKeySpellsItsNotes()
    {
        // A table test over all 24 x 24: the chord's root is the key's own name for the note, so the chord and the labels under the bars agree.
        for (int keyIndex = 0; keyIndex < MusicalKey.Count; keyIndex++)
        {
            MusicalKey key = MusicalKey.FromIndex(keyIndex);
            IReadOnlyList<string> notes = KeyNames.NoteNames(key);
            for (int chordIndex = 0; chordIndex < Chord.Count; chordIndex++)
            {
                Chord chord = Chord.FromIndex(chordIndex);
                string expected = notes[chord.Root] + (chord.Quality == ChordQuality.Minor ? "m" : string.Empty);

                Assert.Equal(expected, ChordNames.Name(chord, key));
            }
        }
    }

    [Theory]
    [InlineData("A♭ major", 1, ChordQuality.Minor, "D♭m")]        // never C♯m: the key has flats
    [InlineData("A♭ major", 11, ChordQuality.Major, "B")]
    [InlineData("A♭ major", 10, ChordQuality.Major, "B♭")]
    [InlineData("A major", 1, ChordQuality.Minor, "C♯m")]
    [InlineData("A major", 6, ChordQuality.Minor, "F♯m")]
    [InlineData("C major", 6, ChordQuality.Major, "F♯")]           // no signature: sharps
    [InlineData("A minor", 8, ChordQuality.Minor, "G♯m")]
    [InlineData("F major", 10, ChordQuality.Major, "B♭")]
    [InlineData("E♭ minor", 3, ChordQuality.Minor, "E♭m")]
    public void Examples_InTheKeysThatShowTheDifference(string key, int root, ChordQuality quality, string expected) =>
        Assert.Equal(expected, ChordNames.Name(new Chord(root, quality), KeyNotation.Parse(key)));

    [Theory]
    [InlineData(0, ChordQuality.Major, "C")]
    [InlineData(1, ChordQuality.Major, "D♭")]
    [InlineData(1, ChordQuality.Minor, "C♯m")]
    [InlineData(3, ChordQuality.Minor, "E♭m")]
    [InlineData(6, ChordQuality.Major, "F♯")]
    [InlineData(8, ChordQuality.Major, "A♭")]
    [InlineData(10, ChordQuality.Major, "B♭")]
    [InlineData(10, ChordQuality.Minor, "B♭m")]
    [InlineData(9, ChordQuality.Minor, "Am")]
    public void WithNoKeyYet_ItIsTheConventionalSpelling_OfTheKeyOfTheSameName(int root, ChordQuality quality, string expected) =>
        Assert.Equal(expected, ChordNames.Name(new Chord(root, quality)));

    [Fact]
    public void AsciiWritesSharpAndFlatAsLetters()
    {
        Assert.Equal("Bb", ChordNames.Name(Major(10), ascii: true));
        Assert.Equal("F#m", ChordNames.Name(Minor(6), ascii: true));
        Assert.Equal("Dbm", ChordNames.Name(Minor(1), KeyNotation.Parse("A♭ major"), ascii: true));
    }

    [Fact]
    public void NoChord_IsADash_AndNInAscii()
    {
        Assert.Equal("—", ChordNames.Name(null));
        Assert.Equal("—", ChordNames.Name(null, KeyNotation.Parse("A minor")));
        Assert.Equal("N", ChordNames.Name(null, ascii: true));
    }

    [Theory]
    [InlineData(1, ChordQuality.Minor, Accidentals.Flats, "D♭m")]
    [InlineData(1, ChordQuality.Minor, Accidentals.Sharps, "C♯m")]
    [InlineData(10, ChordQuality.Major, Accidentals.Sharps, "A♯")]
    [InlineData(6, ChordQuality.Major, Accidentals.Flats, "G♭")]
    [InlineData(9, ChordQuality.Minor, Accidentals.Flats, "Am")]
    public void TheAccidentalsSetting_SpellsEveryBlackKeyOneWay_WithOrWithoutAKey(
        int root, ChordQuality quality, Accidentals accidentals, string expected)
    {
        var chord = new Chord(root, quality);

        Assert.Equal(expected, ChordNames.Name(chord, accidentals: accidentals));
        Assert.Equal(expected, ChordNames.Name(chord, KeyNotation.Parse("A♭ major"), accidentals: accidentals));
    }

    [Fact]
    public void ChordsNeverTakeACamelotOrOpenKeyName()
    {
        // The notation setting changes only the key: an A minor chord shown as "8A" would read as a key.
        string[] names = [.. Enumerable.Range(0, Chord.Count).Select(index => ChordNames.Name(Chord.FromIndex(index), KeyNotation.Parse("A minor")))];

        Assert.All(names, name => Assert.DoesNotMatch(@"^\d", name));
    }

    [Theory]
    [InlineData(ChordQuality.Seventh, "G7")]
    [InlineData(ChordQuality.MajorSeventh, "Gmaj7")]
    [InlineData(ChordQuality.MinorSeventh, "Gm7")]
    [InlineData(ChordQuality.Sus2, "Gsus2")]
    [InlineData(ChordQuality.Sus4, "Gsus4")]
    [InlineData(ChordQuality.Diminished, "Gdim")]
    [InlineData(ChordQuality.Augmented, "Gaug")]
    public void TheOtherQualities_HaveTheirSuffix_InDisplayAndAsciiAlike(ChordQuality quality, string expected)
    {
        var chord = new Chord(7, quality);
        Assert.Equal(expected, ChordNames.Name(chord, new MusicalKey(7, KeyMode.Major)));
        Assert.Equal(expected, ChordNames.Name(chord, new MusicalKey(7, KeyMode.Major), ascii: true));
    }

    [Theory]
    [InlineData(Accidentals.Sharps, "A♯7")]
    [InlineData(Accidentals.Flats, "B♭7")]
    public void ASeventhChordFollowsTheAccidentalsSetting(Accidentals accidentals, string expected) =>
        Assert.Equal(expected, ChordNames.Name(new Chord(10, ChordQuality.Seventh), null, ascii: false, accidentals));

    [Fact]
    public void OnlyMajorAndMinorHaveAPlaceAmongTheTwentyFour() => Assert.Equal(-1, new Chord(7, ChordQuality.Seventh).Index);

    [Theory]
    [InlineData(ChordQuality.Major, KeyMode.Major)]
    [InlineData(ChordQuality.Seventh, KeyMode.Major)]
    [InlineData(ChordQuality.MajorSeventh, KeyMode.Major)]
    [InlineData(ChordQuality.Sus4, KeyMode.Major)]
    [InlineData(ChordQuality.Augmented, KeyMode.Major)]
    [InlineData(ChordQuality.Minor, KeyMode.Minor)]
    [InlineData(ChordQuality.MinorSeventh, KeyMode.Minor)]
    [InlineData(ChordQuality.Diminished, KeyMode.Minor)]
    public void EveryQualityHasTheTonalityItsColourAndSpokenNameUse(ChordQuality quality, KeyMode mode) =>
        Assert.Equal(mode, new Chord(0, quality).Mode);

    [Theory]
    [InlineData("A♭ major", 11, KeyNameLanguage.English, "B")]
    [InlineData("A♭ major", 1, KeyNameLanguage.English, "D flat")]
    [InlineData("E major", 1, KeyNameLanguage.English, "C sharp")]
    [InlineData("E major", 8, KeyNameLanguage.English, "G sharp")]
    [InlineData("A♭ major", 8, KeyNameLanguage.English, "A flat")]
    [InlineData("A♭ major", 1, KeyNameLanguage.Spanish, "Re bemol")]
    [InlineData("E major", 6, KeyNameLanguage.Spanish, "Fa sostenido")]
    [InlineData("A minor", 9, KeyNameLanguage.Spanish, "La")]
    public void ARootIsSpokenAsTheKeyItIsInSpellsIt(string key, int root, KeyNameLanguage language, string expected) =>
        Assert.Equal(expected, KeyNames.SpokenNote(KeyNotation.Parse(key), root, language));

    [Theory]
    [InlineData(Accidentals.Sharps, "A sharp")]
    [InlineData(Accidentals.Flats, "B flat")]
    public void ARootIsSpokenWithTheAccidentalsSetting_WhateverTheKey(Accidentals accidentals, string expected) =>
        Assert.Equal(expected, KeyNames.SpokenNote(KeyNotation.Parse("A♭ major"), 10, KeyNameLanguage.English, accidentals));

    [Fact]
    public void WithNoKey_ARootIsSpokenWithSharps() =>
        Assert.Equal("F sharp", KeyNames.SpokenNote(null, 6, KeyNameLanguage.English));
}

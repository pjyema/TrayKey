// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

public class KeyNamesTests
{
    // Every key in canonical order (majors C..B, then minors C..B), written out by hand. Majors take the
    // flat side except F sharp, minors the sharp side except E flat and B flat: how musicians write them.
    [Theory]
    [InlineData(0, "C major", "C major", "8B", "1d")]
    [InlineData(1, "D♭ major", "Db major", "3B", "8d")]
    [InlineData(2, "D major", "D major", "10B", "3d")]
    [InlineData(3, "E♭ major", "Eb major", "5B", "10d")]
    [InlineData(4, "E major", "E major", "12B", "5d")]
    [InlineData(5, "F major", "F major", "7B", "12d")]
    [InlineData(6, "F♯ major", "F# major", "2B", "7d")]
    [InlineData(7, "G major", "G major", "9B", "2d")]
    [InlineData(8, "A♭ major", "Ab major", "4B", "9d")]
    [InlineData(9, "A major", "A major", "11B", "4d")]
    [InlineData(10, "B♭ major", "Bb major", "6B", "11d")]
    [InlineData(11, "B major", "B major", "1B", "6d")]
    [InlineData(12, "C minor", "C minor", "5A", "10m")]
    [InlineData(13, "C♯ minor", "C# minor", "12A", "5m")]
    [InlineData(14, "D minor", "D minor", "7A", "12m")]
    [InlineData(15, "E♭ minor", "Eb minor", "2A", "7m")]
    [InlineData(16, "E minor", "E minor", "9A", "2m")]
    [InlineData(17, "F minor", "F minor", "4A", "9m")]
    [InlineData(18, "F♯ minor", "F# minor", "11A", "4m")]
    [InlineData(19, "G minor", "G minor", "6A", "11m")]
    [InlineData(20, "G♯ minor", "G# minor", "1A", "6m")]
    [InlineData(21, "A minor", "A minor", "8A", "1m")]
    [InlineData(22, "B♭ minor", "Bb minor", "3A", "8m")]
    [InlineData(23, "B minor", "B minor", "10A", "3m")]
    public void EveryKey_IsWrittenInEachNotation(int index, string musical, string ascii, string camelot, string openKey)
    {
        MusicalKey key = MusicalKey.FromIndex(index);

        Assert.Equal(musical, KeyNames.Format(key, KeyNotationStyle.Musical));
        Assert.Equal(ascii, KeyNames.Format(key, KeyNotationStyle.Musical, ascii: true));
        Assert.Equal(camelot, KeyNames.Format(key, KeyNotationStyle.Camelot));
        Assert.Equal(openKey, KeyNames.Format(key, KeyNotationStyle.OpenKey));
    }

    [Theory]
    [InlineData(0, "C", "C", "8B", "1d")]
    [InlineData(1, "D♭", "Db", "3B", "8d")]
    [InlineData(6, "F♯", "F#", "2B", "7d")]
    [InlineData(12, "Cm", "Cm", "5A", "10m")]
    [InlineData(15, "E♭m", "Ebm", "2A", "7m")]
    [InlineData(18, "F♯m", "F#m", "11A", "4m")]
    [InlineData(21, "Am", "Am", "8A", "1m")]
    public void ACode_IsTheWheelCodeOrTheShortMusicalName(int index, string musical, string ascii, string camelot, string openKey)
    {
        MusicalKey key = MusicalKey.FromIndex(index);

        Assert.Equal(musical, KeyNames.Code(key, KeyNotationStyle.Musical));
        Assert.Equal(ascii, KeyNames.Code(key, KeyNotationStyle.Musical, ascii: true));
        Assert.Equal(camelot, KeyNames.Code(key, KeyNotationStyle.Camelot));
        Assert.Equal(openKey, KeyNames.Code(key, KeyNotationStyle.OpenKey));
    }

    [Fact]
    public void EveryCode_ParsesBackToTheSameKey()
    {
        foreach (MusicalKey key in MusicalKey.All())
        {
            foreach (KeyNotationStyle style in Enum.GetValues<KeyNotationStyle>())
            {
                foreach (bool ascii in new[] { false, true })
                {
                    string text = KeyNames.Code(key, style, ascii);
                    Assert.True(KeyNotation.TryParse(text, out MusicalKey parsed), $"'{text}' was not read");
                    Assert.Equal(key, parsed);
                }
            }
        }
    }

    [Theory]
    [InlineData("A♭ major", "C D♭ D E♭ E F G♭ G A♭ A B♭ B")]      // four flats: B♭, C, D♭, E♭ ...
    [InlineData("D minor", "C D♭ D E♭ E F G♭ G A♭ A B♭ B")]      // one flat
    [InlineData("E♭ minor", "C D♭ D E♭ E F G♭ G A♭ A B♭ B")]     // written with flats in this app
    [InlineData("E major", "C C♯ D D♯ E F F♯ G G♯ A A♯ B")]      // four sharps
    [InlineData("F♯ minor", "C C♯ D D♯ E F F♯ G G♯ A A♯ B")]
    [InlineData("C major", "C C♯ D D♯ E F F♯ G G♯ A A♯ B")]      // no signature: sharps for what is outside the scale
    [InlineData("A minor", "C C♯ D D♯ E F F♯ G G♯ A A♯ B")]
    public void TheTwelveNotes_AreSpelledTheWayTheKeyWouldSpellThem(string key, string expected)
    {
        Assert.Equal(expected, string.Join(' ', KeyNames.NoteNames(KeyNotation.Parse(key))));
    }

    [Fact]
    public void WithNoKey_TheNotesAreSpelledWithSharps()
    {
        Assert.Equal("C C♯ D D♯ E F F♯ G G♯ A A♯ B", string.Join(' ', KeyNames.NoteNames(null)));
    }

    [Fact]
    public void TheAsciiNoteNames_HaveNoCharacterOutsideAscii()
    {
        foreach (MusicalKey key in MusicalKey.All())
        {
            Assert.All(string.Concat(KeyNames.NoteNames(key, ascii: true)), c => Assert.True(c < 128, $"{key.Index}: {c}"));
        }
    }

    [Fact]
    public void EveryKeysTonic_IsSpelledTheSameAsItsNoteNames()
    {
        // The bar labelled with the tonic must read like the key's own name: "D♭" in D♭ major, never "C♯".
        foreach (MusicalKey key in MusicalKey.All())
        {
            Assert.Equal(KeyNames.Tonic(key), KeyNames.NoteNames(key)[key.PitchClass]);
        }
    }

    [Fact]
    public void TheAsciiSpelling_HasNoCharacterOutsideAscii()
    {
        foreach (MusicalKey key in MusicalKey.All())
        {
            Assert.All(KeyNames.Musical(key, ascii: true), c => Assert.True(c < 128, $"{key.Index}: {c}"));
        }
    }

    [Fact]
    public void Camelot_AndOpenKey_AreTheSameWheelTurned()
    {
        // The two notations differ only in where they start: C major is 8B in one and 1d in the other, and
        // both then go round the circle of fifths one step at a time.
        foreach (MusicalKey key in MusicalKey.All())
        {
            int expected = ((key.CamelotNumber + 4) % 12) + 1;
            Assert.Equal(expected, key.OpenKeyNumber);
        }
    }

    [Fact]
    public void EveryNotation_ParsesBackToTheSameKey()
    {
        foreach (MusicalKey key in MusicalKey.All())
        {
            foreach (KeyNotationStyle style in Enum.GetValues<KeyNotationStyle>())
            {
                foreach (bool ascii in new[] { false, true })
                {
                    string text = KeyNames.Format(key, style, ascii);
                    Assert.True(KeyNotation.TryParse(text, out MusicalKey parsed), $"'{text}' was not read");
                    Assert.Equal(key, parsed);
                }
            }
        }
    }

    [Theory]
    [InlineData("1d", 0, KeyMode.Major)]
    [InlineData("1m", 9, KeyMode.Minor)]
    [InlineData("12d", 5, KeyMode.Major)]
    [InlineData("2d", 7, KeyMode.Major)]
    [InlineData("1D", 0, KeyMode.Major)]
    [InlineData("1M", 9, KeyMode.Minor)]
    [InlineData(" 08m ", 10, KeyMode.Minor)]
    public void OpenKey_IsRead(string text, int pitchClass, KeyMode mode)
    {
        Assert.True(KeyNotation.TryParse(text, out MusicalKey key));
        Assert.Equal(new MusicalKey(pitchClass, mode), key);
    }

    [Theory]
    [InlineData("0d")]
    [InlineData("13m")]
    [InlineData("1")]
    [InlineData("1x")]
    public void OpenKey_ThatIsNotOne_IsRejected(string text)
    {
        Assert.False(KeyNotation.TryParse(text, out _));
    }

    [Theory]
    [InlineData("D♭ major", "C# major")]
    [InlineData("A♭ minor", "G# minor")]
    [InlineData("Db", "C#")]
    public void EnharmonicSpellings_AreTheSameKey(string a, string b)
    {
        Assert.Equal(KeyNotation.Parse(a), KeyNotation.Parse(b));
    }

    [Fact]
    public void TheDataSpelling_IsUnchanged()
    {
        // MusicalKey.Name is what S-KEY's own labels, the eval files and the logs use. The display
        // spelling is separate, so changing how the screen writes a key never rewrites a baseline.
        Assert.Equal("C# major", new MusicalKey(1, KeyMode.Major).Name);
        Assert.Equal("Bb minor", new MusicalKey(10, KeyMode.Minor).Name);
    }
}

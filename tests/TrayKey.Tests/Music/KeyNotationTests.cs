// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

public class KeyNotationTests
{
    [Theory]
    [InlineData("A minor", 9, KeyMode.Minor)]
    [InlineData("a minor", 9, KeyMode.Minor)]
    [InlineData("Am", 9, KeyMode.Minor)]
    [InlineData("A min", 9, KeyMode.Minor)]
    [InlineData("A-minor", 9, KeyMode.Minor)]
    [InlineData("C", 0, KeyMode.Major)]
    [InlineData("C major", 0, KeyMode.Major)]
    [InlineData("CM", 0, KeyMode.Major)]
    [InlineData("C Maj", 0, KeyMode.Major)]
    [InlineData("Bb", 10, KeyMode.Major)]
    [InlineData("Bbm", 10, KeyMode.Minor)]
    [InlineData("bm", 11, KeyMode.Minor)]
    [InlineData("Ab major", 8, KeyMode.Major)]
    [InlineData("G# major", 8, KeyMode.Major)]
    [InlineData("F♯m", 6, KeyMode.Minor)]
    [InlineData("E♭", 3, KeyMode.Major)]
    [InlineData(" Db  minor ", 1, KeyMode.Minor)]
    public void TryParse_ReadsStandardNotation(string text, int pitchClass, KeyMode mode)
    {
        Assert.True(KeyNotation.TryParse(text, out MusicalKey key));
        Assert.Equal(new MusicalKey(pitchClass, mode), key);
    }

    [Theory]
    [InlineData("8A", "A minor")]
    [InlineData("8B", "C major")]
    [InlineData("08b", "C major")]
    [InlineData("4B", "G# major")]
    [InlineData("4A", "F minor")]
    [InlineData("1B", "B major")]
    [InlineData("12A", "C# minor")]
    public void TryParse_ReadsCamelotNotation(string text, string expected)
    {
        Assert.Equal(KeyNotation.Parse(expected), KeyNotation.Parse(text));
    }

    [Fact]
    public void TryParse_RoundTripsEveryKeyThroughItsNameAndItsCamelotCode()
    {
        foreach (MusicalKey key in MusicalKey.All())
        {
            Assert.Equal(key, KeyNotation.Parse(key.Name));
            Assert.Equal(key, KeyNotation.Parse(key.Camelot));
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("H")]
    [InlineData("8")]
    [InlineData("13A")]
    [InlineData("0B")]
    [InlineData("Am7")]
    [InlineData("C major minor")]
    [InlineData("Remix")]
    [InlineData("A dorian")]
    public void TryParse_RejectsAnythingAmbiguousOrForeign(string text)
    {
        Assert.False(KeyNotation.TryParse(text, out _));
    }
}

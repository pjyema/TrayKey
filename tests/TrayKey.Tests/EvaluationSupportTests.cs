// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Evaluation;

namespace TrayKey.Tests;

public class TrackKeyLabelTests
{
    [Theory]
    [InlineData("Artist - Title [G# major].mp3", "G# major")]
    [InlineData("Artist - Title (Abm).flac", "G# minor")]
    [InlineData("Artist - Title (Extended Mix) [Am].mp3", "A minor")]
    [InlineData("Artist - Title {8B}.wav", "C major")]
    [InlineData("8A - Artist - Title.mp3", "A minor")]
    [InlineData("08A - Artist - Title.mp3", "A minor")]
    [InlineData("12B_Artist_Title.m4a", "E major")]
    [InlineData("Artist - Title - Ebm.mp3", "D# minor")]
    [InlineData("Artist - Title - E minor.mp3", "E minor")]
    public void TryParseFileName_FindsTheKeyInCommonNamingConventions(string fileName, string expected)
    {
        Assert.True(TrackLabel.TryParseFileName(fileName, out MusicalKey key));
        Assert.Equal(KeyNotation.Parse(expected), key);
    }

    [Theory]
    [InlineData("Artist - Title.mp3")]
    [InlineData("Artist - Title (Remix).mp3")]
    [InlineData("Artist - Title (2004).mp3")]
    [InlineData("808 State - Pacific.mp3")]
    [InlineData("Track 01.mp3")]
    public void TryParseFileName_LeavesUnlabelledNamesAlone(string fileName)
    {
        Assert.False(TrackLabel.TryParseFileName(fileName, out _));
    }
}

public class KeyComparisonTests
{
    private static MusicalKey K(string text) => KeyNotation.Parse(text);

    [Theory]
    [InlineData("C major", "C major", 1.0)]
    [InlineData("C major", "G major", 0.5)]
    [InlineData("C major", "F major", 0.0)]    // mir_eval counts only the ascending fifth
    [InlineData("C major", "A minor", 0.3)]
    [InlineData("A minor", "C major", 0.3)]
    [InlineData("C major", "C minor", 0.2)]
    [InlineData("C major", "F# major", 0.0)]
    [InlineData("A minor", "E minor", 0.5)]
    public void MirexScore_MatchesTheStandardWeights(string reference, string estimate, double expected)
    {
        Assert.Equal(expected, KeyComparison.MirexScore(K(reference), K(estimate)));
    }

    [Theory]
    [InlineData("C major", "F major", 0.5)]    // the paper's convention counts the descending fifth too
    [InlineData("A minor", "D minor", 0.5)]
    [InlineData("C major", "G major", 0.5)]
    [InlineData("C major", "A minor", 0.3)]
    [InlineData("C major", "D major", 0.0)]
    public void MirexScore_CanCountTheFifthBelow(string reference, string estimate, double expected)
    {
        Assert.Equal(expected, KeyComparison.MirexScore(K(reference), K(estimate), countFifthBelow: true));
    }

    [Theory]
    [InlineData("C major", "C major", true)]
    [InlineData("C major", "A minor", true)]     // the relative: same notes, other tonic
    [InlineData("A minor", "C major", true)]
    [InlineData("C major", "G major", false)]
    [InlineData("C major", "C minor", false)]
    public void HasRightKeySignature_IsTheCamelotNumber(string reference, string estimate, bool expected)
    {
        Assert.Equal(expected, KeyComparison.HasRightKeySignature(K(reference), K(estimate)));
    }

    [Theory]
    [InlineData("G# major", "F minor", true)]    // 4B / 4A
    [InlineData("G# major", "C# major", true)]   // 4B / 3B
    [InlineData("G# major", "D# major", true)]   // 4B / 5B
    [InlineData("B major", "E major", true)]     // 1B / 12B wraps
    [InlineData("G# major", "Bb minor", false)]  // 4B / 3A
    [InlineData("G# major", "B major", false)]   // 4B / 1B
    [InlineData("C major", "C minor", false)]    // 8B / 5A
    public void IsHarmonicallyCompatible_FollowsTheCamelotWheel(string a, string b, bool expected)
    {
        Assert.Equal(expected, KeyComparison.IsHarmonicallyCompatible(K(a), K(b)));
        Assert.Equal(expected, KeyComparison.IsHarmonicallyCompatible(K(b), K(a)));
    }
}

public class TrackLabelBpmTests
{
    [Theory]
    [InlineData("8A - 128 - Artist - Title.mp3", 128)]
    [InlineData("12B - 87.5 - Artist - Title.mp3", 87.5)]
    [InlineData("Artist - Title [Am] (128 BPM).mp3", 128)]
    [InlineData("Artist - Title 174bpm.flac", 174)]
    public void TryParseBpm_ReadsCommonConventions(string fileName, double expected)
    {
        Assert.True(TrackLabel.TryParseBpm(fileName, out double bpm));
        Assert.Equal(expected, bpm);
    }

    [Theory]
    [InlineData("8A - Artist - Title.mp3")]
    [InlineData("Artist - 1999 - Title.mp3")]
    [InlineData("Artist - Title (Remix 2).mp3")]
    [InlineData("Artist - Title 9000 BPM.mp3")]
    public void TryParseBpm_DoesNotMistakeOtherNumbersForATempo(string fileName)
    {
        Assert.False(TrackLabel.TryParseBpm(fileName, out _));
    }
}

public class CamelotTests
{
    [Fact]
    public void FromCamelot_InvertsCamelotForEveryKey()
    {
        foreach (MusicalKey key in MusicalKey.All())
        {
            Assert.Equal(key, MusicalKey.FromCamelot(key.CamelotNumber, key.Mode));
        }
    }

    [Theory]
    [InlineData("8A", "9A", "7A", "8B")]
    [InlineData("12B", "1B", "11B", "12A")]   // wraps both ways
    [InlineData("1A", "2A", "12A", "1B")]
    public void MixableWith_ListsTheNeighboursOnTheWheel(string key, string up, string down, string relative)
    {
        IReadOnlyList<MusicalKey> mixable = KeyComparison.MixableWith(KeyNotation.Parse(key));

        Assert.Equal([KeyNotation.Parse(up), KeyNotation.Parse(down), KeyNotation.Parse(relative)], mixable);
        Assert.All(mixable, k => Assert.True(KeyComparison.IsHarmonicallyCompatible(KeyNotation.Parse(key), k)));
    }
}

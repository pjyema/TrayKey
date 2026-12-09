// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Evaluation;

namespace TrayKey.Tests;

/// <summary>Harte's chord syntax as mir_eval reads it, and what the app makes of it: major, minor, no chord, or not scored.</summary>
public class HarteLabelTests
{
    [Theory]
    [InlineData("A:min", HarteKind.Minor, 9)]
    [InlineData("Bb:maj7", HarteKind.Major, 10)]
    [InlineData("C:7/3", HarteKind.Major, 0)]
    [InlineData("C", HarteKind.Major, 0)]
    [InlineData("F#:min7", HarteKind.Minor, 6)]
    [InlineData("Eb:maj", HarteKind.Major, 3)]
    [InlineData("D:9", HarteKind.Major, 2)]                       // up to the fifth, a ninth chord is a major chord
    [InlineData("G:maj6", HarteKind.Major, 7)]
    [InlineData("E:min6", HarteKind.Minor, 4)]
    [InlineData("A:min(9)", HarteKind.Minor, 9)]
    [InlineData("C:maj(9)/5", HarteKind.Major, 0)]
    [InlineData("Cb", HarteKind.Major, 11)]
    [InlineData("B#:min", HarteKind.Minor, 0)]
    [InlineData("C##", HarteKind.Major, 2)]
    [InlineData("Dbb:min", HarteKind.Minor, 0)]
    public void AMajorOrMinorChord_ReadsAsOne_WhateverItsExtensions(string label, HarteKind kind, int root)
    {
        Assert.True(HarteLabel.TryParse(label, out HarteChord chord));

        Assert.Equal(kind, chord.Kind);
        Assert.Equal(root, chord.Root);
    }

    [Fact]
    public void NoChord_IsN_AndTheRestIsNotScored_IsX()
    {
        Assert.True(HarteLabel.TryParse("N", out HarteChord none));
        Assert.Equal(HarteKind.NoChord, none.Kind);
        Assert.True(HarteLabel.TryParse("X", out HarteChord unscored));
        Assert.Equal(HarteKind.NotScored, unscored.Kind);
    }

    [Theory]
    [InlineData("C:sus4")]
    [InlineData("C:sus2")]
    [InlineData("C:dim")]
    [InlineData("C:aug")]
    [InlineData("C:5")]
    [InlineData("C:1")]
    [InlineData("C:hdim7")]
    [InlineData("C:maj(*3)")]
    [InlineData("C:maj/2")]
    public void WhatAMajorMinorScoreCannotCompare_IsNotScored(string label)
    {
        Assert.True(HarteLabel.TryParse(label, out HarteChord chord));

        Assert.Equal(HarteKind.NotScored, chord.Kind);
    }

    [Theory]
    [InlineData("")]
    [InlineData("H:maj")]
    [InlineData("C:")]
    [InlineData("C:foo")]
    [InlineData("C:maj(")]
    [InlineData("Cb#")]
    [InlineData("c:maj")]
    [InlineData("C:maj/")]
    [InlineData("C:maj(14)")]
    [InlineData("A minor")]
    public void AnythingElse_IsNotALabel(string label) => Assert.False(HarteLabel.TryParse(label, out _));

    [Fact]
    public void AQualityMirEvalCannotEncode_IsNotALabelHere()
    {
        // Harte's grammar allows aug7 and maj11; mir_eval raises on them when it encodes. Reading them as something else would score
        // differently from mir_eval, so they are refused.
        Assert.False(HarteLabel.TryParse("C:aug7", out _));
        Assert.False(HarteLabel.TryParse("C:maj11", out _));
    }

    [Fact]
    public void TheEncoding_IsWhichSemitonesAboveTheRootSound()
    {
        Assert.True(HarteLabel.TryParse("C:maj", out HarteChord major));
        Assert.Equal(0b1001_0001, major.Intervals);
        Assert.True(HarteLabel.TryParse("A:min7", out HarteChord minor7));
        Assert.Equal(0b0100_1000_1001, minor7.Intervals);
        Assert.True(HarteLabel.TryParse("C:maj(*3,b3)", out HarteChord altered));
        Assert.Equal(0b1000_1001, altered.Intervals);
        Assert.True(HarteLabel.TryParse("C:maj/3", out HarteChord inversion));
        Assert.Equal(4, inversion.Bass);
        Assert.Equal(major.Intervals, inversion.Intervals);
        Assert.True(HarteLabel.TryParse("C:(3)", out HarteChord bare));
        Assert.Equal(0b0001_0001, bare.Intervals);
    }

    [Fact]
    public void ExtendedChords_FoldTheirUpperVoicesIntoTheOctave_OnlyWhenAskedTo()
    {
        Assert.True(HarteLabel.TryParse("C:9", out HarteChord plain));
        Assert.True(HarteLabel.TryParse("C:9", out HarteChord reduced, reduceExtended: true));
        Assert.True(HarteLabel.TryParse("C:7(9)", out HarteChord sevenWithNine, reduceExtended: true));

        Assert.NotEqual(plain.Intervals, reduced.Intervals);
        Assert.Equal(sevenWithNine.Intervals, reduced.Intervals);
    }

    [Fact]
    public void EveryChordTheAppNames_WritesAsALabel_AndReadsBackAsItself()
    {
        for (int index = 0; index < Chord.Count; index++)
        {
            Chord chord = Chord.FromIndex(index);
            string label = HarteLabel.Format(chord);

            Assert.True(HarteLabel.TryParse(label, out HarteChord back), label);
            Assert.Equal(chord, back.AsChord);
        }

        Assert.Equal("A:min", HarteLabel.Format(new Chord(9, ChordQuality.Minor)));
        Assert.Equal("C#:maj", HarteLabel.Format(new Chord(1, ChordQuality.Major)));
        Assert.Equal("N", HarteLabel.Format(null));
    }

    [Fact]
    public void OnlyMajorAndMinor_HaveAChord()
    {
        Assert.True(HarteLabel.TryParse("N", out HarteChord none));
        Assert.True(HarteLabel.TryParse("C:sus4", out HarteChord sus));
        Assert.True(HarteLabel.TryParse("D:min7", out HarteChord minor));

        Assert.Null(none.AsChord);
        Assert.Null(sus.AsChord);
        Assert.Equal(new Chord(2, ChordQuality.Minor), minor.AsChord);
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The colours of a chord block: the outline marks its edge (the fill alone often cannot) and the name stays readable on the fill.</summary>
public class ChordColoursTests
{
    public static TheoryData<bool> Themes => new() { false, true };

    [Theory]
    [MemberData(nameof(Themes))]
    public void EveryBlocksOutlineIsSeenAgainstTheSurface(bool dark)
    {
        ThemePalette palette = WindowsTheme.Of(dark, Color.FromArgb(0, 120, 212));
        Color outline = ChordColours.OutlineOn(palette);
        Color seen = ColourMath.Over(outline, palette.Surface);
        Assert.True(ColourMath.Contrast(seen, palette.Surface) >= 3.0, $"outline contrast {ColourMath.Contrast(seen, palette.Surface):F2}");
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void EveryChordsNameIsReadableOnItsFill(bool dark)
    {
        ThemePalette palette = WindowsTheme.Of(dark, Color.FromArgb(0, 120, 212));
        for (int index = 0; index < Chord.Count; index++)
        {
            Color fill = ChordColours.FillOf(Chord.FromIndex(index), palette);
            Assert.True(ColourMath.Contrast(ChordColours.NameOn(fill), fill) >= 4.5, $"chord {index}");
        }
    }

    [Fact]
    public void AChordHasTheColourOfTheKeyWithItsRootAndQuality()
    {
        ThemePalette palette = WindowsTheme.Of(false, Color.FromArgb(0, 120, 212));
        Assert.Equal(CamelotBadge.ColourOf(new MusicalKey(9, KeyMode.Minor)), ChordColours.FillOf(new Chord(9, ChordQuality.Minor), palette));
    }

    [Fact]
    public void NoChordIsTheMutedTextColour()
    {
        ThemePalette palette = WindowsTheme.Of(true, Color.FromArgb(0, 120, 212));
        Assert.Equal(palette.MutedText, ChordColours.FillOf(null, palette));
    }

    [Fact]
    public void HighContrastUsesTheSystemColoursAndNotTheWheel()
    {
        ThemePalette palette = WindowsTheme.HighContrastBlack;
        Assert.Equal(palette.Text, ChordColours.FillOf(new Chord(0, ChordQuality.Major), palette));
        Assert.Equal(palette.Text, ChordColours.OutlineOn(palette));
    }
}

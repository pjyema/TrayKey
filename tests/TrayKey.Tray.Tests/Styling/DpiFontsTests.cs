// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>Fonts across a change of DPI: a font made for another scale keeps its face and style, and an em is measured at the DPI Windows
/// draws points at, never at the window's.</summary>
public class DpiFontsTests
{
    [Theory]
    [InlineData(96, 192, 2f)]
    [InlineData(192, 96, 0.5f)]
    [InlineData(96, 144, 1.5f)]
    [InlineData(144, 144, 1f)]
    public void TheFactor_IsTheNewDpiOverTheOld(int oldDpi, int newDpi, float factor) => Assert.Equal(factor, DpiFonts.Factor(oldDpi, newDpi));

    [Theory]
    [InlineData(Typeface.Title, FontStyle.Bold)]
    [InlineData(Typeface.Subtitle, FontStyle.Regular)]
    [InlineData(Typeface.Body, FontStyle.Regular)]
    [InlineData(Typeface.Caption, FontStyle.Bold)]
    public void AScaledFont_KeepsItsFamilyAndStyle_AndScalesItsSize(float points, FontStyle style)
    {
        using Font font = Typeface.Of(points, style);

        using Font half = DpiFonts.Scaled(font, 0.5f);
        using Font twice = DpiFonts.Scaled(font, 2f);

        // The title and subtitle faces are picked by size: half a title is still the title's face.
        Assert.Equal(font.FontFamily.Name, half.FontFamily.Name);
        Assert.Equal(font.FontFamily.Name, twice.FontFamily.Name);
        Assert.Equal(style, half.Style);
        Assert.Equal(style, twice.Style);
        Assert.Equal(points / 2, half.SizeInPoints, 2);
        Assert.Equal(points * 2, twice.SizeInPoints, 2);
    }

    [Fact]
    public void ScalingThereAndBack_GivesTheFontItStartedWith()
    {
        using Font font = Typeface.Of(Typeface.Title, FontStyle.Bold);

        using Font there = DpiFonts.Scaled(font, DpiFonts.Factor(192, 96));
        using Font back = DpiFonts.Scaled(there, DpiFonts.Factor(96, 192));

        Assert.Equal(font.SizeInPoints, back.SizeInPoints, 3);
    }

    [Theory]
    [InlineData(96, 28f)]
    [InlineData(144, 42f)]
    [InlineData(192, 56f)]
    public void AnEm_IsTheTitlesPointsAtTheDpiWindowsDrawsThemAt(int systemDpi, float pixels)
    {
        using Font title = Typeface.Of(Typeface.Title, FontStyle.Bold);

        Assert.Equal(pixels, DpiFonts.EmPixels(title, systemDpi), 2);
    }

    [Fact]
    public void AFontWinFormsHasScaled_GivesTheSameEmAsOneMadeForThatDpiFromScratch()
    {
        // A process that started at 96 DPI and is now in a window at 192: WinForms makes the font 42 points, which Windows draws at 96 DPI.
        using Font title = Typeface.Of(Typeface.Title, FontStyle.Bold);
        using Font scaled = DpiFonts.Scaled(title, DpiFonts.Factor(96, 192));

        Assert.Equal(56f, DpiFonts.EmPixels(scaled, systemDpi: 96), 2);
    }
}

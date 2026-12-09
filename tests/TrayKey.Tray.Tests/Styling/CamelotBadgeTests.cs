// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The tile as it is drawn: what is on the bitmap, not just how the glyphs were laid out.</summary>
public class CamelotBadgeTests
{
    private static int Count(Bitmap image, Func<Color, bool> where)
    {
        int count = 0;
        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < image.Width; x++)
            {
                if (where(image.GetPixel(x, y)))
                {
                    count++;
                }
            }
        }

        return count;
    }

    [Theory]
    [InlineData("Am", KeyNotationStyle.Musical)]
    [InlineData("B♭m", KeyNotationStyle.Musical)]
    [InlineData("F♯", KeyNotationStyle.Musical)]
    [InlineData("8A", KeyNotationStyle.Camelot)]
    [InlineData("12B", KeyNotationStyle.Camelot)]
    public void ATile_HasItsCodeDrawnInTheTextColour_InsideARoundedTile(string code, KeyNotationStyle notation)
    {
        Color background = CamelotBadge.ColourOf(KeyNotation.Parse("A minor"));
        Color text = CamelotBadge.TextColourOn(background);

        using Bitmap tile = CamelotBadge.Render(code, background, 144, faded: false, notation);

        Assert.Equal(0, tile.GetPixel(0, 0).A);                                            // a rounded tile: the corner is clear
        Assert.Equal(background.ToArgb(), tile.GetPixel(72, 8).ToArgb());                  // its body is the colour
        Assert.True(Count(tile, pixel => pixel.ToArgb() == text.ToArgb()) > 400, "the code is drawn in the text colour");
    }

    [Fact]
    public void AnAloneTile_TakesTheLargestSizeThatFits_ASharedOneTheNotationsCommonSize()
    {
        Color background = CamelotBadge.ColourOf(KeyNotation.Parse("C major"));
        Color text = CamelotBadge.TextColourOn(background);

        // "C" is narrow: alone it can be far larger than beside the widest code of its notation.
        using Bitmap alone = CamelotBadge.Render("C", background, 144, faded: false);
        using Bitmap shared = CamelotBadge.Render("C", background, 144, faded: false, KeyNotationStyle.Musical);

        Assert.True(Count(alone, pixel => pixel.ToArgb() == text.ToArgb()) > Count(shared, pixel => pixel.ToArgb() == text.ToArgb()));
    }

    [Fact]
    public void TheIdleNote_IsDrawn()
    {
        using Bitmap tile = CamelotBadge.Render(KeyGlyphs.Idle, CamelotBadge.IdleColour, 72, faded: false, KeyNotationStyle.Musical);

        Assert.True(Count(tile, pixel => pixel.ToArgb() == CamelotBadge.TextColourOn(CamelotBadge.IdleColour).ToArgb()) > 100);
    }
}

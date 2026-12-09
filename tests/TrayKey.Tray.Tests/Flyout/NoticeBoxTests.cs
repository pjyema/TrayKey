// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Imaging;

namespace TrayKey.Tray.Tests;

/// <summary>The box a notice is in: a card's rounded corners (radius 8 logical), a soft fill and a hairline.</summary>
[Collection(WindowsCollection.Name)]
public class NoticeBoxTests
{
    private static Bitmap Painted(ThemePalette palette)
    {
        var window = new Form { BackColor = palette.Surface, AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(300, 200) };
        var box = new NoticeBox { Palette = palette, Bounds = new Rectangle(10, 10, 200, 100) };
        window.Controls.Add(box);
        OffScreen.Shown(window);
        var picture = new Bitmap(box.Width, box.Height, PixelFormat.Format32bppArgb);
        box.DrawToBitmap(picture, new Rectangle(0, 0, box.Width, box.Height));
        window.Dispose();
        return picture;
    }

    [Fact]
    public void TheCornersAreRoundedWithTheCardsRadius_SoThePixelsNextToTheCornerAreTheSurface()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false, Color.FromArgb(0, 120, 212));
        using Bitmap picture = Painted(palette);

        // With a radius of 8 logical pixels the arc starts well in from the corner: these are outside it. A radius of 6 reaches them.
        Assert.Equal(palette.Surface.ToArgb(), picture.GetPixel(0, 0).ToArgb());
        Assert.Equal(palette.Surface.ToArgb(), picture.GetPixel(1, 1).ToArgb());
        Assert.Equal(palette.Surface.ToArgb(), picture.GetPixel(1, 2).ToArgb());
        Assert.Equal(palette.Surface.ToArgb(), picture.GetPixel(2, 1).ToArgb());
        Assert.Equal(8, Radius.Card);
    }

    [Fact]
    public void ItIsFilledInsideAndOutlinedOnTheSides()
    {
        ThemePalette palette = WindowsTheme.Of(dark: true, Color.FromArgb(0, 120, 212));
        using Bitmap picture = Painted(palette);

        Assert.Equal(palette.Fill.ToArgb(), picture.GetPixel(100, 50).ToArgb());
        // the hairline along the top is not the surface (it is soft: drawn on the pixel grid's edge)
        Assert.NotEqual(palette.Surface.ToArgb(), picture.GetPixel(100, 0).ToArgb());
    }
}

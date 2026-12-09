// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>What the opening film calls foreign: a pixel that belongs to neither the screen before nor the finished window, nor a blend of the
/// two, nor the finished window a few pixels lower.</summary>
public class OpeningAnalysisTests
{
    private const int Width = 40;
    private const int Height = 60;
    private const int Backdrop = 0x161C28;
    private const int Window = 0x303844;
    private const int White = 0xFFFFFF;

    /// <summary>A screen of the backdrop with a window (a lighter block) at <paramref name="top"/> from the left edge to the right edge.</summary>
    private static Pixels Picture(int top, int windowHeight = 20, int colour = Window)
    {
        var data = new int[Width * Height];
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                data[(y * Width) + x] = y >= top && y < top + windowHeight ? colour : Backdrop;
            }
        }

        return new Pixels(Width, Height, data);
    }

    private static Pixels Blend(Pixels from, Pixels to, double amount)
    {
        var data = new int[from.Data.Length];
        for (int i = 0; i < data.Length; i++)
        {
            int Channel(int shift) => (int)Math.Round((((from.Data[i] >> shift) & 0xFF) * (1 - amount)) + (((to.Data[i] >> shift) & 0xFF) * amount));
            data[i] = (Channel(16) << 16) | (Channel(8) << 8) | Channel(0);
        }

        return new Pixels(Width, Height, data);
    }

    [Fact]
    public void AFrameThatIsTheScreenBefore_OrTheFinishedWindow_IsNotForeign()
    {
        Pixels before = Picture(top: 0, windowHeight: 0);
        Pixels final = Picture(top: 30);

        Assert.Equal(0, OpeningAnalysis.ForeignShareOf(before, before, final, maxShift: 0));
        Assert.Equal(0, OpeningAnalysis.ForeignShareOf(before, final, final, maxShift: 0));
    }

    [Theory]
    [InlineData(0.25)]
    [InlineData(0.5)]
    [InlineData(0.9)]
    public void AFadeFromTheScreenBeforeToTheFinishedWindow_IsNotForeign(double amount)
    {
        Pixels before = Picture(top: 0, windowHeight: 0);
        Pixels final = Picture(top: 30);

        Assert.Equal(0, OpeningAnalysis.ForeignShareOf(before, Blend(before, final, amount), final, maxShift: 0));
    }

    [Fact]
    public void AWhitePatchInTheWindowsPlace_IsForeign_AndItsShareIsTheShareOfPixelsItCovers()
    {
        Pixels before = Picture(top: 0, windowHeight: 0);
        Pixels final = Picture(top: 30);
        Pixels flash = Picture(top: 30, windowHeight: 10, colour: White);       // half the window shown white, half not yet there

        double share = OpeningAnalysis.ForeignShareOf(before, flash, final, maxShift: 0);

        Assert.Equal(10.0 * Width / (Width * Height), share, 6);
        Assert.True(share > OpeningAnalysis.ForeignShare);
    }

    [Fact]
    public void AWindowThatIsLowerWhileItRises_IsForeignWithoutARise_AndNotWithOneThatBigEnough()
    {
        Pixels before = Picture(top: 0, windowHeight: 0);
        Pixels final = Picture(top: 30);
        Pixels rising = Picture(top: 38);       // eight pixels low on the way up

        Assert.True(OpeningAnalysis.ForeignShareOf(before, rising, final, maxShift: 0) > OpeningAnalysis.ForeignShare);
        Assert.True(OpeningAnalysis.ForeignShareOf(before, rising, final, maxShift: 7) > OpeningAnalysis.ForeignShare);
        Assert.Equal(0, OpeningAnalysis.ForeignShareOf(before, rising, final, maxShift: 8));
        Assert.Equal(0, OpeningAnalysis.ForeignShareOf(before, rising, final, maxShift: 24));
    }

    [Fact]
    public void ARisingWindowThatIsAlsoFading_IsNotForeign()
    {
        Pixels before = Picture(top: 0, windowHeight: 0);
        Pixels final = Picture(top: 30);
        Pixels rising = Blend(before, Picture(top: 36), 0.5);

        Assert.Equal(0, OpeningAnalysis.ForeignShareOf(before, rising, final, maxShift: 12));
    }

    [Fact]
    public void AFrameIsWholeWhenItIsTheFinishedWindow_ToWithinAFewColourLevels()
    {
        Pixels final = Picture(top: 30);
        Pixels nearly = Blend(final, Picture(top: 30, colour: Window + 0x0A0A0A), 1);

        Assert.True(OpeningAnalysis.IsWhole(final, final));
        Assert.True(OpeningAnalysis.IsWhole(nearly, final));
        Assert.False(OpeningAnalysis.IsWhole(Picture(top: 0, windowHeight: 0), final));
        Assert.False(OpeningAnalysis.IsWhole(Picture(top: 30, colour: White), final));
    }

    [Fact]
    public void PicturesOfDifferentSizes_AreRefused()
    {
        Pixels one = Picture(top: 0);
        var other = new Pixels(Width, Height - 1, new int[Width * (Height - 1)]);

        Assert.Throws<ArgumentOutOfRangeException>(() => OpeningAnalysis.ForeignShareOf(one, one, other, maxShift: 0));
    }

    [Fact]
    public void ABitmapIsReadPixelForPixel()
    {
        using var picture = new Bitmap(3, 2);
        picture.SetPixel(0, 0, Color.FromArgb(255, 1, 2, 3));
        picture.SetPixel(2, 1, Color.FromArgb(255, 250, 251, 252));

        var pixels = Pixels.From(picture);

        Assert.Equal(3, pixels.Width);
        Assert.Equal(2, pixels.Height);
        Assert.Equal(0x010203, pixels.Data[0] & 0xFFFFFF);
        Assert.Equal(0xFAFBFC, pixels.Data[5] & 0xFFFFFF);
    }
}

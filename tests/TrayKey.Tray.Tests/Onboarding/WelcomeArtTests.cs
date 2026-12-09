// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The welcome's picture of the taskbar and the tray icon in it, drawn from the palette they are given: checked as pixels.</summary>
public class WelcomeArtTests
{
    private static readonly Color Highlight = Color.FromArgb(0, 120, 212);
    private static readonly ThemePalette Light = WindowsTheme.Of(dark: false, Highlight);
    private static readonly ThemePalette Dark = WindowsTheme.Of(dark: true, Highlight);
    private static readonly KeyEstimate AMinor = new(KeyNotation.Parse("A minor"), 0.9, 0.95, IsSettled: true, EvidenceSeconds: 15);

    private static Bitmap Solid(Color colour, int size)
    {
        var bitmap = new Bitmap(size, size);
        using Graphics graphics = Graphics.FromImage(bitmap);
        graphics.Clear(colour);
        return bitmap;
    }

    [Fact]
    public void TheTilesColour_IsTheWheels_TheIdleGreyWithNoKey_AndTheHighlightInHighContrast()
    {
        MusicalKey key = AMinor.Key;

        Assert.Equal(CamelotBadge.ColourOf(key), WelcomeArt.TileColour(key, Light));
        Assert.Equal(CamelotBadge.IdleColour, WelcomeArt.TileColour(null, Light));
        // the wheel's colours are not used
        Assert.Equal(WindowsTheme.HighContrastBlack.Accent, WelcomeArt.TileColour(key, WindowsTheme.HighContrastBlack));
        Assert.Equal(CamelotBadge.IdleColour, WelcomeArt.TileColour(null, WindowsTheme.HighContrastBlack));
    }

    [Fact]
    public void TheTrayIcon_IsTheSquareBadgeAtTheSizeAsked_FilledWithTheKeysColour()
    {
        using Bitmap icon = WelcomeArt.TrayIcon(AMinor, KeyNotationStyle.Musical, Light, 48);

        Assert.Equal(new Size(48, 48), icon.Size);
        Assert.Equal(CamelotBadge.ColourOf(AMinor.Key).ToArgb(), icon.GetPixel(4, 24).ToArgb());
    }

    [Fact]
    public void InHighContrast_TheTrayIconIsTheHighlight_NotAWheelColour()
    {
        using Bitmap icon = WelcomeArt.TrayIcon(AMinor, KeyNotationStyle.Camelot, WindowsTheme.HighContrastBlack, 56);

        Assert.Equal(WindowsTheme.HighContrastBlack.Accent.ToArgb(), icon.GetPixel(4, 28).ToArgb());
    }

    [Fact]
    public void TheTrayIcon_IsThePanelsBadge_ButItsCodeFillsItAlone()
    {
        using Bitmap icon = WelcomeArt.TrayIcon(AMinor, KeyNotationStyle.Musical, Light, 48);
        using Bitmap expected = CamelotBadge.Render("Am", CamelotBadge.ColourOf(AMinor.Key), 48, faded: false);

        Assert.Equal(expected.GetPixel(24, 24).ToArgb(), icon.GetPixel(24, 24).ToArgb());
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(2f)]
    public void TheSketch_IsItsLogicalSizeAtTheScale_AndDrawsTheAppsIconWhereTheTestsExpectIt(float scale)
    {
        Rectangle at = WelcomeArt.IconBounds(scale);
        using Bitmap icon = Solid(Color.FromArgb(200, 40, 40), at.Width);

        using Bitmap sketch = WelcomeArt.TaskbarSketch(Light, icon, scale);

        Assert.Equal((int)(200 * scale), sketch.Width);
        Assert.Equal((int)(44 * scale), sketch.Height);
        Assert.Equal(icon.GetPixel(0, 0).ToArgb(), sketch.GetPixel(at.Left + (at.Width / 2), at.Top + (at.Height / 2)).ToArgb());
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(2f)]
    public void TheSketch_OutlinesTheAppsIconInTheHighlight_SoThePersonLooksForIt(float scale)
    {
        Rectangle at = WelcomeArt.IconBounds(scale);
        using Bitmap icon = Solid(Color.Gray, at.Width);

        using Bitmap light = WelcomeArt.TaskbarSketch(Light, icon, scale);
        using Bitmap dark = WelcomeArt.TaskbarSketch(Dark, icon, scale);

        // The middle of the ring's left edge, five logical pixels out from the icon.
        int x = at.Left - (int)(5 * scale);
        int y = at.Top + (at.Height / 2);
        Assert.Equal(Light.Accent.ToArgb(), light.GetPixel(x, y).ToArgb());
        Assert.Equal(Dark.Accent.ToArgb(), dark.GetPixel(x, y).ToArgb());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheSketch_IsPaintedOnThemesSurface_NotAFixedColour(bool dark)
    {
        ThemePalette palette = dark ? Dark : Light;
        using Bitmap icon = Solid(Color.Gray, WelcomeArt.IconBounds(1f).Width);

        using Bitmap sketch = WelcomeArt.TaskbarSketch(palette, icon, 1f);

        Assert.Equal(palette.Fill.ToArgb(), sketch.GetPixel(100, 6).ToArgb());      // the bar's own fill, above the icon's ring
        Assert.Equal(0, sketch.GetPixel(0, 0).A);                                    // the corner outside the rounded bar is not painted
    }

    [Fact]
    public void InHighContrast_TheSketchUsesTheSystemsColoursOnly()
    {
        ThemePalette palette = WindowsTheme.HighContrastBlack;
        using Bitmap icon = Solid(palette.Accent, WelcomeArt.IconBounds(1f).Width);

        using Bitmap sketch = WelcomeArt.TaskbarSketch(palette, icon, 1f);

        // Black, white and the highlight and every blend between them: a pixel with any colour in it has the highlight's hue, never a wheel colour's.
        float highlightHue = palette.Accent.GetHue();
        for (int y = 0; y < sketch.Height; y++)
        {
            for (int x = 0; x < sketch.Width; x++)
            {
                Color pixel = sketch.GetPixel(x, y);
                if (pixel.A == 255 && pixel.GetSaturation() > 0.2f)
                {
                    float apart = Math.Abs(pixel.GetHue() - highlightHue);
                    Assert.True(Math.Min(apart, 360 - apart) < 15, $"({x},{y}) is {pixel}");
                }
            }
        }
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

public class ColourMathTests
{
    private static readonly Color DarkSurface = Color.FromArgb(44, 44, 44);
    private static readonly Color LightSurface = Color.FromArgb(243, 243, 243);

    [Fact]
    public void Contrast_IsTheWcagRatio_OfBlackAndWhite()
    {
        Assert.Equal(21.0, ColourMath.Contrast(Color.Black, Color.White), precision: 6);
        Assert.Equal(1.0, ColourMath.Contrast(Color.Gray, Color.Gray), precision: 6);
        Assert.Equal(ColourMath.Contrast(Color.Black, Color.White), ColourMath.Contrast(Color.White, Color.Black), precision: 9);
    }

    [Fact]
    public void Luminance_OfTheExtremes_IsZeroAndOne()
    {
        Assert.Equal(0.0, ColourMath.Luminance(Color.Black), precision: 9);
        Assert.Equal(1.0, ColourMath.Luminance(Color.White), precision: 9);
    }

    [Fact]
    public void AColourThatAlreadyReads_IsLeftAlone()
    {
        Color colour = Color.FromArgb(0, 90, 180);

        Assert.Equal(colour, ColourMath.EnsureContrast(colour, LightSurface, 3.0));
    }

    [Theory]
    [InlineData(255, 255, 0, false)]     // yellow on the light surface: nearly invisible
    [InlineData(0, 0, 0, true)]          // black on the dark surface
    [InlineData(255, 255, 255, false)]
    [InlineData(20, 20, 60, true)]
    [InlineData(255, 240, 120, false)]
    [InlineData(0, 120, 212, true)]      // Windows' own default blue
    public void AnyColour_CanBeBentUntilItHasThreeToOne(int r, int g, int b, bool onDark)
    {
        Color surface = onDark ? DarkSurface : LightSurface;

        Color bent = ColourMath.EnsureContrast(Color.FromArgb(r, g, b), surface, 3.0);

        Assert.True(ColourMath.Contrast(bent, surface) >= 3.0, $"{bent} on {surface}: {ColourMath.Contrast(bent, surface):F2}:1");
    }

    [Fact]
    public void ItMovesTowardBlackOnALightSurface_AndTowardWhiteOnADarkOne()
    {
        Color pale = Color.FromArgb(200, 210, 120);

        Assert.True(ColourMath.Luminance(ColourMath.EnsureContrast(pale, LightSurface, 3.0)) < ColourMath.Luminance(pale));

        Color dim = Color.FromArgb(40, 60, 110);
        Assert.True(ColourMath.Luminance(ColourMath.EnsureContrast(dim, DarkSurface, 3.0)) > ColourMath.Luminance(dim));
    }

    [Fact]
    public void ItKeepsTheHueAsFarAsItCan()
    {
        Color accent = Color.FromArgb(200, 210, 120);   // a pale yellow-green

        Color bent = ColourMath.EnsureContrast(accent, LightSurface, 3.0);

        // Mixed toward black, not replaced: still recognisably the same hue, give or take a few degrees.
        Assert.InRange(Math.Abs(bent.GetHue() - accent.GetHue()), 0, 8);
    }

    [Fact]
    public void ItUsesAsLittleChangeAsItCan()
    {
        Color accent = Color.FromArgb(120, 170, 230);

        Color bent = ColourMath.EnsureContrast(accent, LightSurface, 3.0);

        // One step lighter (less changed) would not have had enough: the result is the first that does.
        Color slightlyLess = ColourMath.Mix(accent, Color.Black, 0.05 * (Steps(accent, bent) - 1));
        Assert.True(ColourMath.Contrast(slightlyLess, LightSurface) < 3.0 || slightlyLess == accent);
    }

    private static int Steps(Color from, Color to)
    {
        for (int step = 1; step <= 20; step++)
        {
            if (ColourMath.Mix(from, Color.Black, step / 20.0) == to)
            {
                return step;
            }
        }

        return 20;
    }

    [Fact]
    public void BlackOrWhite_ReadsOnAnyColourAtAll_AtFourAndAHalfToOne()
    {
        // The claim in ReadableOn's summary, checked over every grey and a sweep of saturated colours: the worst case
        // is a mid grey, where both black and white have 4.58:1.
        var colours = new List<Color>();
        for (int level = 0; level <= 255; level++)
        {
            colours.Add(Color.FromArgb(level, level, level));
        }

        for (int r = 0; r <= 255; r += 51)
        {
            for (int g = 0; g <= 255; g += 51)
            {
                for (int b = 0; b <= 255; b += 51)
                {
                    colours.Add(Color.FromArgb(r, g, b));
                }
            }
        }

        foreach (Color background in colours)
        {
            Color text = ColourMath.ReadableOn(background);

            Assert.True(ColourMath.Contrast(text, background) >= 4.5, $"{text} on {background}: {ColourMath.Contrast(text, background):F2}:1");
        }
    }

    [Fact]
    public void OnSeveralBackgrounds_TheLeastMovementThatSuitsEveryOne()
    {
        Color[] grounds = [Color.FromArgb(243, 243, 243), Color.FromArgb(251, 251, 251), Color.FromArgb(229, 229, 229)];
        Color red = Color.FromArgb(200, 30, 30);

        Color bent = ColourMath.EnsureContrast(red, 4.5, grounds);

        Assert.All(grounds, ground => Assert.True(ColourMath.Contrast(bent, ground) >= 4.5, $"{bent} on {ground}"));
        Assert.Equal(ColourMath.EnsureContrast(red, grounds[2], 4.5), bent);          // the darkest of them is the one that decides
        Assert.Equal(red, ColourMath.EnsureContrast(red, 1.5, grounds));              // nothing to do when every background already suits
    }

    [Theory]
    [InlineData(0)]
    [InlineData(64)]
    [InlineData(255)]
    public void WithAlpha_KeepsTheColour_AndSetsOnlyItsOpacity(int alpha)
    {
        Color colour = Color.FromArgb(200, 30, 90);

        Color result = ColourMath.WithAlpha(colour, alpha);

        Assert.Equal((200, 30, 90, alpha), (result.R, result.G, result.B, result.A));
    }

    [Fact]
    public void Mix_IsOpaque_WhateverItIsGivenAndOnlyThat()
    {
        Color half = ColourMath.Mix(Color.FromArgb(10, 255, 0, 0), Color.FromArgb(10, 0, 0, 255), 0.5);

        Assert.Equal(255, half.A);
        Assert.Equal((128, 0, 128), (half.R, half.G, half.B));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.25)]
    [InlineData(1.0)]
    public void Mix_MovesPartOfTheWay(double amount)
    {
        Color mixed = ColourMath.Mix(Color.Black, Color.White, amount);

        Assert.Equal((int)Math.Round(255 * amount), mixed.R);
        Assert.Equal(255, mixed.A);
    }
}

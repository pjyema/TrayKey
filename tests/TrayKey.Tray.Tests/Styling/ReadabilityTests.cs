// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>Whether what the tray draws can be read: text on its surface, and the Camelot code on its colour.</summary>
public class ReadabilityTests
{
    // WCAG 2.x AA: 4.5:1 for normal text (large text needs only 3:1, but nothing here relies on that).
    private const double NormalText = 4.5;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Text_OnThePanelSurface_MeetsWcagAa(bool dark)
    {
        ThemePalette palette = WindowsTheme.Of(dark);

        Assert.True(ColourMath.Contrast(palette.Text, palette.Surface) >= NormalText, "primary text");
        Assert.True(ColourMath.Contrast(palette.MutedText, palette.Surface) >= NormalText, "secondary text");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Text_OnEveryStateOfAControl_MeetsWcagAa(bool dark)
    {
        ThemePalette palette = WindowsTheme.Of(dark);

        Assert.True(ColourMath.Contrast(palette.Text, palette.Fill) >= NormalText, "the button at rest");
        Assert.True(ColourMath.Contrast(palette.HoverText, palette.FillHover) >= NormalText, "under the pointer");
        Assert.True(ColourMath.Contrast(palette.HoverText, palette.FillPressed) >= NormalText, "pressed");
        Assert.True(ColourMath.Contrast(palette.MutedText, palette.Fill) >= NormalText, "muted text in a box");
    }

    [Fact]
    public void TheAccent_CanBeSeenOnTheSurface_WhateverTheAccentIs()
    {
        // The person picks the accent, so the palette has to hold for colours it has never met, the worst ones included:
        // pale colours on the light surface, dark ones on the dark surface, and the surface's own colour.
        Color[] accents =
        [
            Color.White, Color.Black, Color.Yellow, Color.Red, Color.Blue, Color.Gray, Color.FromArgb(0, 120, 212),
            Color.FromArgb(255, 241, 118), Color.FromArgb(30, 30, 60), Color.FromArgb(44, 44, 44), Color.FromArgb(243, 243, 243),
        ];

        foreach (bool dark in new[] { true, false })
        {
            foreach (Color accent in accents)
            {
                ThemePalette palette = WindowsTheme.Of(dark, accent);

                Assert.True(ColourMath.Contrast(palette.Accent, palette.Surface) >= 3.0,
                    $"{(dark ? "dark" : "light")}, accent {accent}: a focus ring or a bar");
                Assert.True(ColourMath.Contrast(palette.AccentText, palette.Accent) >= NormalText,
                    $"{(dark ? "dark" : "light")}, accent {accent}: text on it");
            }
        }
    }

    [Fact]
    public void HighContrast_IsAsHighAsItGetsWhereItMatters()
    {
        ThemePalette palette = WindowsTheme.HighContrastBlack;

        Assert.True(palette.HighContrast);
        Assert.True(ColourMath.Contrast(palette.Text, palette.Surface) >= 7.0, "high contrast asks 7:1 of text");
        Assert.True(ColourMath.Contrast(palette.MutedText, palette.Surface) >= 7.0, "and there is no dimmer text to hide behind");
        Assert.True(ColourMath.Contrast(palette.HoverText, palette.FillHover) >= 7.0, "hover inverts, and stays readable");
        Assert.True(ColourMath.Contrast(palette.AccentText, palette.Accent) >= 7.0, "text on the highlight");
        Assert.True(ColourMath.Contrast(palette.Border, palette.Surface) >= 7.0, "the edge is as visible as text");
        Assert.True(ColourMath.Contrast(palette.Accent, palette.Surface) >= 7.0, "a focus ring");
    }

    [Fact]
    public void TheThemesAreNotHighContrast_UnlessTheyAre()
    {
        Assert.False(WindowsTheme.Of(dark: true).HighContrast);
        Assert.False(WindowsTheme.Of(dark: false).HighContrast);
    }

    private static ThemePalette Named(string theme) => theme switch
    {
        "dark" => WindowsTheme.Of(dark: true),
        "light" => WindowsTheme.Of(dark: false),
        _ => WindowsTheme.HighContrastBlack,
    };

    private static Color[] Backgrounds(ThemePalette palette) => [palette.Surface, palette.Base, palette.Card];

    [Theory]
    [InlineData("dark")]
    [InlineData("light")]
    [InlineData("high-contrast")]
    public void EveryTextToken_IsReadableOnTheSurfaceTheBaseAndACard(string theme)
    {
        ThemePalette palette = Named(theme);

        foreach (Color ground in Backgrounds(palette))
        {
            Assert.True(ColourMath.Contrast(palette.Text, ground) >= NormalText, $"{theme}: text on {ground}");
            Assert.True(ColourMath.Contrast(palette.MutedText, ground) >= NormalText, $"{theme}: muted text on {ground}");
            Assert.True(ColourMath.Contrast(palette.Problem, ground) >= NormalText, $"{theme}: an error line on {ground}");
            Assert.True(ColourMath.Contrast(palette.Link, ground) >= NormalText, $"{theme}: a link on {ground}");
        }
    }

    [Theory]
    [InlineData("dark")]
    [InlineData("light")]
    [InlineData("high-contrast")]
    public void TheScrollbarThumb_CanBeSeenOnTheSurfaceTheBaseAndACard_AtRestAndUnderThePointer(string theme)
    {
        ThemePalette palette = Named(theme);

        foreach (Color ground in Backgrounds(palette))
        {
            Assert.True(ColourMath.Contrast(palette.ScrollThumb, ground) >= 3.0, $"{theme}: the thumb at rest on {ground}");
            Assert.True(ColourMath.Contrast(palette.ScrollThumbHover, ground) >= 3.0, $"{theme}: the thumb under the pointer on {ground}");
        }
    }

    [Fact]
    public void ProblemAndLink_AreReadableOnEveryBackground_WhateverTheAccentIs()
    {
        Color[] accents = [Color.White, Color.Black, Color.Yellow, Color.Red, Color.Blue, Color.FromArgb(0, 120, 212), Color.FromArgb(44, 44, 44)];

        foreach (bool dark in new[] { true, false })
        {
            foreach (Color accent in accents)
            {
                ThemePalette palette = WindowsTheme.Of(dark, accent);
                string where = $"{(dark ? "dark" : "light")}, accent {accent}";
                foreach (Color ground in Backgrounds(palette))
                {
                    Assert.True(ColourMath.Contrast(palette.Link, ground) >= NormalText, $"{where}: a link on {ground}");
                    Assert.True(ColourMath.Contrast(palette.Problem, ground) >= NormalText, $"{where}: an error line on {ground}");
                }
            }
        }
    }

    [Fact]
    public void TheNewTokens_HaveTheirDesignedColours()
    {
        ThemePalette dark = WindowsTheme.Of(dark: true);
        ThemePalette light = WindowsTheme.Of(dark: false);

        Assert.Equal((0x20, 0x2B, 0x1D, 0x9A, 0xC8), (dark.Base.R, dark.Card.R, dark.CardStroke.R, dark.ScrollThumb.R, dark.ScrollThumbHover.R));
        Assert.Equal((0xF3, 0xFB, 0xE5, 0x85, 0x5F), (light.Base.R, light.Card.R, light.CardStroke.R, light.ScrollThumb.R, light.ScrollThumbHover.R));
        Assert.All(new[] { dark.Base, dark.Card, dark.CardStroke, dark.ScrollThumb, dark.ScrollThumbHover, light.Base, light.Card, light.CardStroke,
            light.ScrollThumb, light.ScrollThumbHover }, grey => Assert.True(grey.R == grey.G && grey.G == grey.B, "the tokens are greys"));
    }

    [Fact]
    public void HighContrast_UsesTheSystemsColoursForTheNewTokens()
    {
        ThemePalette palette = WindowsTheme.HighContrastBlack;

        Assert.Equal(palette.Surface, palette.Base);
        Assert.Equal(palette.Surface, palette.Card);
        Assert.Equal(palette.Text, palette.CardStroke);
        Assert.Equal(palette.Text, palette.Problem);
        Assert.True(ColourMath.Contrast(palette.CardStroke, palette.Card) >= 7.0, "a card's outline is as visible as text");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheBorder_ReadsAsAnEdge_ButOnlyJust(bool dark)
    {
        ThemePalette palette = WindowsTheme.Of(dark);

        // A hairline, not a frame: visible against the surface, nowhere near the text's contrast.
        double ratio = ColourMath.Contrast(palette.Border, palette.Surface);
        Assert.InRange(ratio, 1.1, 2.0);
    }

    [Fact]
    public void TheCamelotCode_IsLegibleOnEveryKeysColour_AtBadgeSize()
    {
        foreach (MusicalKey key in MusicalKey.All())
        {
            Color colour = CamelotBadge.ColourOf(key);
            double ratio = ColourMath.Contrast(CamelotBadge.TextColourOn(colour), colour);

            Assert.True(ratio >= NormalText, $"{key.Camelot} ({key.Name}): {ratio:F2}:1 on {colour}");
        }
    }

    [Fact]
    public void EveryKey_HasItsOwnColour()
    {
        Assert.Equal(24, MusicalKey.All().Select(CamelotBadge.ColourOf).Distinct().Count());
    }

    [Fact]
    public void AKeyAndItsRelative_ShareAHue_SoMixableKeysLookAlike()
    {
        foreach (MusicalKey key in MusicalKey.All().Where(k => k.Mode == KeyMode.Major))
        {
            // The colours are whole RGB values, so the hues agree only to a degree or two.
            Assert.InRange(Math.Abs(CamelotBadge.ColourOf(key).GetHue() - CamelotBadge.ColourOf(key.Relative).GetHue()), 0, 2);
        }
    }
}

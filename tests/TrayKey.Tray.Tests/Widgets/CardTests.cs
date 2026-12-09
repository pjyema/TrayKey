// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The card and the rows in it: a rounded card on the window's base, its rows one under another with a line between, each as tall as its
/// text and control need, the name and caption said with the control, the sizes right at any DPI.</summary>
[Collection(WindowsCollection.Name)]
public class CardTests
{
    internal static readonly Color Accent = Color.FromArgb(0, 120, 212);

    internal static SettingRow Row(string name, string? caption = null, int controlWidth = 80) =>
        new(new Button { AutoSize = false, Size = new Size(controlWidth, 32) })
        {
            LabelText = name,
            CaptionText = caption,
        };

    internal static (Form Window, Card Card) Shown(ThemePalette palette, int width, params SettingRow[] rows)
    {
        var window = new Form { BackColor = palette.Base, AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(width + 40, 600) };
        var card = new Card { Palette = palette, Location = new Point(20, 20), Width = width };
        foreach (SettingRow row in rows)
        {
            card.Controls.Add(row);
        }

        window.Controls.Add(card);
        card.Height = card.GetPreferredSize(new Size(width, 0)).Height;
        OffScreen.Shown(window);
        card.PerformLayout();
        return (window, card);
    }

    [Theory]
    [InlineData(96, 1)]
    [InlineData(120, 1)]
    [InlineData(144, 2)]
    [InlineData(192, 2)]
    public void TheOutline_IsOneLogicalPixel_NeverUnderOneDevicePixel(int dpi, int stroke)
    {
        Assert.Equal(stroke, Card.StrokeAt(dpi));
    }

    [Fact]
    public void ACardsHeight_IsItsRowsAndItsOutline()
    {
        Assert.Equal(48 + 64 + 2, Card.HeightOf([48, 64], dpi: 96));
        Assert.Equal(96 + 128 + 4, Card.HeightOf([96, 128], dpi: 192));
    }

    [Fact]
    public void RowsStackFullWidthInsideTheOutline_EachAsTallAsItNeeds()
    {
        SettingRow first = Row("One");
        SettingRow second = Row("Two", "With a caption");
        (Form window, Card card) = Shown(WindowsTheme.Of(dark: false, Accent), 500, first, second);
        using (window)
        {
            int stroke = Card.StrokeAt(card.DeviceDpi);

            Assert.Equal(new Rectangle(stroke, stroke, 500 - (2 * stroke), first.Height), first.Bounds);
            Assert.Equal(stroke + first.Height, second.Top);
            Assert.True(first.Height >= SettingRow.MinimumHeightAt(false, card.DeviceDpi));
            Assert.True(second.Height >= SettingRow.MinimumHeightAt(true, card.DeviceDpi));
            Assert.Equal(card.Height, stroke + first.Height + second.Height + stroke);
        }
    }

    [Fact]
    public void ThereIsALineBetweenRows_ButNoneUnderTheLast_AndItFollowsARowAdded()
    {
        SettingRow first = Row("One");
        SettingRow second = Row("Two");
        (Form window, Card card) = Shown(WindowsTheme.Of(dark: false, Accent), 500, first, second);
        using (window)
        {
            Assert.Equal([true, false], new[] { first.ShowDivider, second.ShowDivider });

            SettingRow third = Row("Three");
            card.Controls.Add(third);

            Assert.Equal([true, true, false], new[] { first.ShowDivider, second.ShowDivider, third.ShowDivider });
        }
    }

    [Fact]
    public void TheCardIsPaintedRoundedOnTheBase_WithItsOutline()
    {
        ThemePalette palette = WindowsTheme.Of(dark: true, Accent);
        (Form window, Card card) = Shown(palette, 400, Row("One"));
        using (window)
        {
            using Bitmap picture = WidgetPictures.Of(card);

            // the corner is not the card's
            Assert.Equal(palette.Base.ToArgb(), picture.GetPixel(0, 0).ToArgb());
            Assert.Equal(palette.Base.ToArgb(), picture.GetPixel(card.Width - 1, card.Height - 1).ToArgb());
            Assert.Equal(palette.CardStroke.ToArgb(), picture.GetPixel(card.Width / 2, 0).ToArgb());                      // the outline along the top
            Assert.Equal(palette.Card.ToArgb(), picture.GetPixel(card.Width / 2, 3).ToArgb());                            // and the card inside it
        }
    }

    [Fact]
    public void TheLineBetweenRows_IsPaintedInTheOutlineColour_AndNotUnderTheLastRow()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false, Accent);
        SettingRow first = Row("One");
        SettingRow second = Row("Two");
        (Form window, Card card) = Shown(palette, 400, first, second);
        using (window)
        {
            using Bitmap picture = WidgetPictures.Of(card);
            int stroke = Card.StrokeAt(card.DeviceDpi);

            Assert.Equal(palette.CardStroke.ToArgb(), picture.GetPixel(card.Width / 2, first.Bottom - stroke).ToArgb());
            Assert.Equal(palette.Card.ToArgb(), picture.GetPixel(card.Width / 2, second.Bottom - stroke - 1).ToArgb());
        }
    }

    [Fact]
    public void TheCard_NeverTakesFocus()
    {
        (Form window, Card card) = Shown(WindowsTheme.Of(dark: false, Accent), 400, Row("One"));
        using (window)
        {
            Assert.False(card.CanSelect);
            Assert.False(card.TabStop);
        }
    }

    [Fact]
    public void ThePalette_ReachesTheRows_AndTheTextIsRecoloured()
    {
        SettingRow row = Row("One", "Caption");
        (Form window, Card card) = Shown(WindowsTheme.Of(dark: false, Accent), 400, row);
        using (window)
        {
            ThemePalette dark = WindowsTheme.Of(dark: true, Accent);
            window.BackColor = dark.Base;

            card.Palette = dark;

            Assert.Equal(dark, row.Palette);
            Assert.Equal(dark.Card, card.BackColor);
            Assert.Equal(dark.Text, row.Controls.OfType<Label>().First(label => label.Text == "One").ForeColor);
            Assert.Equal(dark.MutedText, row.Controls.OfType<Label>().First(label => label.Text == "Caption").ForeColor);
        }
    }

}

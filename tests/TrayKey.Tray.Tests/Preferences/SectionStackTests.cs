// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The stack of section headers and cards the settings window scrolls: 24 at the left, 8 at the right, headers with 24 above and 8 below,
/// 16 at the ends, wrapping a header that is too long for its width.</summary>
[Collection(WindowsCollection.Name)]
public class SectionStackTests
{
    private static readonly Color Accent = Color.FromArgb(0, 120, 212);

    private static Card CardOf(params string[] names)
    {
        var card = new Card { Palette = WindowsTheme.Of(dark: false, Accent) };
        foreach (string name in names)
        {
            card.Controls.Add(new SettingRow(new Button { AutoSize = false, Size = new Size(80, 32) }) { LabelText = name });
        }

        return card;
    }

    private static (Form Window, SectionStack Stack, Label[] Headers, Card[] Cards) Shown(int width, params string[] headers)
    {
        var window = new Form { AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(width, 800) };
        var stack = new SectionStack { Bounds = new Rectangle(0, 0, width, 800) };
        var labels = new List<Label>();
        var cards = new List<Card>();
        foreach (string text in headers)
        {
            var label = new Label { Text = text, AutoSize = true };
            Card card = CardOf("One", "Two");
            labels.Add(label);
            cards.Add(card);
            stack.Controls.Add(label);
            stack.Controls.Add(card);
        }

        window.Controls.Add(stack);
        OffScreen.Shown(window);
        stack.Height = stack.GetPreferredSize(new Size(width, 0)).Height;
        stack.PerformLayout();
        return (window, stack, [.. labels], [.. cards]);
    }

    [Theory]
    [InlineData(96, 584, 552)]
    [InlineData(144, 876, 828)]
    [InlineData(192, 1168, 1104)]
    public void ACardIsAsWideAsTheStackLessTwentyFourAtTheLeftAndEightAtTheRight_AtEveryDpi(int dpi, int width, int expected)
    {
        Assert.Equal(expected, SectionStack.CardWidthAt(width, dpi));
    }

    [Fact]
    public void TheCardsAreInsetFromTheLeftAndTheHeadersLineUpWithThem()
    {
        (Form window, SectionStack stack, Label[] headers, Card[] cards) = Shown(584, "General", "Panel");
        using (window)
        {
            int left = stack.LogicalToDeviceUnits(24);
            int right = stack.LogicalToDeviceUnits(8);

            Assert.All(cards, card => Assert.Equal(left, card.Left));
            Assert.All(cards, card => Assert.Equal(584 - left - right, card.Width));
            Assert.All(headers, header => Assert.Equal(left, header.Left));
        }
    }

    [Fact]
    public void TheFirstHeaderIsSixteenFromTheTop_AHeaderHasEightBelow_AndTwentyFourAbove_AndSixteenAreLeftAtTheBottom()
    {
        (Form window, SectionStack stack, Label[] headers, Card[] cards) = Shown(584, "General", "Panel");
        using (window)
        {
            int Px(int logical) => stack.LogicalToDeviceUnits(logical);

            Assert.Equal(Px(16), headers[0].Top);
            Assert.Equal(headers[0].Bottom + Px(8), cards[0].Top);
            Assert.Equal(cards[0].Bottom + Px(24), headers[1].Top);
            Assert.Equal(headers[1].Bottom + Px(8), cards[1].Top);
            Assert.Equal(cards[1].Bottom + Px(16), stack.GetPreferredSize(new Size(584, 0)).Height);
        }
    }

    [Fact]
    public void AHeaderTooLongForItsWidth_WrapsAndTheStackGrows()
    {
        (Form wide, SectionStack wideStack, _, _) = Shown(584, "A header");
        (Form narrow, SectionStack narrowStack, Label[] headers, _) = Shown(200, "A header that is much too long to fit in two hundred pixels");
        using (wide)
        using (narrow)
        {
            Assert.True(narrowStack.GetPreferredSize(new Size(200, 0)).Height > wideStack.GetPreferredSize(new Size(584, 0)).Height);
            Assert.True(headers[0].Right <= 200 - narrow.LogicalToDeviceUnits(8) + 1, "the header stays inside the stack");
        }
    }

    [Fact]
    public void ThePreferredHeight_IsWhatTheLayoutTakes()
    {
        (Form window, SectionStack stack, _, Card[] cards) = Shown(584, "General", "Panel", "About");
        using (window)
        {
            Assert.Equal(cards[^1].Bottom + stack.LogicalToDeviceUnits(16), stack.GetPreferredSize(new Size(584, 0)).Height);
        }
    }
}

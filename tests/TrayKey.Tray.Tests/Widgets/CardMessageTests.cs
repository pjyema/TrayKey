// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The line of words at the end of a card: wrapped in the card's width, room for two lines whatever it says, padded like a row.</summary>
[Collection(WindowsCollection.Name)]
public class CardMessageTests
{
    private static readonly Color Accent = Color.FromArgb(0, 120, 212);

    private static (Form Window, Card Card, CardMessage Message, Label Label) Shown(string text, int width)
    {
        ThemePalette palette = WindowsTheme.Of(dark: false, Accent);
        var label = new Label { Text = text, AccessibleRole = AccessibleRole.Alert };
        var message = new CardMessage(label);
        var window = new Form { BackColor = palette.Base, AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(width + 40, 400) };
        var card = new Card { Palette = palette, Location = new Point(20, 20), Width = width };
        card.Controls.Add(new SettingRow(new Button { AutoSize = false, Size = new Size(80, 32) }) { LabelText = "A setting" });
        card.Controls.Add(message);
        window.Controls.Add(card);
        card.Height = card.GetPreferredSize(new Size(width, 0)).Height;
        OffScreen.Shown(window);
        card.PerformLayout();
        return (window, card, message, label);
    }

    [Theory]
    [InlineData(96, 20, 12, 2 * 20 + 2 * 12)]
    [InlineData(144, 30, 18, (2 * 30) + (2 * 18))]
    [InlineData(192, 60, 24, (2 * 60) + (2 * 24))]
    public void TheMessage_KeepsRoomForTwoLines_AndTwelveLogicalPixelsAboveAndBelow(int dpi, int line, int padding, int twoLines)
    {
        Assert.Equal(twoLines, CardMessage.HeightAt(textHeight: 1, lineHeight: line, dpi));
        Assert.Equal(3 * line + (2 * padding), CardMessage.HeightAt(textHeight: 3 * line, lineHeight: line, dpi));
    }

    [Fact]
    public void ALongMessage_WrapsInTheCardsWidth_AndTheRowGrowsForIt()
    {
        string longText = string.Join(' ', Enumerable.Repeat("a message that goes on", 14));
        (Form shortWindow, _, CardMessage shortMessage, _) = Shown("Short.", 500);
        (Form longWindow, _, CardMessage longMessage, Label longLabel) = Shown(longText, 500);
        using (shortWindow)
        using (longWindow)
        {
            Assert.True(longMessage.Height > shortMessage.Height, $"{longMessage.Height} against {shortMessage.Height}");
            Assert.True(longLabel.Right <= longMessage.Width - longMessage.LogicalToDeviceUnits(16) + 1, "the text stays inside the padding");
            Assert.True(longLabel.Bottom <= longMessage.Height);
        }
    }

    [Fact]
    public void ThePadding_IsSixteenAcrossAndTwelveDown_LikeARow()
    {
        (Form window, _, CardMessage message, Label label) = Shown("Click a box.", 500);
        using (window)
        {
            Assert.Equal(message.LogicalToDeviceUnits(16), label.Left);
            Assert.Equal(message.LogicalToDeviceUnits(12), label.Top);
        }
    }

    [Fact]
    public void ItIsTheLastRow_SoThereIsNoLineUnderIt_AndTheOneAboveItIsDrawn()
    {
        (Form window, Card card, CardMessage message, _) = Shown("Click a box.", 500);
        using (window)
        {
            SettingRow first = card.Controls.OfType<SettingRow>().Single();

            Assert.True(first.ShowDivider);
            Assert.False(message.ShowDivider);
        }
    }

    [Fact]
    public void TheLabelKeepsItsRoleAsAnAlert_SoAScreenReaderCanHearWhatItSays()
    {
        (Form window, _, _, Label label) = Shown("Saved.", 500);
        using (window)
        {
            Assert.Equal(AccessibleRole.Alert, label.AccessibleRole);
            Assert.NotNull(label.AccessibilityObject);
        }
    }
}

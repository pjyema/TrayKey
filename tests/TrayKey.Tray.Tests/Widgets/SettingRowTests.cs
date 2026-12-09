// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>One setting in a card: the name over a caption that wraps, the control on the right, 48 or 64 logical pixels at least, the name and the
/// caption said with the control.</summary>
[Collection(WindowsCollection.Name)]
public class SettingRowTests
{
    private static readonly Color Accent = CardTests.Accent;

    private static SettingRow Row(string name, string? caption = null, int controlWidth = 80) => CardTests.Row(name, caption, controlWidth);

    private static (Form Window, Card Card) Shown(ThemePalette palette, int width, params SettingRow[] rows) => CardTests.Shown(palette, width, rows);

    [Theory]
    [InlineData(96, 48, 64)]
    [InlineData(144, 72, 96)]
    [InlineData(192, 96, 128)]
    public void ARowIsAtLeast48LogicalPixelsHigh_64WithACaption_AtEveryDpi(int dpi, int plain, int captioned)
    {
        Assert.Equal(plain, SettingRow.MinimumHeightAt(hasCaption: false, dpi));
        Assert.Equal(captioned, SettingRow.MinimumHeightAt(hasCaption: true, dpi));
        Assert.Equal(plain, SettingRow.HeightAt(hasCaption: false, textHeight: 10, controlHeight: 10, dpi));
    }

    [Theory]
    [InlineData(96, 12)]
    [InlineData(144, 18)]
    [InlineData(192, 24)]
    public void ATallRow_HasTwelveLogicalPixelsAboveAndBelow(int dpi, int padding)
    {
        Assert.Equal(200 + (2 * padding), SettingRow.HeightAt(hasCaption: true, textHeight: 200, controlHeight: 20, dpi));
        Assert.Equal(300 + (2 * padding), SettingRow.HeightAt(hasCaption: false, textHeight: 20, controlHeight: 300, dpi));
    }

    [Fact]
    public void TheName_IsTheControlsAccessibleName_AndTheCaptionItsDescription()
    {
        SettingRow row = Row("Animate the key", "Moves the key and the notes.");
        (Form window, Card _) = Shown(WindowsTheme.Of(dark: false, Accent), 500, row);
        using (window)
        {
            Assert.Equal("Animate the key", row.Control.AccessibleName);
            Assert.Equal("Moves the key and the notes.", row.Control.AccessibleDescription);

            row.LabelText = "Animar";
            row.CaptionText = null;

            Assert.Equal("Animar", row.Control.AccessibleName);
            Assert.True(string.IsNullOrEmpty(row.Control.AccessibleDescription));
        }
    }

    [Fact]
    public void ALongCaption_WrapsInTheRoomTheControlLeaves_AndTheRowGrowsForIt()
    {
        string caption = string.Join(' ', Enumerable.Repeat("words that go on and on", 12));
        SettingRow wide = Row("Name", caption, controlWidth: 120);
        SettingRow narrow = Row("Name", caption, controlWidth: 120);
        (Form windowA, Card cardA) = Shown(WindowsTheme.Of(dark: false, Accent), 700, wide);
        (Form windowB, Card cardB) = Shown(WindowsTheme.Of(dark: false, Accent), 380, narrow);
        using (windowA)
        using (windowB)
        {
            Assert.True(narrow.Height > wide.Height, $"{narrow.Height} against {wide.Height}");
            Label captionB = narrow.Controls.OfType<Label>().First(label => label.Text == caption);
            Assert.True(captionB.Right <= narrow.Control.Left - narrow.LogicalToDeviceUnits(16) + 1, "the text stops before the control, with a gap");
            Assert.True(cardA.Height > 0 && cardB.Height > 0);
        }
    }

    [Fact]
    public void TheControl_IsOnTheRightAndCentredVertically_TheTextOnTheLeft()
    {
        SettingRow row = Row("Name", "Caption", controlWidth: 100);
        (Form window, Card _) = Shown(WindowsTheme.Of(dark: false, Accent), 500, row);
        using (window)
        {
            int pad = row.LogicalToDeviceUnits(16);
            Label name = row.Controls.OfType<Label>().First(label => label.Text == "Name");

            Assert.Equal(row.Width - pad, row.Control.Right);
            Assert.InRange(row.Control.Top + (row.Control.Height / 2), (row.Height / 2) - 1, (row.Height / 2) + 1);
            Assert.Equal(pad, name.Left);
        }
    }

    [Fact]
    public void MakingAndDisposingRows_AThousandTimes_LeavesNoGdiObjectBehind()
    {
        for (int i = 0; i < 20; i++)
        {
            using var warmUp = new SettingRow(new Button()) { LabelText = "x", CaptionText = "y" };
            _ = warmUp.GetPreferredSize(new Size(400, 0));
        }

        int before = WidgetPictures.GdiObjects();
        for (int i = 0; i < 1000; i++)
        {
            using var row = new SettingRow(new Button()) { LabelText = "x", CaptionText = "y" };
            _ = row.GetPreferredSize(new Size(400, 0));
        }

        WidgetPictures.AssertNoneLeaked(before);
    }

    [Fact]
    public void WhenTheControlIsDisabled_TheWholeRowReadsAsUnavailable()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false, Accent);
        SettingRow row = Row("Light follows the music", "Off while the animation is off.");
        (Form window, Card _) = Shown(palette, 500, row);
        using (window)
        {
            Label name = row.Controls.OfType<Label>().First(label => label.Text == "Light follows the music");
            Label caption = row.Controls.OfType<Label>().First(label => label.Text == "Off while the animation is off.");
            Assert.Equal(palette.Text, name.ForeColor);

            row.Control.Enabled = false;

            Assert.NotEqual(palette.Text, name.ForeColor);
            Assert.True(ColourMath.Contrast(name.ForeColor, palette.Card) < ColourMath.Contrast(palette.Text, palette.Card));
            Assert.NotEqual(palette.MutedText, caption.ForeColor);

            row.Control.Enabled = true;

            Assert.Equal(palette.Text, name.ForeColor);
            Assert.Equal(palette.MutedText, caption.ForeColor);
        }
    }
}

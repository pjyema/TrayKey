// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The shortcut field: the box that listens for keys inside a painted host, and a Clear button beside it.</summary>
[Collection(WindowsCollection.Name)]
public class HotkeyFieldTests
{
    private static readonly Color Accent = Color.FromArgb(0, 120, 212);

    private static (Form Window, HotkeyField Field) Shown(ThemePalette? palette = null)
    {
        ThemePalette colours = palette ?? WindowsTheme.Of(dark: false, Accent);
        var window = new Form { BackColor = colours.Card, AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(500, 120) };
        var field = new HotkeyField { Palette = colours, Location = new Point(20, 20) };
        field.ClearButton.Text = "Clear";
        field.Size = field.GetPreferredSize(Size.Empty);
        window.Controls.Add(new Button { Location = new Point(20, 80) });       // first in the tab order, so it has the focus a window opens with
        window.Controls.Add(field);
        OffScreen.Shown(window);
        field.PerformLayout();
        return (window, field);
    }

    private static KeyEventArgs Down(Keys key, Keys modifiers = Keys.None) => new(key | modifiers);

    [Fact]
    public void APressIsHeardByTheBox_AndRaisedFromTheField()
    {
        (Form window, HotkeyField field) = Shown();
        using (window)
        {
            int changes = 0;
            field.ValueChanged += (_, _) => changes++;

            field.Box.Press(Down(Keys.K, Keys.Control | Keys.Alt));

            Assert.Equal(1, changes);
            Assert.Equal(new Hotkey(HotkeyModifiers.Control | HotkeyModifiers.Alt, Keys.K), field.Value);
        }
    }

    [Fact]
    public void ARefusal_ReachesTheWindowWithItsReason()
    {
        (Form window, HotkeyField field) = Shown();
        using (window)
        {
            var heard = new List<string>();
            field.Rejected += (_, why) => heard.Add(why);

            field.Box.Press(Down(Keys.K));       // a shortcut needs a modifier

            Assert.Single(heard);
            Assert.Null(field.Value);
        }
    }

    [Fact]
    public void TheClearButton_EmptiesTheField_RaisesTheChange_AndPutsTheFocusBackInTheBox()
    {
        (Form window, HotkeyField field) = Shown();
        using (window)
        {
            field.Value = new Hotkey(HotkeyModifiers.Windows | HotkeyModifiers.Shift, Keys.K);
            int changes = 0;
            field.ValueChanged += (_, _) => changes++;

            field.ClearButton.PerformClick();

            Assert.Null(field.Value);
            Assert.Equal(1, changes);
            Assert.True(field.Box.Focused);
        }
    }

    [Fact]
    public void SettingTheValue_IsNotAPress()
    {
        (Form window, HotkeyField field) = Shown();
        using (window)
        {
            int changes = 0;
            field.ValueChanged += (_, _) => changes++;

            field.Value = new Hotkey(HotkeyModifiers.Control, Keys.F9);

            Assert.Equal(0, changes);
            Assert.Equal(HotkeyText.Display(new Hotkey(HotkeyModifiers.Control, Keys.F9)), field.Box.Text);
        }
    }

    [Fact]
    public void WhileTheBoxHasFocus_TheFieldIsRecording_AndSaysSo()
    {
        (Form window, HotkeyField field) = Shown();
        using (window)
        {
            int changes = 0;
            field.RecordingChanged += (_, _) => changes++;

            field.Box.Focus();

            Assert.True(field.Recording);
            Assert.Equal(HotkeyBox.Prompt, field.Box.Text);
            Assert.True(changes >= 1);
        }
    }

    [Fact]
    public void ARowGivesTheBoxItsNameAndDescription_WhichIsWhatTakesFocus()
    {
        var field = new HotkeyField();
        var row = new SettingRow(field) { LabelText = "Show or hide the panel", CaptionText = null };
        using (row)
        {
            Assert.Equal("Show or hide the panel", field.Box.AccessibleName);
            Assert.False(string.IsNullOrEmpty(field.Box.AccessibleDescription));       // how to use it, from the box itself

            row.CaptionText = "Works from any program.";

            Assert.Equal("Works from any program.", field.Box.AccessibleDescription);
        }
    }

    [Theory]
    [InlineData(96, 200 + 8 + 70, 32)]
    [InlineData(144, 300 + 12 + 105, 48)]
    [InlineData(192, 400 + 16 + 140, 64)]
    public void TheFieldIsTheBoxTheGapAndTheButton_32LogicalPixelsHigh_AtEveryDpi(int dpi, int width, int height)
    {
        int button = 70 * dpi / 96;

        Assert.Equal(new Size(width, height), HotkeyField.PreferredAt(button, dpi));
    }

    [Fact]
    public void TheBoxIsInsideTheHostWithTwelvePixelsOfPadding_AndTheButtonIsAtTheRight()
    {
        (Form window, HotkeyField field) = Shown();
        using (window)
        {
            int pad = field.LogicalToDeviceUnits(12);
            int gap = field.LogicalToDeviceUnits(8);
            int hostWidth = field.Width - gap - field.ClearButton.Width;

            Assert.Equal(pad, field.Box.Left);
            Assert.Equal(hostWidth - (2 * pad), field.Box.Width);
            Assert.Equal(field.Width, field.ClearButton.Right);
            Assert.Equal(field.LogicalToDeviceUnits(32), field.ClearButton.Height);
            Assert.InRange(field.Box.Top + (field.Box.Height / 2), (field.Height / 2) - 1, (field.Height / 2) + 1);
        }
    }

    [Fact]
    public void TheHostIsPainted_RoundedWithABorder_AndTheBoxIsOnTheSameFill()
    {
        ThemePalette palette = WindowsTheme.Of(dark: true, Accent);
        (Form window, HotkeyField field) = Shown(palette);
        using (window)
        {
            using Bitmap picture = WidgetPictures.Of(field);
            int midY = field.Height - 4;

            Assert.Equal(palette.Card.ToArgb(), picture.GetPixel(0, 0).ToArgb());                     // the corner is not the host's
            Assert.Equal(palette.Border.ToArgb(), picture.GetPixel(field.Width / 4, 0).ToArgb());     // the border along the top
            Assert.Equal(palette.Fill.ToArgb(), picture.GetPixel(field.Width / 4, midY).ToArgb());    // the fill, which the box shares
            Assert.Equal(palette.Fill, field.Box.BackColor);
            Assert.Equal(palette.Text, field.Box.ForeColor);
        }
    }

    [Fact]
    public void WhileItListens_TheHostHasTheAccentRing()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false, Accent);
        (Form window, HotkeyField field) = Shown(palette);
        using (window)
        {
            using Bitmap resting = WidgetPictures.Of(field);
            field.Box.Focus();
            using Bitmap listening = WidgetPictures.Of(field);
            int inset = field.LogicalToDeviceUnits(2);          // the middle of the two pixel ring, inside the border

            Assert.NotEqual(palette.Accent.ToArgb(), resting.GetPixel(field.Width / 4, inset).ToArgb());
            Assert.Equal(palette.Accent.ToArgb(), listening.GetPixel(field.Width / 4, inset).ToArgb());
        }
    }

    [Fact]
    public void ItRepaintsWhenThePaletteChanges_AndTheClearButtonFollows()
    {
        (Form window, HotkeyField field) = Shown(WindowsTheme.Of(dark: false, Accent));
        using (window)
        {
            using Bitmap light = WidgetPictures.Of(field);
            ThemePalette dark = WindowsTheme.Of(dark: true, Accent);
            window.BackColor = dark.Card;
            field.Palette = dark;
            using Bitmap after = WidgetPictures.Of(field);

            Assert.False(WidgetPictures.Same(light, after));
            Assert.Equal(dark, field.ClearButton.Palette);
            Assert.Equal(dark.Fill, field.Box.BackColor);
        }
    }

    [Fact]
    public void MakingAndDisposingFields_LeavesNoGdiObjectBehind()
    {
        for (int i = 0; i < 20; i++)
        {
            using var warmUp = new HotkeyField();
        }

        int before = WidgetPictures.GdiObjects();
        for (int i = 0; i < 300; i++)
        {
            using var field = new HotkeyField();
            _ = field.GetPreferredSize(Size.Empty);
        }

        WidgetPictures.AssertNoneLeaked(before);
    }
}

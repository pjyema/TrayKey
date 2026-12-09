// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The button of Windows 11's look: plain or in the accent colour, 32 logical pixels high, still a real button for the keyboard and
/// Narrator, painted from the palette it is handed.</summary>
[Collection(WindowsCollection.Name)]
public class FluentButtonTests
{
    private static readonly Color Accent = Color.FromArgb(0, 120, 212);

    private static (Form Window, FluentButton Button) Shown(string text = "Close", ThemePalette? palette = null)
    {
        ThemePalette colours = palette ?? WindowsTheme.Of(dark: false, Accent);
        var window = new Form { BackColor = colours.Base, AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(300, 100) };
        var button = new FluentButton { Text = text, Palette = colours, Location = new Point(20, 20) };
        window.Controls.Add(button);
        OffScreen.Shown(window);
        return (window, button);
    }

    [Fact]
    public void ItIsAPushButtonNamedByItsText()
    {
        (Form window, FluentButton button) = Shown("Close");
        using (window)
        {
            Assert.Equal(AccessibleRole.PushButton, button.AccessibilityObject.Role);
            Assert.Equal("Close", button.AccessibilityObject.Name);
        }
    }

    [Fact]
    public void Space_AndTheDefaultAction_PressIt()
    {
        (Form window, FluentButton button) = Shown();
        using (window)
        {
            int clicks = 0;
            button.Click += (_, _) => clicks++;
            button.Focus();

            WidgetPictures.Tap(button, Keys.Space);
            Assert.Equal(1, clicks);

            button.AccessibilityObject.DoDefaultAction();
            Assert.Equal(2, clicks);
        }
    }

    [Fact]
    public void ItIsAnIButtonControl_SoEnterPressesItWhenItIsTheWindowsDefault()
    {
        (Form window, FluentButton button) = Shown();
        using (window)
        {
            int clicks = 0;
            button.Click += (_, _) => clicks++;
            window.AcceptButton = button;

            ((IButtonControl)button).PerformClick();

            Assert.Equal(1, clicks);
            Assert.Same(button, window.AcceptButton);
        }
    }

    [Theory]
    [InlineData(96, 32)]
    [InlineData(144, 48)]
    [InlineData(192, 64)]
    public void ItIs32LogicalPixelsHigh_AtEveryDpi(int dpi, int expected)
    {
        Assert.Equal(expected, FluentButton.PreferredAt(textWidth: 20, minimumLogicalWidth: 0, dpi).Height);
    }

    [Theory]
    [InlineData(96, 40)]
    [InlineData(144, 60)]
    [InlineData(192, 80)]
    public void ItIsAsWideAsItsTextAndTwelveLogicalPixelsEitherSide(int dpi, int expected)
    {
        int text = 16 * dpi / 96;

        Assert.Equal(expected, FluentButton.PreferredAt(text, minimumLogicalWidth: 0, dpi).Width);
    }

    [Theory]
    [InlineData(96, 96)]
    [InlineData(144, 144)]
    [InlineData(192, 192)]
    public void ADialogsButton_IsAtLeast96LogicalPixelsWide_HoweverShortItsText(int dpi, int expected)
    {
        Assert.Equal(expected, FluentButton.PreferredAt(textWidth: 10, minimumLogicalWidth: 96, dpi).Width);
        Assert.Equal(expected + 40, FluentButton.PreferredAt(expected + 40 - (2 * 12 * dpi / 96), minimumLogicalWidth: 96, dpi).Width);
    }

    [Fact]
    public void ItsPreferredSize_IsWhatTheLayoutUses_AtTheScreensDpi()
    {
        (Form window, FluentButton button) = Shown("Close");
        using (window)
        {
            button.MinimumLogicalWidth = 96;
            Size preferred = button.GetPreferredSize(Size.Empty);

            Assert.Equal(button.LogicalToDeviceUnits(32), preferred.Height);
            Assert.True(preferred.Width >= button.LogicalToDeviceUnits(96));
        }
    }

    [Fact]
    public void ThePlainButton_IsFilledWithTheControlFill_AndTheAccentButtonWithTheAccent()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false, Accent);
        (Form window, FluentButton button) = Shown(text: string.Empty, palette);
        using (window)
        {
            using (Bitmap plain = WidgetPictures.Of(button))
            {
                Assert.Equal(palette.Fill.ToArgb(), plain.GetPixel(button.Width / 2, button.Height / 2).ToArgb());
            }

            button.Kind = FluentButtonKind.Accent;
            using Bitmap accent = WidgetPictures.Of(button);
            Assert.Equal(palette.Accent.ToArgb(), accent.GetPixel(button.Width / 2, button.Height / 2).ToArgb());
        }
    }

    [Fact]
    public void ItsCorners_AreTheColourOfWhatItSitsOn()
    {
        ThemePalette palette = WindowsTheme.Of(dark: true, Accent);
        (Form window, FluentButton button) = Shown("Close", palette);
        using (window)
        {
            using Bitmap picture = WidgetPictures.Of(button);

            Assert.Equal(palette.Base.ToArgb(), picture.GetPixel(0, 0).ToArgb());
            Assert.Equal(palette.Base.ToArgb(), picture.GetPixel(button.Width - 1, button.Height - 1).ToArgb());
        }
    }

    [Fact]
    public void ItRepaintsWhenThePaletteChanges()
    {
        (Form window, FluentButton button) = Shown("Close", WindowsTheme.Of(dark: false, Accent));
        using (window)
        {
            using Bitmap light = WidgetPictures.Of(button);
            button.Palette = WindowsTheme.Of(dark: true, Accent);
            window.BackColor = button.Palette.Base;
            using Bitmap dark = WidgetPictures.Of(button);

            Assert.False(WidgetPictures.Same(light, dark));
        }
    }

    [Fact]
    public void WhenItIsDisabled_ItHasNoFill()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false, Accent);
        (Form window, FluentButton button) = Shown(string.Empty, palette);
        using (window)
        {
            button.Enabled = false;
            using Bitmap picture = WidgetPictures.Of(button);

            Assert.Equal(palette.Base.ToArgb(), picture.GetPixel(button.Width / 2, button.Height / 2).ToArgb());
        }
    }

    [Fact]
    public void ThePointerLightensIt_AndPressingDarkensIt()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false, Accent);
        (Form window, FluentButton button) = Shown(string.Empty, palette);
        using (window)
        {
            button.ShowAsPointedAt(hovered: true, pressed: false);
            using Bitmap hover = WidgetPictures.Of(button);
            button.ShowAsPointedAt(hovered: true, pressed: true);
            using Bitmap pressed = WidgetPictures.Of(button);

            Assert.Equal(palette.FillHover.ToArgb(), hover.GetPixel(button.Width / 2, button.Height / 2).ToArgb());
            Assert.Equal(palette.FillPressed.ToArgb(), pressed.GetPixel(button.Width / 2, button.Height / 2).ToArgb());
        }
    }
}

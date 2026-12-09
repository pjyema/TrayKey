// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The switch: a check box for the keyboard and Narrator, a pill with a knob to look at, in the accent colour when on.</summary>
[Collection(WindowsCollection.Name)]
public class ToggleSwitchTests
{
    private static readonly Color Accent = Color.FromArgb(0, 120, 212);

    private static (Form Window, ToggleSwitch Switch) Shown(ThemePalette? palette = null)
    {
        ThemePalette colours = palette ?? WindowsTheme.Of(dark: false, Accent);
        var window = new Form { BackColor = colours.Card, AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(200, 100) };
        var toggle = new ToggleSwitch { Palette = colours, Location = new Point(20, 20), AccessibleName = "Animate the key" };
        toggle.Size = toggle.GetPreferredSize(Size.Empty);
        window.Controls.Add(toggle);
        OffScreen.Shown(window);
        return (window, toggle);
    }

    /// <summary>The colour at the centre of the knob when the switch is on or off: the knob is the only thing there.</summary>
    private static Color KnobCentre(ToggleSwitch toggle, bool on)
    {
        toggle.Checked = on;
        using Bitmap picture = WidgetPictures.Of(toggle);
        Size track = ToggleSwitch.TrackAt(toggle.DeviceDpi);
        int x = on ? (toggle.Width + track.Width) / 2 - (track.Height / 2) : (toggle.Width - track.Width) / 2 + (track.Height / 2);
        return picture.GetPixel(x, toggle.Height / 2);
    }

    [Fact]
    public void ARowAsksForItsPreferredSize_SoItIsTheTrackAndTheRoomRoundIt()
    {
        var toggle = new ToggleSwitch();
        using var row = new SettingRow(toggle) { LabelText = "Animate" };

        Assert.True(toggle.AutoSize);
        Assert.Equal(ToggleSwitch.PreferredAt(toggle.DeviceDpi), toggle.GetPreferredSize(Size.Empty));
    }

    [Fact]
    public void ItIsACheckButton_WithItsRowsName_AndItsState()
    {
        (Form window, ToggleSwitch toggle) = Shown();
        using (window)
        {
            Assert.Equal(AccessibleRole.CheckButton, toggle.AccessibilityObject.Role);
            Assert.Equal("Animate the key", toggle.AccessibilityObject.Name);
            Assert.False(toggle.AccessibilityObject.State.HasFlag(AccessibleStates.Checked));

            toggle.Checked = true;

            Assert.True(toggle.AccessibilityObject.State.HasFlag(AccessibleStates.Checked));
        }
    }

    [Fact]
    public void Space_AClick_AndTheDefaultAction_Toggle()
    {
        (Form window, ToggleSwitch toggle) = Shown();
        using (window)
        {
            var seen = new List<bool>();
            toggle.CheckedChanged += (_, _) => seen.Add(toggle.Checked);
            toggle.Focus();

            WidgetPictures.Tap(toggle, Keys.Space);
            toggle.AccessibilityObject.DoDefaultAction();
            toggle.AccessibilityObject.DoDefaultAction();

            Assert.Equal([true, false, true], seen);
        }
    }

    [Theory]
    [InlineData(96, 40, 20, 12, 14)]
    [InlineData(144, 60, 30, 18, 21)]
    [InlineData(192, 80, 40, 24, 28)]
    public void TheTrackIs40By20AndTheKnob12Or14_AtEveryDpi(int dpi, int width, int height, int knob, int hovered)
    {
        Assert.Equal(new Size(width, height), ToggleSwitch.TrackAt(dpi));
        Assert.Equal(knob, ToggleSwitch.KnobAt(hovered: false, dpi));
        Assert.Equal(hovered, ToggleSwitch.KnobAt(hovered: true, dpi));
        Assert.Equal(new Size(width + (4 * dpi / 96), height + (4 * dpi / 96)), ToggleSwitch.PreferredAt(dpi));
    }

    [Fact]
    public void Off_ItIsAnOutlinedTrackWithAMutedKnobAtTheLeft_On_AnAccentTrackWithALightKnobAtTheRight()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false, Accent);
        (Form window, ToggleSwitch toggle) = Shown(palette);
        using (window)
        {
            Assert.Equal(palette.MutedText.ToArgb(), KnobCentre(toggle, on: false).ToArgb());
            Assert.Equal(palette.AccentText.ToArgb(), KnobCentre(toggle, on: true).ToArgb());

            toggle.Checked = true;
            using Bitmap on = WidgetPictures.Of(toggle);
            Size track = ToggleSwitch.TrackAt(toggle.DeviceDpi);
            int left = ((toggle.Width - track.Width) / 2) + (track.Height / 2);
            // the track, where the knob is not
            Assert.Equal(palette.Accent.ToArgb(), on.GetPixel(left, toggle.Height / 2).ToArgb());

            toggle.Checked = false;
            using Bitmap off = WidgetPictures.Of(toggle);
            int right = ((toggle.Width + track.Width) / 2) - (track.Height / 2);
            Assert.Equal(palette.Card.ToArgb(), off.GetPixel(right, toggle.Height / 2).ToArgb());                    // no fill when off
            Assert.Equal(palette.Border.ToArgb(), off.GetPixel(toggle.Width / 2, (toggle.Height - track.Height) / 2).ToArgb());   // but the outline
        }
    }

    [Fact]
    public void UnderThePointer_TheKnobGrows()
    {
        (Form window, ToggleSwitch toggle) = Shown();
        using (window)
        {
            toggle.Checked = false;
            Size track = ToggleSwitch.TrackAt(toggle.DeviceDpi);
            int knob = ToggleSwitch.KnobAt(hovered: false, toggle.DeviceDpi);
            int bigger = ToggleSwitch.KnobAt(hovered: true, toggle.DeviceDpi);
            int centre = ((toggle.Width - track.Width) / 2) + (track.Height / 2);
            int edge = centre + (knob / 2);          // the first pixel outside the knob at rest, inside it when it has grown
            Assert.True(bigger > knob);

            using Bitmap rest = WidgetPictures.Of(toggle);
            toggle.ShowAsPointedAt(hovered: true);
            using Bitmap hover = WidgetPictures.Of(toggle);

            Assert.NotEqual(rest.GetPixel(edge, toggle.Height / 2).ToArgb(), hover.GetPixel(edge, toggle.Height / 2).ToArgb());
        }
    }

    [Fact]
    public void WhenItIsDisabled_TheKnobIsFainter()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false, Accent);
        (Form window, ToggleSwitch toggle) = Shown(palette);
        using (window)
        {
            Color enabled = KnobCentre(toggle, on: true);
            toggle.Enabled = false;
            Color disabled = KnobCentre(toggle, on: true);

            Assert.NotEqual(enabled.ToArgb(), disabled.ToArgb());
            Assert.True(ColourMath.Contrast(disabled, palette.Card) < ColourMath.Contrast(enabled, palette.Card));
        }
    }

    [Fact]
    public void ItRepaintsWhenThePaletteChanges()
    {
        (Form window, ToggleSwitch toggle) = Shown(WindowsTheme.Of(dark: false, Accent));
        using (window)
        {
            toggle.Checked = true;
            using Bitmap light = WidgetPictures.Of(toggle);
            ThemePalette dark = WindowsTheme.Of(dark: true, Color.FromArgb(200, 40, 40));
            window.BackColor = dark.Card;
            toggle.Palette = dark;
            using Bitmap after = WidgetPictures.Of(toggle);

            Assert.False(WidgetPictures.Same(light, after));
            Size track = ToggleSwitch.TrackAt(toggle.DeviceDpi);
            Assert.Equal(dark.Accent.ToArgb(), after.GetPixel(((toggle.Width - track.Width) / 2) + (track.Height / 2), toggle.Height / 2).ToArgb());
        }
    }

    [Fact]
    public void ItsFocusRing_IsDrawnInTheRoomRoundTheTrack_OnlyForTheKeyboard()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false, Accent);
        (Form window, ToggleSwitch toggle) = Shown(palette);
        using (window)
        {
            using Bitmap plain = WidgetPictures.Of(toggle);
            Assert.Equal(palette.Card.ToArgb(), plain.GetPixel(toggle.Width / 2, 0).ToArgb());          // nothing in the margin
            Assert.Equal(palette.Card.ToArgb(), plain.GetPixel(toggle.Width / 2, toggle.Height - 1).ToArgb());
        }
    }
}

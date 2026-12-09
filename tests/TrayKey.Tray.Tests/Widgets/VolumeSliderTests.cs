// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The volume slider in the analysis window's foot: keys, wheel and pointer move it in steps, it is a Slider to a screen reader, and its
/// sizes are logical pixels.</summary>
[Collection(WindowsCollection.Name)]
public sealed class VolumeSliderTests
{
    private static VolumeSlider Slider(int value = 50)
    {
        var slider = new VolumeSlider { Value = value };
        slider.CreateControl();
        return slider;
    }

    [Theory]
    [InlineData(Keys.Right, 55)]
    [InlineData(Keys.Left, 45)]
    [InlineData(Keys.Up, 55)]
    [InlineData(Keys.Down, 45)]
    [InlineData(Keys.PageUp, 60)]
    [InlineData(Keys.PageDown, 40)]
    [InlineData(Keys.Home, 0)]
    [InlineData(Keys.End, 100)]
    public void TheKeys_MoveTheValue_AndSayWhenTheyAreDone(Keys key, int expected)
    {
        using VolumeSlider slider = Slider();
        int changed = 0, committed = 0;
        slider.ValueChanged += (_, _) => changed++;
        slider.Committed += (_, _) => committed++;

        Assert.True(slider.HandleKey(key));

        Assert.Equal(expected, slider.Value);
        Assert.Equal(1, changed);
        Assert.Equal(1, committed);
    }

    [Fact]
    public void TheValue_NeverLeavesZeroToOneHundred_AndAKeyThatChangesNothingSaysNothing()
    {
        using VolumeSlider slider = Slider(98);
        int changed = 0;
        slider.ValueChanged += (_, _) => changed++;

        slider.HandleKey(Keys.PageUp);
        Assert.Equal(100, slider.Value);
        slider.HandleKey(Keys.PageUp);
        Assert.Equal(1, changed);
        slider.Value = 400;
        Assert.Equal(100, slider.Value);
        slider.Value = -3;
        Assert.Equal(0, slider.Value);
    }

    [Fact]
    public void TheWheel_MovesFivePercent_PerNotch()
    {
        using VolumeSlider slider = Slider();

        slider.Wheel(120);
        Assert.Equal(55, slider.Value);
        slider.Wheel(-240);
        Assert.Equal(45, slider.Value);
    }

    [Theory]
    [InlineData(96)]
    [InlineData(144)]
    [InlineData(192)]
    public void ThePointer_SetsTheValueFromWhereItIs_AtEveryDpi(int dpi)
    {
        using VolumeSlider slider = Slider();
        Size size = VolumeSlider.SizeAt(dpi);
        Assert.Equal(LogicalUnits.ToDevice(VolumeSlider.LogicalWidth, dpi), size.Width);
        Assert.Equal(LogicalUnits.ToDevice(VolumeSlider.LogicalHeight, dpi), size.Height);

        Rectangle track = VolumeSlider.TrackAt(size, dpi);
        slider.PointAt(track.Left, track);
        Assert.Equal(0, slider.Value);
        slider.PointAt(track.Right, track);
        Assert.Equal(100, slider.Value);
        slider.PointAt(track.Left + (track.Width / 2), track);
        Assert.InRange(slider.Value, 49, 51);
    }

    [Fact]
    public void ToAScreenReader_ItIsAVolumeSlider_WithItsValueInPercent()
    {
        using VolumeSlider slider = Slider(70);
        slider.AccessibleName = "Volume";

        AccessibleObject accessible = slider.AccessibilityObject;

        Assert.Equal(AccessibleRole.Slider, accessible.Role);
        Assert.Equal("Volume", accessible.Name);
        Assert.Equal("70 %", accessible.Value);
    }

    [Fact]
    public void TheFocusRing_IsDrawnOnlyWithTheFocus()
    {
        using VolumeSlider slider = Slider();
        slider.Size = new Size(200, 40);
        using var plain = new Bitmap(200, 40);
        using var focused = new Bitmap(200, 40);

        slider.DrawTo(plain, focused: false);
        slider.DrawTo(focused, focused: true);

        bool differ = false;
        for (int y = 0; y < 40 && !differ; y++)
        {
            for (int x = 0; x < 200 && !differ; x++)
            {
                differ = plain.GetPixel(x, y) != focused.GetPixel(x, y);
            }
        }

        Assert.True(differ);
    }
}

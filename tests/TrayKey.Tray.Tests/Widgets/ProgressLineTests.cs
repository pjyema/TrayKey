// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The progress bar: whole percents, the accent for what is done, never a clock of its own.</summary>
[Collection(WindowsCollection.Name)]
public class ProgressLineTests
{
    private static readonly Color Accent = Color.FromArgb(0, 120, 212);

    [Theory]
    [InlineData(0, 100, 0)]
    [InlineData(1, 100, 1)]
    [InlineData(999, 1000, 99)]
    [InlineData(100, 100, 100)]
    [InlineData(150, 100, 100)]
    [InlineData(-5, 100, 0)]
    [InlineData(50, 0, 0)]
    [InlineData(50, -1, 0)]
    public void ThePercentIsWhole_NeverPastTheEnds_AndZeroWhileTheTotalIsUnknown(long received, long total, int expected) =>
        Assert.Equal(expected, ProgressLine.PercentOf(received, total));

    [Theory]
    [InlineData(200, 0, 0)]
    [InlineData(200, 50, 100)]
    [InlineData(200, 100, 200)]
    [InlineData(200, 250, 200)]
    [InlineData(0, 40, 0)]
    public void TheFinishedPart_IsThatShareOfTheTrack(int width, int percent, int expected) =>
        Assert.Equal(expected, ProgressLine.FilledWidth(width, percent));

    [Fact]
    public void TheValue_IsHeldBetween0And100()
    {
        using var line = new ProgressLine { Percent = 140 };
        Assert.Equal(100, line.Percent);

        line.Percent = -3;

        Assert.Equal(0, line.Percent);
    }

    [Fact]
    public void ItIsAProgressBarForAScreenReader_AndSaysItsPercent()
    {
        using var line = new ProgressLine { Percent = 40 };

        Assert.Equal(AccessibleRole.ProgressBar, line.AccessibilityObject.Role);
        Assert.Equal("40%", line.AccessibilityObject.Value);
        Assert.False(line.TabStop);
    }

    [Fact]
    public void ItIsAsHighAsItsLogicalHeight_AtTheScaleItIsAt()
    {
        using var line = new ProgressLine();

        Assert.Equal(LogicalUnits.ToDevice(ProgressLine.LogicalHeight, line.DeviceDpi), line.GetPreferredSize(new Size(300, 0)).Height);
    }

    [Fact]
    public void WhatIsDone_IsTheAccent_AndTheRestIsTheTrack()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false, Accent);
        using var window = new Form { BackColor = palette.Card, AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(300, 60) };
        var line = new ProgressLine { Palette = palette, Percent = 50, Location = new Point(10, 20) };
        line.Size = line.GetPreferredSize(new Size(280, 0));
        window.Controls.Add(line);
        OffScreen.Shown(window);

        using Bitmap picture = WidgetPictures.Of(line);
        int middle = line.Height / 2;

        Assert.Equal(palette.Accent.ToArgb(), picture.GetPixel(line.Width / 4, middle).ToArgb());
        Assert.Equal(palette.Fill.ToArgb(), picture.GetPixel(line.Width * 3 / 4, middle).ToArgb());
    }

    [Fact]
    public void InHighContrast_TheTrackIsOutlinedInTheTextColour()
    {
        ThemePalette palette = WindowsTheme.HighContrastBlack;
        using var window = new Form { BackColor = palette.Base, AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(300, 60) };
        var line = new ProgressLine { Palette = palette, Percent = 0, Location = new Point(10, 20) };
        line.Size = line.GetPreferredSize(new Size(280, 0));
        window.Controls.Add(line);
        OffScreen.Shown(window);

        using Bitmap picture = WidgetPictures.Of(line);

        Assert.Equal(palette.Text.ToArgb(), picture.GetPixel(line.Width / 2, 0).ToArgb());
    }
}

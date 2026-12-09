// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The panel rising into its place as it opens from the tray: it starts one gap of the taskbar lower and comes up on the frame clock, never
/// laying anything out, and only where motion is allowed and the panel is not opening where it was put.</summary>
[Collection(WindowsCollection.Name)]
public class PanelRiseTests
{
    private static readonly PanelState Moving = new() { Animate = true };
    private static readonly PanelState Still = new() { Animate = false };

    private static Rectangle Work => Screen.PrimaryScreen!.WorkingArea;

    private static Point Tray => new(Work.Right - 5, Work.Bottom + 5);

    private static InfoPanel Panel(SteppedTime time, bool windowsAnimates = true) => new(time, () => windowsAnimates)
    {
        StartPosition = FormStartPosition.Manual,
        Location = new Point(-32000, -32000),
        ShowInTaskbar = false,
        Opacity = 0,
    };

    /// <summary>Where a panel in this state opens when it does not rise: the place a rising one arrives at.</summary>
    private static Point PlaceOf(PanelState state)
    {
        using InfoPanel plain = Panel(new SteppedTime());
        plain.ShowState(state with { Animate = false });
        plain.ShowNearTray(Tray);
        return plain.Location;
    }

    private static void Frames(InfoPanel panel, SteppedTime time, int count, double milliseconds = 8)
    {
        for (int i = 0; i < count; i++)
        {
            time.Advance(TimeSpan.FromMilliseconds(milliseconds));
            panel.Clock.TickForTest();
        }
    }

    [Theory]
    [InlineData(96, 12)]
    [InlineData(144, 18)]
    [InlineData(192, 24)]
    public void ItStartsTwelveLogicalPixelsLow_AtEveryDpi(int dpi, int device) => Assert.Equal(device, PanelRise.DistanceAt(dpi));

    [Fact]
    public void ItOpensLow_ComesUpWithoutEverGoingBack_AndSitsWhereANonRisingPanelWouldBe()
    {
        Point place = PlaceOf(Moving);
        var time = new SteppedTime();
        using InfoPanel panel = Panel(time);
        panel.ShowState(Moving);

        panel.ShowNearTray(Tray);

        int rise = PanelRise.DistanceAt(panel.DeviceDpi);
        Assert.Equal(place.X, panel.Location.X);
        Assert.Equal(place.Y + rise, panel.Location.Y);
        var heights = new List<int> { panel.Location.Y };
        for (int frame = 0; frame < 60; frame++)
        {
            Frames(panel, time, 1);
            heights.Add(panel.Location.Y);
        }

        Assert.Equal(heights.OrderByDescending(y => y), heights);        // it never goes back down
        Assert.Equal(place, panel.Location);
        Assert.InRange(heights.FindIndex(y => y == place.Y), 1, 37);      // and has arrived within about 0.3 s at 8 ms a frame
    }

    [Fact]
    public void ItArrivesAtTheSameTime_WhateverTheRateOfTheFrames()
    {
        var slow = new SteppedTime();
        var fast = new SteppedTime();
        using InfoPanel slowPanel = Panel(slow);
        using InfoPanel fastPanel = Panel(fast);
        slowPanel.ShowState(Moving);
        fastPanel.ShowState(Moving);
        slowPanel.ShowNearTray(Tray);
        fastPanel.ShowNearTray(Tray);

        Frames(slowPanel, slow, 6, milliseconds: 33.3333333);       // 0.2 s at 30 frames a second
        Frames(fastPanel, fast, 24, milliseconds: 8.3333333);       // 0.2 s at 120

        Assert.Equal(slowPanel.Location, fastPanel.Location);
    }

    [Fact]
    public void AFrameOfTheRise_NeverLaysAnythingOut()
    {
        var time = new SteppedTime();
        using InfoPanel panel = Panel(time);
        panel.ShowState(Moving);
        panel.ShowNearTray(Tray);
        int layouts = panel.LayoutCount;

        Frames(panel, time, 40);

        Assert.Equal(layouts, panel.LayoutCount);
    }

    [Fact]
    public void ThereIsNoRise_WhereThePersonTurnedMotionOff_OrWindowsHas()
    {
        Point place = PlaceOf(Moving);
        var time = new SteppedTime();

        using (InfoPanel off = Panel(time))
        {
            off.ShowState(Still);
            off.ShowNearTray(Tray);
            Assert.Equal(place, off.Location);
        }

        using InfoPanel windows = Panel(time, windowsAnimates: false);
        windows.ShowState(Moving);
        windows.ShowNearTray(Tray);
        Assert.Equal(place, windows.Location);
    }

    [Fact]
    public void ThereIsNoRise_WhereAPinnedPanelOpensWhereItWasPut()
    {
        var time = new SteppedTime();
        using InfoPanel panel = Panel(time);
        panel.ShowState(Moving);
        panel.Pinned = true;
        var put = new Point(Work.Left + 120, Work.Top + 60);
        panel.PinnedPlace = put;

        panel.ShowNearTray(Tray);

        Assert.Equal(put, panel.Location);
    }

    [Fact]
    public void APanelThatGrowsWhileItRises_ArrivesAtTheNewPlace()
    {
        var notice = new PanelNotice("A notice", ["That says a good deal more than the panel did before, over two or three lines of its width."]);
        PanelState taller = Moving with { Notice = notice };
        Point newPlace = PlaceOf(taller);
        var time = new SteppedTime();
        using InfoPanel panel = Panel(time);
        panel.ShowState(Moving);
        panel.ShowNearTray(Tray);
        Frames(panel, time, 3);

        panel.ShowState(taller);
        Frames(panel, time, 60);

        Assert.Equal(newPlace, panel.Location);
    }

    [Fact]
    public void APanelHiddenWhileItRises_IsAtItsPlaceForTheNextTime_AndTheClockHasStopped()
    {
        Point place = PlaceOf(Moving);
        var time = new SteppedTime();
        using InfoPanel panel = Panel(time);
        panel.ShowState(Moving);
        panel.ShowNearTray(Tray);
        Frames(panel, time, 3);
        Assert.NotEqual(place, panel.Location);

        panel.Hide();

        Assert.Equal(place, panel.Location);
        Assert.False(panel.Clock.IsRunning);
        Assert.False(panel.Clock.HasThreadForTest);
    }

    [Fact]
    public void AWindowSomeoneElseMovedWhileItRose_IsLeftWhereTheyPutIt()
    {
        var time = new SteppedTime();
        using InfoPanel panel = Panel(time);
        panel.ShowState(Moving);
        panel.ShowNearTray(Tray);
        Frames(panel, time, 2);
        var theirs = new Point(Work.Left + 200, Work.Top + 100);

        panel.Location = theirs;
        Frames(panel, time, 40);

        Assert.Equal(theirs, panel.Location);
    }
}

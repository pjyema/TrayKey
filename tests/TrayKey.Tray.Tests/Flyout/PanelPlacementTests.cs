// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

public class PanelPlacementTests
{
    private const int Gap = 12;
    private static readonly Size Panel = new(336, 192);

    // A 1920x1080 screen. The taskbar takes 48 px from one side, which is what the work area shows.
    private static readonly Rectangle Display = new(0, 0, 1920, 1080);

    private static Point Locate(Rectangle workArea, Point anchor, Rectangle? screen = null, Size? panel = null) =>
        PanelPlacement.Locate(screen ?? Display, workArea, anchor, panel ?? Panel, Gap);

    [Fact]
    public void ATaskbarAtTheBottom_HasThePanelSitAboveIt_CentredOnTheClick()
    {
        var workArea = new Rectangle(0, 0, 1920, 1032);

        Point location = Locate(workArea, anchor: new Point(1500, 1056));

        Assert.Equal(new Point(1500 - 168, 1032 - 192 - Gap), location);
    }

    [Fact]
    public void ATaskbarAtTheTop_HasThePanelHangBelowIt()
    {
        var workArea = new Rectangle(0, 48, 1920, 1032);

        Point location = Locate(workArea, anchor: new Point(1500, 24));

        Assert.Equal(new Point(1500 - 168, 48 + Gap), location);
    }

    [Fact]
    public void ATaskbarOnTheLeft_HasThePanelBesideIt_CentredVerticallyOnTheClick()
    {
        var workArea = new Rectangle(64, 0, 1856, 1080);

        Point location = Locate(workArea, anchor: new Point(32, 600));

        Assert.Equal(new Point(64 + Gap, 600 - 96), location);
    }

    [Fact]
    public void ATaskbarOnTheRight_HasThePanelBesideIt()
    {
        var workArea = new Rectangle(0, 0, 1856, 1080);

        Point location = Locate(workArea, anchor: new Point(1888, 600));

        Assert.Equal(new Point(1856 - 336 - Gap, 600 - 96), location);
    }

    [Fact]
    public void AClickNearTheCorner_KeepsThePanelOnScreen()
    {
        var workArea = new Rectangle(0, 0, 1920, 1032);

        Point location = Locate(workArea, anchor: new Point(1915, 1056));

        Assert.Equal(1920 - 336 - Gap, location.X);
    }

    [Fact]
    public void AClickNearTheLeftEdge_KeepsThePanelOnScreen()
    {
        var workArea = new Rectangle(0, 0, 1920, 1032);

        Assert.Equal(Gap, Locate(workArea, anchor: new Point(5, 1056)).X);
    }

    [Fact]
    public void AnAutoHidingTaskbar_TakesNothingFromTheWorkArea_SoTheNearestEdgeToTheClickIsUsed()
    {
        Point atBottom = Locate(Display, anchor: new Point(1500, 1075));
        Point atTop = Locate(Display, anchor: new Point(1500, 4));

        Assert.Equal(1080 - 192 - Gap, atBottom.Y);
        Assert.Equal(Gap, atTop.Y);
    }

    [Fact]
    public void OnASecondScreenLeftOfThePrimary_TheCoordinatesAreNegative_AndStillWork()
    {
        var screen = new Rectangle(-1920, 0, 1920, 1080);
        var workArea = new Rectangle(-1920, 0, 1920, 1032);

        Point location = Locate(workArea, anchor: new Point(-400, 1056), screen);

        Assert.Equal(new Point(-400 - 168, 1032 - 192 - Gap), location);
    }

    [Fact]
    public void APanelBiggerThanTheWorkArea_DoesNotThrow_AndStartsAtTheEdge()
    {
        var workArea = new Rectangle(0, 0, 300, 200);
        var screen = new Rectangle(0, 0, 300, 248);

        Point location = Locate(workArea, anchor: new Point(150, 224), screen);

        Assert.Equal(Gap, location.X);
    }

    [Theory]
    [InlineData(0, 0, 1920, 1032, 1500, 1056, "Bottom")]
    [InlineData(0, 48, 1920, 1032, 1500, 24, "Top")]
    [InlineData(64, 0, 1856, 1080, 32, 600, "Left")]
    [InlineData(0, 0, 1856, 1080, 1888, 600, "Right")]
    [InlineData(0, 0, 1920, 1080, 1000, 1070, "Bottom")]
    [InlineData(0, 0, 1920, 1080, 1000, 10, "Top")]
    [InlineData(0, 0, 1920, 1080, 10, 500, "Left")]
    [InlineData(0, 0, 1920, 1080, 1910, 500, "Right")]
    public void TheTaskbarsEdge_IsTheSideTheWorkAreaLost_OrTheNearestToTheClickWhenItLostNone(
        int x, int y, int width, int height, int clickX, int clickY, string expected)
    {
        Assert.Equal(Enum.Parse<TaskbarEdge>(expected), PanelPlacement.EdgeOf(Display, new Rectangle(x, y, width, height), new Point(clickX,
            clickY)));
    }

    // With no click to go by (a hotkey), the panel opens where the notification area is: the far end of the edge.
    [Theory]
    [InlineData(0, 0, 1920, 1032, 1919, 1079)]      // taskbar at the bottom: the tray is at the right
    [InlineData(0, 48, 1920, 1032, 1919, 0)]        // at the top: still at the right
    [InlineData(64, 0, 1856, 1080, 0, 1079)]        // on the left: the tray is at the bottom
    [InlineData(0, 0, 1856, 1080, 1919, 1079)]      // on the right: likewise
    [InlineData(0, 0, 1920, 1080, 1919, 1079)]      // auto-hide takes nothing: taken to be at the bottom
    public void WithNoClick_ThePanelOpensAtTheTray(int x, int y, int width, int height, int expectedX, int expectedY)
    {
        Point corner = PanelPlacement.TrayCorner(Display, new Rectangle(x, y, width, height));

        Assert.Equal(new Point(expectedX, expectedY), corner);
    }

    [Fact]
    public void TheTrayCorner_PutsThePanelAgainstTheTaskbar_InsideTheScreen()
    {
        var workArea = new Rectangle(0, 0, 1920, 1032);

        Point location = Locate(workArea, PanelPlacement.TrayCorner(Display, workArea));

        Assert.Equal(new Point(1920 - Gap - Panel.Width, 1032 - Panel.Height - Gap), location);
    }

    private static readonly Rectangle Left = new(0, 0, 1920, 1032);
    private static readonly Rectangle Right = new(1920, 0, 1920, 1032);

    [Fact]
    public void ASavedPlaceInsideAWorkingArea_IsRestored()
    {
        Point? place = PanelPlacement.Restore(new Point(300, 200), Panel, [Left]);

        Assert.Equal(new Point(300, 200), place);
    }

    [Fact]
    public void ASavedPlaceOnTheSecondMonitor_IsRestoredWhileThatMonitorIsThere_AndNotWhenItIsGone()
    {
        var saved = new Point(2400, 300);

        Assert.Equal(saved, PanelPlacement.Restore(saved, Panel, [Left, Right]));
        Assert.Null(PanelPlacement.Restore(saved, Panel, [Left]));         // unplugged: back to the tray
    }

    [Theory]
    [InlineData(1700, 200)]        // hangs off the right edge
    [InlineData(-100, 200)]        // off the left
    [InlineData(300, 900)]         // off the bottom, into the taskbar's strip
    [InlineData(300, -50)]         // off the top
    public void APlaceThatWouldPutThePanelHalfOffScreen_IsNotRestored(int x, int y)
    {
        Assert.Null(PanelPlacement.Restore(new Point(x, y), Panel, [Left]));
    }

    [Fact]
    public void APlaceThatFitsExactlyAgainstTheEdges_IsRestored()
    {
        Assert.Equal(new Point(0, 0), PanelPlacement.Restore(new Point(0, 0), Panel, [Left]));
        Assert.Equal(new Point(1920 - 336, 1032 - 192), PanelPlacement.Restore(new Point(1920 - 336, 1032 - 192), Panel, [Left]));
    }

    [Fact]
    public void APanelInTheUpperHalf_KeepsItsTopEdge_AsItGrows()
    {
        var placed = new Rectangle(500, 100, 336, 192);

        Point grown = PanelPlacement.Keep(placed, new Size(336, 400), Left);

        Assert.Equal(new Point(500, 100), grown);
    }

    [Fact]
    public void APanelInTheLowerHalf_KeepsItsBottomEdge_AsItGrows_SoItGrowsUp()
    {
        var placed = new Rectangle(500, 700, 336, 192);        // its bottom is at 892

        Point grown = PanelPlacement.Keep(placed, new Size(336, 400), Left);

        Assert.Equal(new Point(500, 892 - 400), grown);
    }

    [Fact]
    public void APanelThatShrinks_KeepsItsNearerEdgeToo()
    {
        Assert.Equal(new Point(500, 100), PanelPlacement.Keep(new Rectangle(500, 100, 336, 400), new Size(336, 192), Left));
        Assert.Equal(new Point(500, 600 + 400 - 192), PanelPlacement.Keep(new Rectangle(500, 600, 336, 400), new Size(336, 192), Left));
    }

    [Fact]
    public void AGrowingPanel_NeverSpillsOutOfItsWorkingArea()
    {
        // Put near the bottom edge and grown a lot, or near the right edge and made wider: pulled back inside.
        Point tall = PanelPlacement.Keep(new Rectangle(500, 900, 336, 132), new Size(336, 400), Left);
        Point wide = PanelPlacement.Keep(new Rectangle(1800, 100, 120, 192), new Size(336, 192), Left);

        Assert.Equal(1032 - 400, tall.Y);
        Assert.Equal(1920 - 336, wide.X);
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>
/// The snapshot tool photographs the real screen, so a person's own window can end up in a shot. It must notice, and
/// retake, rather than keep a picture of somebody's screen. This is the noticing, on drawn bitmaps.
/// </summary>
public class SnapshotStageTests
{
    private static readonly Color Light = Color.FromArgb(196, 214, 236);
    private static readonly Color Dark = Color.FromArgb(22, 28, 40);

    private static Bitmap Backdrop(Color colour, int width = 400, int height = 300)
    {
        var shot = new Bitmap(width, height);
        using Graphics graphics = Graphics.FromImage(shot);
        graphics.Clear(colour);
        return shot;
    }

    private static void Cover(Bitmap shot, Rectangle area, Color colour)
    {
        using Graphics graphics = Graphics.FromImage(shot);
        using var brush = new SolidBrush(colour);
        graphics.FillRectangle(brush, area);
    }

    [Fact]
    public void ABorderThatIsAllBackdrop_IsClean()
    {
        using Bitmap shot = Backdrop(Dark);

        Assert.True(SnapshotRunner.ShowsOnly(shot, Dark));
    }

    [Fact]
    public void TheTailOfTheShadow_IsNotAnotherWindow()
    {
        // Measured on real shots: the light theme's shadow is up to 26 levels off the backdrop at the middle of an edge.
        using Bitmap shot = Backdrop(Light);
        Cover(shot, new Rectangle(150, 280, 100, 20), Color.FromArgb(170, 188, 210));

        Assert.True(SnapshotRunner.ShowsOnly(shot, Light));
    }

    [Theory]
    [InlineData(380, 100, 20, 100)]     // the middle of the right edge: the corners stay clean, which is how it was missed
    [InlineData(0, 100, 20, 100)]       // the left
    [InlineData(150, 0, 100, 20)]       // the top
    [InlineData(150, 280, 100, 20)]     // the bottom
    public void APersonsWindowOverTheMiddleOfAnEdge_IsNoticedEvenWithCleanCorners(int x, int y, int width, int height)
    {
        using Bitmap shot = Backdrop(Dark);
        Cover(shot, new Rectangle(x, y, width, height), Color.FromArgb(240, 240, 240));      // a white page

        Assert.False(SnapshotRunner.ShowsOnly(shot, Dark));
    }

    [Fact]
    public void ADarkPageOverTheLightBackdrop_IsNoticedToo()
    {
        using Bitmap shot = Backdrop(Light);
        Cover(shot, new Rectangle(370, 50, 30, 200), Color.FromArgb(32, 32, 32));

        Assert.False(SnapshotRunner.ShowsOnly(shot, Light));
    }

    [Fact]
    public void ACornerCoveredByAnotherWindow_IsStillNoticed()
    {
        using Bitmap shot = Backdrop(Dark);
        Cover(shot, new Rectangle(0, 0, 30, 30), Color.White);

        Assert.False(SnapshotRunner.ShowsOnly(shot, Dark));
    }

    [Fact]
    public void ATinyShot_DoesNotFailTheCheckItself()
    {
        using Bitmap shot = Backdrop(Dark, width: 5, height: 5);

        Assert.True(SnapshotRunner.ShowsOnly(shot, Dark));
    }
}

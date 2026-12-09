// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace TrayKey.Tray.Tests;

/// <summary>
/// A frame whose look is the one on screen, and whose light has turned too little for any pixel to differ by half a level, is not drawn again.
/// What is on screen after such frames must be what a fresh draw gives, to within one level of colour, whatever the frame length.
/// </summary>
public partial class KeyTileTests
{
    private static int LargestDifference(Bitmap a, Bitmap b)
    {
        Rectangle all = new(0, 0, a.Width, a.Height);
        BitmapData da = a.LockBits(all, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        BitmapData db = b.LockBits(all, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var pa = new byte[da.Stride * da.Height];
            var pb = new byte[db.Stride * db.Height];
            Marshal.Copy(da.Scan0, pa, 0, pa.Length);
            Marshal.Copy(db.Scan0, pb, 0, pb.Length);
            int largest = 0;
            for (int i = 0; i < pa.Length; i++)
            {
                largest = Math.Max(largest, Math.Abs(pa[i] - pb[i]));
            }

            return largest;
        }
        finally
        {
            a.UnlockBits(da);
            b.UnlockBits(db);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(8)]
    [InlineData(13)]
    public void SkippedFrames_DifferFromAFreshDrawByAtMostOneLevel(int framesBetween)
    {
        using var rig = new Rig(size: 144);
        rig.Tile.Set("Am", Orange, KeyNotationStyle.Musical, faded: false, "Key code Am");
        rig.Tile.Motion = TileMotion.Playing;
        rig.Run(TimeSpan.FromSeconds(2));       // eased into motion, and the glow of the key settling is over
        long drawnBefore = rig.Tile.DrawnFrames;
        int worst = 0;
        for (int round = 0; round < 40; round++)
        {
            rig.Run(TimeSpan.FromMilliseconds(8.333 * framesBetween), framesBetween);
            using Bitmap skipped = Picture(rig.Tile);
            rig.Tile.RedrawForTest();
            using Bitmap fresh = Picture(rig.Tile);
            worst = Math.Max(worst, LargestDifference(skipped, fresh));
        }

        Assert.True(worst <= 1, $"a skipped frame differs from a fresh one by {worst} levels");
        if (framesBetween == 1)
        {
            // at a 120 Hz frame the light turns a fraction of what shows: most frames draw nothing
            Assert.True(rig.Tile.DrawnFrames - drawnBefore < 20, $"{rig.Tile.DrawnFrames - drawnBefore} of 40 frames were drawn");
        }
    }

    [Fact]
    public void AFrameThatChangesAnythingButTheAngle_IsDrawn()
    {
        using var rig = new Rig(size: 144);
        rig.Tile.Set("Am", Orange, KeyNotationStyle.Musical, faded: false, "Key code Am");
        rig.Tile.Motion = TileMotion.Playing;
        rig.Run(TimeSpan.FromSeconds(2));
        long drawn = rig.Tile.DrawnFrames;

        rig.Tile.Set("Em", Blue, KeyNotationStyle.Musical, faded: false, "Key code Em");       // a cross-fade to another key
        rig.Run(TimeSpan.FromMilliseconds(400), 48);

        Assert.True(rig.Tile.DrawnFrames - drawn >= 40, $"only {rig.Tile.DrawnFrames - drawn} of 48 frames of a cross-fade were drawn");
        using Bitmap onScreen = Picture(rig.Tile);
        rig.Tile.RedrawForTest();
        using Bitmap fresh = Picture(rig.Tile);
        Assert.True(LargestDifference(onScreen, fresh) <= 1);
    }

    [Fact]
    public void TheInkBox_HoldsEveryPixelThatIsNotTransparent_AndNothingElseIsNeeded()
    {
        using var picture = new Bitmap(40, 30, PixelFormat.Format32bppPArgb);
        Assert.Equal(Rectangle.Empty, KeyTile.InkBox(picture));

        picture.SetPixel(7, 5, Color.FromArgb(1, 0, 0, 0));
        picture.SetPixel(30, 22, Color.FromArgb(255, 10, 20, 30));
        picture.SetPixel(12, 9, Color.FromArgb(128, 200, 100, 50));

        Assert.Equal(Rectangle.FromLTRB(7, 5, 31, 23), KeyTile.InkBox(picture));

        using var onto = new Bitmap(40, 30, PixelFormat.Format32bppPArgb);
        using var viaBox = new Bitmap(40, 30, PixelFormat.Format32bppPArgb);
        using (Graphics a = Graphics.FromImage(onto))
        using (Graphics b = Graphics.FromImage(viaBox))
        {
            a.Clear(Color.Teal);
            b.Clear(Color.Teal);
            a.DrawImage(picture, new Rectangle(0, 0, 40, 30), new Rectangle(0, 0, 40, 30), GraphicsUnit.Pixel);
            Rectangle box = KeyTile.InkBox(picture);
            b.DrawImage(picture, box, box, GraphicsUnit.Pixel);
        }

        Assert.Equal(0, LargestDifference(onto, viaBox));
    }
}

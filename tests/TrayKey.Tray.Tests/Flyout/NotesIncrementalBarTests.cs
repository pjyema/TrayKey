// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace TrayKey.Tray.Tests;

/// <summary>
/// A bar that moves redraws only the rows between its old top and its new one. What the frames leave on screen must be what drawing every bar
/// again from nothing gives, pixel for pixel, at any size, through any run of heights.
/// </summary>
[Collection(WindowsCollection.Name)]
public class NotesIncrementalBarTests
{
    private static PitchProfile Profile(Random random, double floor)
    {
        double[] energies = [.. Enumerable.Range(0, PitchProfile.Count).Select(_ => floor + ((1 - floor) * random.NextDouble()))];
        return PitchProfile.TryCreate(energies, out PitchProfile? profile) ? profile! : throw new InvalidOperationException("Not a profile.");
    }

    private static Bitmap Picture(NotesView notes)
    {
        var picture = new Bitmap(notes.Width, notes.Height, PixelFormat.Format32bppArgb);
        notes.DrawToBitmap(picture, new Rectangle(0, 0, notes.Width, notes.Height));
        return picture;
    }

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
    [InlineData(592, 120, 0.05)]
    [InlineData(296, 60, 0.05)]
    [InlineData(592, 120, 0.0)]      // down to nothing and back up, through the stubs that are shorter than the bar's rounded ends
    public void IncrementalBars_AreAFullRedraw_ToThePixel(int width, int height, double floor)
    {
        var random = new Random(11);
        using var host = new Form();
        var time = new SteppedTime();
        using var clock = new FrameClock(host, time);
        using var notes = new NotesView(clock) { Size = new Size(width, height), Animate = true };
        clock.Register(notes);
        notes.Set(NotesModel.Bars(Profile(random, floor), KeyNotation.Parse("A minor")), CamelotBadge.ColourOf(KeyNotation.Parse("A minor")),
            false, "bars");

        int checkedFrames = 0;
        for (int frame = 0; frame < 400; frame++)
        {
            time.Advance(TimeSpan.FromMilliseconds(8.333));
            if (frame % 7 == 0)
            {
                notes.SetLive(Profile(random, floor));
            }

            notes.Step(clock.Now);
            if (frame % 5 == 0)
            {
                using Bitmap onScreen = Picture(notes);
                notes.RedrawForTest();
                using Bitmap fresh = Picture(notes);
                Assert.True(LargestDifference(onScreen, fresh) == 0, $"frame {frame}: a bar drawn in bands differs from a fresh draw");
                checkedFrames++;
            }
        }

        Assert.True(checkedFrames > 50);
        Assert.True(notes.BarsDrawn > 500, "the bars should have moved");
    }
}

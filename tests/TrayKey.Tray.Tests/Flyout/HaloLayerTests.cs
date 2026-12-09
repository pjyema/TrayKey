// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace TrayKey.Tray.Tests;

/// <summary>
/// The tile's glow is a picture in its own memory DC, laid over the tile with one <c>AlphaBlend</c>. It must look as the white mask drawn through a
/// colour matrix did (the reference below is that code), to within one level of colour, whatever the glow's strength, the tile's opacity, the key's
/// colour and the tile's size; and it must give back what it takes from GDI.
/// </summary>
[Collection(WindowsCollection.Name)]
public partial class HaloLayerTests
{
    private static readonly Color[] Wheel = [.. Enumerable.Range(0, MusicalKey.Count).Select(i => CamelotBadge.ColourOf(MusicalKey.FromIndex(i)))];

    /// <summary>The glow as it was drawn: the white mask through a colour matrix that zeroes its colour, adds the glow's, and scales its
    /// alpha.</summary>
    private static int[] Reference(Bitmap mask, Color fill, Color glowColour, int glow, int alpha)
    {
        int size = mask.Width;
        using var picture = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(picture))
        {
            g.Clear(fill);
            var matrix = new ColorMatrix { Matrix00 = 0, Matrix11 = 0, Matrix22 = 0, Matrix33 = glow * alpha / 255f / 255f };
            matrix.Matrix40 = glowColour.R / 255f;
            matrix.Matrix41 = glowColour.G / 255f;
            matrix.Matrix42 = glowColour.B / 255f;
            using var attributes = new ImageAttributes();
            attributes.SetColorMatrix(matrix);
            g.DrawImage(mask, new Rectangle(0, 0, size, size), 0, 0, size, size, GraphicsUnit.Pixel, attributes);
        }

        BitmapData data = picture.LockBits(new Rectangle(0, 0, size, size), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            var pixels = new int[size * size];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            return pixels;
        }
        finally
        {
            picture.UnlockBits(data);
        }
    }

    /// <summary>The glow as the tile draws it: on a memory DC with a DIB, as <c>BufferedSurface</c> has, filled with the key's colour
    /// first.</summary>
    private static int[] Candidate(HaloLayer halo, int size, Color fill, Color glowColour, int glow, int alpha)
    {
        IntPtr screen = User32.GetDC(IntPtr.Zero);
        IntPtr dc = Gdi32.CreateCompatibleDC(screen);
        _ = User32.ReleaseDC(IntPtr.Zero, screen);
        var info = new Gdi32.BitmapInfoHeader { Size = 40, Width = size, Height = -size, Planes = 1, BitCount = 32 };
        IntPtr dib = Gdi32.CreateDIBSection(dc, in info, 0, out IntPtr bits, IntPtr.Zero, 0);
        _ = Gdi32.SelectObject(dc, dib);
        try
        {
            using (Graphics g = Graphics.FromHdc(dc))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.Clear(fill);
                g.Flush(FlushIntention.Sync);
            }

            halo.Draw(dc, glowColour, (int)Math.Round(glow * alpha / 255.0));
            _ = Gdi32.GdiFlush();
            var pixels = new int[size * size];
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            return pixels;
        }
        finally
        {
            _ = Gdi32.DeleteDC(dc);
            _ = Gdi32.DeleteObject(dib);
        }
    }

    private static int LargestDifference(int[] a, int[] b)
    {
        int largest = 0;
        for (int i = 0; i < a.Length; i++)
        {
            for (int shift = 0; shift <= 16; shift += 8)
            {
                largest = Math.Max(largest, Math.Abs(((a[i] >> shift) & 0xFF) - ((b[i] >> shift) & 0xFF)));
            }
        }

        return largest;
    }

    [Theory]
    [InlineData(72)]
    [InlineData(144)]
    public void TheHaloRecipe_MatchesTheColourMatrix_ToOneLevel(int size)
    {
        using Bitmap mask = HaloLayer.MakeMask(size);
        using var halo = new HaloLayer(size);
        int worst = 0;
        foreach (Color fill in Wheel)
        {
            Color glowColour = TileLight.Stops(fill, 0, 1).Tint;
            foreach (int alpha in new[] { 140, 255 })
            {
                foreach (int glow in new[] { 10, 65, 130, 170 })
                {
                    worst = Math.Max(worst, LargestDifference(Reference(mask, fill, glowColour, glow, alpha), Candidate(halo, size, fill,
                        glowColour, glow, alpha)));
                }
            }
        }

        Assert.True(worst <= 1, $"the largest difference from the colour matrix is {worst} levels");
    }

    [Fact]
    public void TheGlowIsReallyThere_AndNothingIsDrawnWithNoStrength()
    {
        const int Size = 144;
        using var halo = new HaloLayer(Size);
        Color fill = Wheel[0];
        Color glowColour = TileLight.Stops(fill, 0, 1).Tint;
        int plain = fill.ToArgb() & 0xFFFFFF;

        int[] none = Candidate(halo, Size, fill, glowColour, 0, 255);
        int[] strong = Candidate(halo, Size, fill, glowColour, 170, 255);

        Assert.Equal(plain, none[(Size / 4 * Size) + (Size / 2)] & 0xFFFFFF);
        Assert.NotEqual(plain, strong[(Size / 4 * Size) + (Size / 2)] & 0xFFFFFF);        // the light is strongest a little in from the edge
        Assert.Equal(plain, strong[0] & 0xFFFFFF);        // the corner lies outside the rounded tile: no light
    }

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint GetGuiResources(IntPtr process, uint flags);

    private static int GdiObjects()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        using Process self = Process.GetCurrentProcess();
        return (int)GetGuiResources(self.Handle, 0);
    }

    [Fact]
    public void MakingAndDisposingHalos_AThousandTimes_LeavesNoGdiObjectBehind()
    {
        Color fill = Wheel[3];
        Color glowColour = TileLight.Stops(fill, 0, 1).Tint;
        using (var warmUp = new HaloLayer(72))
        {
            _ = Candidate(warmUp, 72, fill, glowColour, 100, 255);
        }

        int before = GdiObjects();
        for (int i = 0; i < 1000; i++)
        {
            using var halo = new HaloLayer(72);
            _ = Candidate(halo, 72, fill, Color.FromArgb(glowColour.R, glowColour.G, (glowColour.B + i) % 256), 100, 255);
        }

        Assert.True(GdiObjects() <= before + 5, "a halo leaked its device context or its bitmap");
    }
}

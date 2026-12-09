// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace TrayKey.Tray.Tests;

/// <summary>
/// The back-buffered control the panel's motion is drawn on. It owns a memory DC and a DIB, which the process never gets back
/// unless the control frees them: the panel lives for days, and a resize is a rebuild, so a leak here would be fatal.
/// </summary>
[Collection(WindowsCollection.Name)]
public partial class BufferedSurfaceTests
{
    private sealed class Surface : BufferedSurface
    {
        public int Redraws { get; private set; }

        public bool Make() => EnsureBuffer();

        public void Draw(Rectangle area, Color colour)
        {
            using var brush = new SolidBrush(colour);
            Canvas.FillRectangle(brush, area);
        }

        protected override void Redraw()
        {
            Redraws++;
            Canvas.Clear(Color.Red);
        }
    }

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint GetGuiResources(IntPtr process, uint flags);

    /// <summary>
    /// The process's GDI objects (GR_GDIOBJECTS): what a leaked DC or bitmap adds to. Read after a full collection, so that objects an earlier
    /// test left to the finalizer are gone before the count and do not vanish in the middle of it (a count that fell by 6 failed a release build).
    /// </summary>
    private static int GdiObjects()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        using Process self = Process.GetCurrentProcess();
        return (int)GetGuiResources(self.Handle, 0);
    }

    /// <summary>A leak only adds objects, so only growth fails: the count is checked against what it was, with a little room.</summary>
    private static void AssertNoneLeaked(int before)
    {
        int after = GdiObjects();
        Assert.True(after <= before + 5, $"GDI objects went from {before} to {after}");
    }

    [Fact]
    public void MakingAndDisposingASurface_AThousandTimes_LeavesNoGdiObjectBehind()
    {
        using (var warmUp = new Surface { Size = new Size(200, 100) })
        {
            Assert.True(warmUp.Make());         // whatever GDI+ makes once for the process is made before the count
        }

        int before = GdiObjects();

        for (int i = 0; i < 1000; i++)
        {
            using var surface = new Surface { Size = new Size(200, 100) };
            Assert.True(surface.Make());
        }

        AssertNoneLeaked(before);
    }

    /// <summary>Makes surfaces and drops them without disposing: a method of its own, so no local keeps one alive into the collection.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AbandonSurfaces(int count)
    {
        for (int i = 0; i < count; i++)
        {
            var surface = new Surface { Size = new Size(200, 100) };
            Assert.True(surface.Make());
        }
    }

    [Fact]
    public void ASurfaceNobodyDisposes_GivesItsHandlesBack_WhenItIsFinalized()
    {
        AbandonSurfaces(1);      // whatever GDI+ makes once for the process is made before the count
        int before = GdiObjects();

        AbandonSurfaces(200);

        AssertNoneLeaked(before);      // the count collects and finalizes first: a surface that only frees its handles in Dispose(true) leaves 400
    }

    [Fact]
    public void ResizingASurface_AThousandTimes_FreesEachBufferItReplaces()
    {
        using var surface = new Surface { Size = new Size(200, 100) };
        Assert.True(surface.Make());
        int before = GdiObjects();

        for (int i = 0; i < 1000; i++)
        {
            surface.Size = new Size(200 + (i % 7), 100 + (i % 5));
            Assert.True(surface.Make());
        }

        AssertNoneLeaked(before);
    }

    [Fact]
    public void ANewSize_MeansANewBuffer_DrawnInFullAgain()
    {
        using var surface = new Surface { Size = new Size(200, 100) };
        Assert.True(surface.Make());
        Assert.Equal(1, surface.Redraws);

        Assert.True(surface.Make());
        Assert.Equal(1, surface.Redraws);          // the buffer it has is the buffer it keeps

        surface.Size = new Size(210, 100);
        Assert.False(surface.HasBuffer);
        Assert.True(surface.Make());
        Assert.Equal(2, surface.Redraws);
    }

    [Fact]
    public void AControlWithNoSize_HasNothingToDrawInto()
    {
        using var surface = new Surface { Size = Size.Empty };

        Assert.False(surface.Make());
        Assert.False(surface.HasBuffer);
    }

    [Fact]
    public void WithTimings_APaintIsTimed_UnderItsTypesNameAndPaint()
    {
        using var window = OffScreen.Shown(new Form { ClientSize = new Size(120, 80) });
        using var surface = new Surface { Size = new Size(60, 40) };
        var timings = new FrameTimings();
        surface.Timings = timings;
        window.Controls.Add(surface);

        surface.Invalidate();
        surface.Update();        // sends WM_PAINT now

        FrameTimings.Slot slot = Assert.Single(timings.Summary());
        Assert.Equal("Surface.Paint", slot.What);
        Assert.True(slot.Count >= 1);
    }

    [Fact]
    public void WithoutTimings_APaintRecordsNothing()
    {
        using var window = OffScreen.Shown(new Form { ClientSize = new Size(120, 80) });
        using var surface = new Surface { Size = new Size(60, 40) };
        var timings = new FrameTimings();
        surface.Timings = timings;
        surface.Timings = null;
        window.Controls.Add(surface);

        surface.Invalidate();
        surface.Update();

        Assert.Empty(timings.Summary());
    }

    [Fact]
    public void WhatIsDrawnIntoTheCanvas_IsWhatIsPrinted()
    {
        using var surface = new Surface { Size = new Size(60, 40) };
        Assert.True(surface.Make());
        surface.Draw(new Rectangle(10, 10, 20, 20), Color.Blue);

        // A print asks for the client area on a DC of its own: the path a screenshot or Narrator's magnifier takes.
        using var picture = new Bitmap(60, 40);
        surface.DrawToBitmap(picture, new Rectangle(0, 0, 60, 40));

        Assert.Equal(Color.FromArgb(255, 0, 0, 255), picture.GetPixel(15, 15));       // what the frame drew
        Assert.Equal(Color.FromArgb(255, 255, 0, 0), picture.GetPixel(2, 2));         // and what the full redraw left
        Assert.Equal(Color.FromArgb(255, 255, 0, 0), picture.GetPixel(58, 38));
    }
}

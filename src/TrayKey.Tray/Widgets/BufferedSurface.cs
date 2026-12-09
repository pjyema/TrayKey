// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using TrayKey.Tray.Platform;
using TrayKey.Tray.Tools;

namespace TrayKey.Tray.Widgets;

/// <summary>A control that keeps its own back buffer: a 32-bit DIB in a memory DC, with one GDI+ <see cref="Graphics"/> on it for the buffer's
/// life. A frame draws what moved into <see cref="Canvas"/> off the paint path and invalidates that rectangle; <c>WM_PAINT</c> is then a
/// single <c>BitBlt</c>.</summary>
/// <remarks>
/// This is the recipe that took a moving tile and bars from 20-30 % of a core to about 5 %: WinForms' double buffering and its paint round
/// trip cost two to three times what the drawing does, so the drawing is kept and only copied. The control is opaque and paints its whole
/// client area itself. A subclass draws everything in <see cref="Redraw"/> (called whenever a buffer is made: the first paint, a new size
/// or DPI) and afterwards only what changed; it must call <see cref="EnsureBuffer"/> before drawing a frame outside a paint and never keep
/// the <see cref="Canvas"/> across a resize. It owns GDI handles (the memory DC and the DIB), freed in <see cref="Dispose(bool)"/> (also
/// when finalized undisposed) and whenever the buffer is rebuilt: a leak here would be a leak per resize for days.
/// </remarks>
internal abstract class BufferedSurface : Control
{
    private const int WmEraseBackground = 0x0014;
    private const int WmPaint = 0x000F;
    private const int WmPrintClient = 0x0318;
    private const uint SourceCopy = 0x00CC0020;      // SRCCOPY

    private IntPtr memoryDc;
    private IntPtr dib;
    private Graphics? canvas;
    private string? paintName;

    protected BufferedSurface() =>
        SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);

    /// <summary>What the frame is drawn into: the back buffer's <see cref="Graphics"/>, as large as the control; valid only after
    /// <see cref="EnsureBuffer"/> said yes.</summary>
    protected Graphics Canvas => canvas ?? throw new InvalidOperationException("The buffer has not been made: call EnsureBuffer first.");

    internal bool HasBuffer => canvas is not null;

    /// <summary>Where each paint writes what it cost, under the type's name and ".Paint", for the motion tool; null in the app.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal FrameTimings? Timings { get; set; }

    /// <summary>Draws the whole control into <see cref="Canvas"/>: called when a buffer is made, and by <see cref="RedrawAll"/>.</summary>
    protected abstract void Redraw();

    /// <summary>Makes the back buffer if there is none (drawing it in full through <see cref="Redraw"/>); false when the control has no
    /// size to draw into, or Windows would not make a bitmap for it.</summary>
    protected bool EnsureBuffer()
    {
        if (canvas is not null)
        {
            return true;
        }

        if (Width <= 0 || Height <= 0 || IsDisposed)
        {
            return false;
        }

        IntPtr screen = User32.GetDC(IntPtr.Zero);
        memoryDc = Gdi32.CreateCompatibleDC(screen);
        _ = User32.ReleaseDC(IntPtr.Zero, screen);
        // A negative height is a top-down bitmap.
        var info = new Gdi32.BitmapInfoHeader { Size = 40, Width = Width, Height = -Height, Planes = 1, BitCount = 32 };
        dib = memoryDc == IntPtr.Zero ? IntPtr.Zero : Gdi32.CreateDIBSection(memoryDc, in info, 0, out _, IntPtr.Zero, 0);
        if (dib == IntPtr.Zero)
        {
            FreeHandles();       // GDI is out of objects: no buffer this time, and the next paint tries again
            return false;
        }

        _ = Gdi32.SelectObject(memoryDc, dib);
        canvas = Graphics.FromHdc(memoryDc);
        canvas.SmoothingMode = SmoothingMode.AntiAlias;

        // Everything a surface copies from a cached bitmap is copied one pixel to one pixel. Without these two, GDI+ blends the copy's
        // first row and column with what lies outside the source, and a dark line runs along the top and left edge.
        canvas.InterpolationMode = InterpolationMode.NearestNeighbor;
        canvas.PixelOffsetMode = PixelOffsetMode.Half;
        Redraw();
        return true;
    }

    /// <summary>The memory DC, for something GDI draws (an <c>AlphaBlend</c>) between two things GDI+ draws: what GDI+ has drawn is flushed first.
    /// Give it back with <see cref="EndGdi"/> before GDI+ draws again.</summary>
    protected IntPtr BeginGdi()
    {
        Canvas.Flush(FlushIntention.Sync);
        return memoryDc;
    }

    /// <summary>GDI has drawn what it was going to: finishes its batched calls, so that GDI+ draws on top of them.</summary>
    protected static void EndGdi() => Gdi32.GdiFlush();

    protected void RedrawAll()
    {
        if (canvas is null)
        {
            Invalidate();       // the buffer is made, and drawn in full, by the next paint
            return;
        }

        Redraw();
        Invalidate();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        ReleaseBuffer();
        Invalidate();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        ReleaseBuffer();
        Invalidate();
    }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case WmEraseBackground:
                m.Result = 1;       // the paint covers every pixel: an erase would only flicker
                return;

            case WmPaint when EnsureBuffer():
                BlitInvalidRegion();
                return;

            case WmPrintClient when EnsureBuffer():
                // DrawToBitmap and printing ask for the client area on a DC of their own.
                canvas!.Flush(FlushIntention.Sync);
                _ = Gdi32.BitBlt(m.WParam, 0, 0, Width, Height, memoryDc, 0, 0, SourceCopy);
                return;
        }

        base.WndProc(ref m);
    }

    private void BlitInvalidRegion()
    {
        long start = Timings is null ? 0 : Stopwatch.GetTimestamp();
        canvas!.Flush(FlushIntention.Sync);       // GDI+ may still be holding what the frame drew
        IntPtr hdc = User32.BeginPaint(Handle, out User32.PaintStruct paint);
        if (hdc != IntPtr.Zero)
        {
            _ = Gdi32.BitBlt(
                hdc, paint.Left, paint.Top, paint.Right - paint.Left, paint.Bottom - paint.Top, memoryDc, paint.Left, paint.Top, SourceCopy);
        }

        _ = User32.EndPaint(Handle, in paint);
        if (Timings is { } sink && start != 0)
        {
            paintName ??= $"{GetType().Name}.Paint";
            sink.Add(paintName, start);
        }
    }

    private void ReleaseBuffer()
    {
        canvas?.Dispose();
        canvas = null;
        FreeHandles();
    }

    /// <summary>Gives the memory DC and the DIB back to GDI. Safe to call twice, and from a finalizer.</summary>
    private void FreeHandles()
    {
        if (memoryDc != IntPtr.Zero)
        {
            _ = Gdi32.DeleteDC(memoryDc);       // before the DIB: an object selected into a DC cannot be deleted
            memoryDc = IntPtr.Zero;
        }

        if (dib != IntPtr.Zero)
        {
            _ = Gdi32.DeleteObject(dib);
            dib = IntPtr.Zero;
        }
    }

    // Component already finalizes through Dispose(false); it is declared here because this type owns raw GDI handles (and CA2216 asks for it).
    ~BufferedSurface() => Dispose(false);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            canvas?.Dispose();
            canvas = null;
        }

        // The raw handles go either way: a surface nobody disposed is finalized (Control's finalizer calls this with false), and
        // GDI does not collect a DC or a DIB for the process.
        FreeHandles();
        base.Dispose(disposing);
    }
}

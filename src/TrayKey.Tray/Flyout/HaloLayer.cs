// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using TrayKey.Tray.Animation;
using TrayKey.Tray.Platform;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Flyout;

/// <summary>
/// The key tile's glow as a picture in a memory DC of its own: a soft round light, brightest at the tile's centre and gone before its corners,
/// clipped to the tile's outline, already in the glow's colour and premultiplied by its own alpha, so that a frame lays it over the tile with one
/// <c>AlphaBlend</c> and a constant alpha. The glow used to be a white mask drawn through a colour matrix, which keeps GDI+ on its per-pixel
/// float path; this is a blend GDI does in integers. The picture is made when the tile's size changes and again when the glow's colour does
/// (a key's change of colour), never on a frame that only changes how strong the glow is.
/// </summary>
internal sealed class HaloLayer : IDisposable
{
    private readonly int size;
    private readonly byte[] mask;
    private readonly int[] pixels;
    private IntPtr dc;
    private IntPtr dib;
    private IntPtr bits;
    private int colourArgb;
    private bool made;

    public HaloLayer(int size)
    {
        this.size = size;
        mask = MaskAlpha(size);
        pixels = new int[size * size];
    }

    /// <summary>The mask as it was drawn before: a white soft light clipped to the tile, its alpha the light, <paramref name="size"/> pixels on a
    /// side. The reference the picture is held to.</summary>
    internal static Bitmap MakeMask(int size)
    {
        var mask = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using GraphicsPath tile = CamelotBadge.TilePath(size);
        using var circle = new GraphicsPath();
        float centre = (size - 1) / 2f;
        float radius = (float)(TileLight.GlowRadiusShare * size);
        circle.AddEllipse(centre - radius, centre - radius, 2 * radius, 2 * radius);
        using Graphics g = Graphics.FromImage(mask);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Default;
        using var halo = new PathGradientBrush(circle)
        {
            CenterPoint = new PointF(centre, centre),
            CenterColor = Color.White,
            SurroundColors = [Color.Transparent],
        };
        halo.SetSigmaBellShape(0.45f, 1f);
        g.FillPath(halo, tile);
        return mask;
    }

    /// <summary>Lays the glow in <paramref name="colour"/> over the square of the tile's size at the top left of the device context,
    /// <paramref name="strength"/> of 255 strong. The caller has flushed what GDI+ drew there.</summary>
    public void Draw(IntPtr destination, Color colour, int strength)
    {
        if (strength <= 0)
        {
            return;
        }

        if ((!made || colourArgb != colour.ToArgb()) && !Make(colour))
        {
            return;       // GDI would not make the picture: the tile is drawn without its glow, this frame and the next until it can
        }

        var blend = new Msimg32.BlendFunction
        {
            BlendOperation = 0,
            BlendFlags = 0,
            SourceConstantAlpha = (byte)Math.Min(strength, 255),
            AlphaFormat = 1
        };
        _ = Msimg32.AlphaBlend(destination, 0, 0, size, size, dc, 0, 0, size, size, blend);
    }

    private static byte[] MaskAlpha(int size)
    {
        using Bitmap picture = MakeMask(size);
        BitmapData data = picture.LockBits(new Rectangle(0, 0, size, size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var alpha = new byte[size * size];
            var row = new byte[size * 4];
            for (int y = 0; y < size; y++)
            {
                Marshal.Copy(data.Scan0 + (y * data.Stride), row, 0, row.Length);
                for (int x = 0; x < size; x++)
                {
                    alpha[(y * size) + x] = row[(x * 4) + 3];
                }
            }

            return alpha;
        }
        finally
        {
            picture.UnlockBits(data);
        }
    }

    private bool Make(Color colour)
    {
        if (dc == IntPtr.Zero)
        {
            IntPtr screen = User32.GetDC(IntPtr.Zero);
            dc = Gdi32.CreateCompatibleDC(screen);
            _ = User32.ReleaseDC(IntPtr.Zero, screen);
            var info = new Gdi32.BitmapInfoHeader { Size = 40, Width = size, Height = -size, Planes = 1, BitCount = 32 };
            dib = dc == IntPtr.Zero ? IntPtr.Zero : Gdi32.CreateDIBSection(dc, in info, 0, out bits, IntPtr.Zero, 0);
            if (dib == IntPtr.Zero || bits == IntPtr.Zero)
            {
                Release();
                return false;
            }

            _ = Gdi32.SelectObject(dc, dib);
        }

        for (int i = 0; i < mask.Length; i++)
        {
            int alpha = mask[i];
            int red = ((colour.R * alpha) + 127) / 255;
            int green = ((colour.G * alpha) + 127) / 255;
            int blue = ((colour.B * alpha) + 127) / 255;
            pixels[i] = (alpha << 24) | (red << 16) | (green << 8) | blue;
        }

        Marshal.Copy(pixels, 0, bits, pixels.Length);
        colourArgb = colour.ToArgb();
        made = true;
        return true;
    }

    // The layer owns raw GDI handles, which the process does not get back unless they are freed (and CA2216 asks for this).
    ~HaloLayer() => Release();

    public void Dispose()
    {
        Release();
        GC.SuppressFinalize(this);
    }

    private void Release()
    {
        if (dc != IntPtr.Zero)
        {
            _ = Gdi32.DeleteDC(dc);       // before the DIB: an object selected into a DC cannot be deleted
            dc = IntPtr.Zero;
        }

        if (dib != IntPtr.Zero)
        {
            _ = Gdi32.DeleteObject(dib);
            dib = IntPtr.Zero;
        }

        made = false;
    }
}

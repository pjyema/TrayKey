// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace TrayKey.Tray.Tools;

/// <summary>A picture of the screen as one 32-bit colour per pixel (the high byte is ignored), for <see cref="OpeningAnalysis"/>.</summary>
internal sealed class Pixels
{
    public Pixels(int width, int height, int[] data)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(data.Length, width * height);
        Width = width;
        Height = height;
        Data = data;
    }

    public int Width { get; }

    public int Height { get; }

    public int[] Data { get; }

    public static Pixels From(Bitmap picture)
    {
        var data = new int[picture.Width * picture.Height];
        BitmapData bits = picture.LockBits(new Rectangle(Point.Empty, picture.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            Marshal.Copy(bits.Scan0, data, 0, data.Length);
        }
        finally
        {
            picture.UnlockBits(bits);
        }

        return new Pixels(picture.Width, picture.Height, data);
    }
}

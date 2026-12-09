// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace TrayKey.Tray.Tests;

/// <summary>The mouse messages a test sends a control.</summary>
internal enum MouseMessage
{
    Move = 0x0200,
    LeftDown = 0x0201,
    LeftUp = 0x0202,
}

/// <summary>What a control paints, as pixels, and the messages a keyboard sends it: the helpers the widget tests share.</summary>
internal static partial class WidgetPictures
{
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    /// <summary>The control as it paints itself now, at its own size.</summary>
    public static Bitmap Of(Control control)
    {
        var picture = new Bitmap(control.Width, control.Height, PixelFormat.Format32bppArgb);
        control.DrawToBitmap(picture, new Rectangle(0, 0, control.Width, control.Height));
        return picture;
    }

    /// <summary>Presses and lets go of a key on a control that has a window, the way the keyboard does: the control sees a key down and a
    /// key up.</summary>
    public static void Tap(Control control, Keys key)
    {
        _ = SendMessage(control.Handle, WmKeyDown, (IntPtr)(int)key, IntPtr.Zero);
        _ = SendMessage(control.Handle, WmKeyUp, (IntPtr)(int)key, IntPtr.Zero);
    }

    /// <summary>Sends the control a mouse message at a point of its own client area, as the system does: down, move (with the button held)
    /// and up.</summary>
    public static void Mouse(Control control, MouseMessage message, Point at)
    {
        IntPtr lParam = (IntPtr)((at.Y << 16) | (at.X & 0xFFFF));
        _ = SendMessage(control.Handle, (int)message, message == MouseMessage.Move ? (IntPtr)1 : IntPtr.Zero, lParam);
    }

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint GetGuiResources(IntPtr process, uint flags);

    /// <summary>The process's GDI objects (GR_GDIOBJECTS), read after a full collection so that objects an earlier test left to the finalizer are
    /// gone before the count and do not vanish in the middle of it.</summary>
    public static int GdiObjects()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        using System.Diagnostics.Process self = System.Diagnostics.Process.GetCurrentProcess();
        return (int)GetGuiResources(self.Handle, 0);
    }

    /// <summary>A leak only adds objects, so only growth fails: the count is checked against what it was, with a little room.</summary>
    public static void AssertNoneLeaked(int before)
    {
        int after = GdiObjects();
        Assert.True(after <= before + 5, $"GDI objects went from {before} to {after}");
    }

    /// <summary>Whether two pictures are the same pixel for pixel.</summary>
    public static bool Same(Bitmap a, Bitmap b)
    {
        if (a.Size != b.Size)
        {
            return false;
        }

        for (int y = 0; y < a.Height; y++)
        {
            for (int x = 0; x < a.Width; x++)
            {
                if (a.GetPixel(x, y) != b.GetPixel(x, y))
                {
                    return false;
                }
            }
        }

        return true;
    }
}

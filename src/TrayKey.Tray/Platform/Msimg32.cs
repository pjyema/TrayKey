// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.InteropServices;

namespace TrayKey.Tray.Platform;

/// <summary>The msimg32 function the tray calls, declared once.</summary>
internal static partial class Msimg32
{
    /// <summary>Blends a rectangle of one device context onto another: the source's own alpha (premultiplied) and a constant alpha for all
    /// of it.</summary>
    [LibraryImport("msimg32.dll", EntryPoint = "AlphaBlend")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool AlphaBlend(
        IntPtr destination, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, int sourceWidth, int sourceHeight,
        BlendFunction blend);

    /// <summary>BLENDFUNCTION: <c>AC_SRC_OVER</c> (0), no flags, a constant alpha, and <c>AC_SRC_ALPHA</c> (1) to use the source's alpha
    /// too.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct BlendFunction
    {
        public byte BlendOperation;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }
}

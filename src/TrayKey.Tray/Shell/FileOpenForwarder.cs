// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.InteropServices;
using TrayKey.Tray.Platform;

namespace TrayKey.Tray.Shell;

/// <summary>Tells a running copy of the app which song to open, for a copy that was started with a path and finds another one already running:
/// it finds the running copy's <see cref="FileOpenWindow"/> by its title, lets that process bring its window to the front (this process
/// is the one the person just started, so Windows will let it say so), and sends the path in <c>WM_COPYDATA</c>. No pipe and no socket.</summary>
internal static class FileOpenForwarder
{
    private const int WmCopyData = 0x004A;
    private const uint AbortIfHung = 0x0002;
    private const uint TimeoutMilliseconds = 5000;

    private static readonly IntPtr MessageOnlyParent = new(-3);   // HWND_MESSAGE

    /// <summary>Whether the running copy took the song. False if no copy has a receiver under <paramref name="caption"/> (an older one, or one
    /// still starting), if it did not answer in five seconds or is hung, or if it refused the path.</summary>
    public static bool TrySend(string caption, string path)
    {
        if (path.Length is 0 or > FileOpenWindow.MaxCharacters)
        {
            return false;
        }

        IntPtr window = User32.FindWindowEx(MessageOnlyParent, IntPtr.Zero, null, caption);
        if (window == IntPtr.Zero || User32.GetWindowThreadProcessId(window, out uint processId) == 0)
        {
            return false;
        }

        _ = User32.AllowSetForegroundWindow(processId);

        IntPtr buffer = Marshal.StringToHGlobalUni(path);
        try
        {
            var data = new User32.CopyData { Data = FileOpenWindow.Signature, Size = (uint)(path.Length * 2), Pointer = buffer };
            IntPtr sent = User32.SendMessageTimeout(window, WmCopyData, IntPtr.Zero, ref data, AbortIfHung, TimeoutMilliseconds, out IntPtr answer);
            return sent != IntPtr.Zero && answer == 1;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }
}

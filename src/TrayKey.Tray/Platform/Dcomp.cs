// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.InteropServices;

namespace TrayKey.Tray.Platform;

/// <summary>The DirectComposition functions the frame clock calls (Windows 11 and later), declared once. Both are looked up with
/// <c>NativeLibrary.TryGetExport</c> before they are called, so a Windows without them never reaches an import that is not there.</summary>
internal static partial class Dcomp
{
    /// <summary>Waits for the compositor's next frame, or for one of <paramref name="handles"/> to be signalled, or for the time to pass.
    /// <paramref name="count"/> is the number of handles; the result is not an <c>NTSTATUS</c> as its documentation says but a wait result:
    /// <c>WAIT_OBJECT_0 + count</c> (and, in practice, 0) when the clock ticked.</summary>
    [LibraryImport("dcomp.dll")]
    internal static partial uint DCompositionWaitForCompositorClock(uint count, in IntPtr handles, uint milliseconds);

    /// <summary>Asks the compositor to run at its high rate while this process wants frames (a display with a dynamic refresh rate otherwise
    /// stays low while nothing else on screen moves).</summary>
    [LibraryImport("dcomp.dll")]
    internal static partial int DCompositionBoostCompositorClock([MarshalAs(UnmanagedType.Bool)] bool enable);
}

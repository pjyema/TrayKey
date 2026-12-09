// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using TrayKey.Tray.Platform;

namespace TrayKey.Tray.Animation;

/// <summary>The compositor's own clock (<c>DCompositionWaitForCompositorClock</c>, Windows 11): a tick for each frame the display composes, at the
/// display's rate, whatever it is.</summary>
internal sealed class CompositorClockWaiter : IFrameWaiter
{
    private const uint WaitTimeout = 0x102;

    public string Name => "compositor clock";

    public bool CanBoost => true;

    /// <summary>
    /// What a result of the wait means. Its documentation calls the result an NTSTATUS while its sample treats <c>WAIT_OBJECT_0 + count</c> as
    /// the tick; measured on Windows 11 at 120 Hz with one handle, every tick came back as 1 (361 in 3 s, 8.33 ms apart) and a call made with
    /// the handle already signalled came back as 0. Both 0 and <c>count</c> are taken as a tick here, because the caller checks its stop event
    /// itself after every wait, so a 0 that means the event never starts a frame. A timeout is a timeout; anything else (a failure, the
    /// display off, a window covered) means no frames are being composed.
    /// </summary>
    internal static FrameWait Classify(uint result, uint count) => result == count || result == 0
        ? FrameWait.Tick
        : result == WaitTimeout ? FrameWait.Timeout : FrameWait.Backoff;

    public FrameWait Wait(SafeWaitHandle stop, uint milliseconds)
    {
        IntPtr handle = stop.DangerousGetHandle();
        return Classify(Dcomp.DCompositionWaitForCompositorClock(1, in handle, milliseconds), 1);
    }

    public void Boost(bool on) => _ = Dcomp.DCompositionBoostCompositorClock(on);

    /// <summary>Whether this Windows has the compositor's clock: Windows 11 or later, and both functions are found in the system's
    /// <c>dcomp.dll</c>, so neither import is ever called where it is missing.</summary>
    internal static bool IsAvailable()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            return false;
        }

        if (!NativeLibrary.TryLoad(Path.Combine(Environment.SystemDirectory, "dcomp.dll"), out IntPtr library))
        {
            return false;
        }

        return NativeLibrary.TryGetExport(library, "DCompositionWaitForCompositorClock", out _)
            && NativeLibrary.TryGetExport(library, "DCompositionBoostCompositorClock", out _);
    }
}

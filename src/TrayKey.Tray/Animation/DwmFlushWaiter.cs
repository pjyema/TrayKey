// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;
using Microsoft.Win32.SafeHandles;
using TrayKey.Tray.Platform;

namespace TrayKey.Tray.Animation;

/// <summary>The Desktop Window Manager's flush (<c>DwmFlush</c>): returns when it has composed its next frame. The fallback where there is no
/// compositor clock. When DWM is not composing it returns at once, or fails: three returns in under a millisecond in a row, or a failure, wait
/// sixteen milliseconds and count as a tick, so there is no busy loop.</summary>
internal sealed class DwmFlushWaiter : IFrameWaiter
{
    private const long QuickTicks = TimeSpan.TicksPerMillisecond;
    private const uint IdleWaitMilliseconds = 16;
    private int quick;

    public string Name => "DwmFlush";

    public bool CanBoost => false;

    public FrameWait Wait(SafeWaitHandle stop, uint milliseconds)
    {
        long start = Stopwatch.GetTimestamp();
        int result = Dwmapi.DwmFlush();
        quick = Stopwatch.GetElapsedTime(start).Ticks < QuickTicks ? quick + 1 : 0;
        if (result != 0 || quick >= 3)
        {
            _ = Kernel32.WaitForSingleObject(stop.DangerousGetHandle(), IdleWaitMilliseconds);
            quick = 0;
        }

        return FrameWait.Tick;
    }

    public void Boost(bool on)
    {
        // DwmFlush has no way to ask for a rate: the display runs as it runs.
    }
}

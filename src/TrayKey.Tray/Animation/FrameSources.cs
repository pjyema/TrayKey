// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Animation;

/// <summary>The source the panel's clock gets: the best the Windows it runs on has.</summary>
internal static class FrameSources
{
    private static readonly Lazy<bool> HasCompositorClock = new(CompositorClockWaiter.IsAvailable);

    /// <summary>Developer tools only (<c>--motion --frames</c>): which waiter the clock uses.</summary>
    internal enum WaiterChoice
    {
        Best,
        Compositor,
        DwmFlush,
    }

    internal static WaiterChoice Choice { get; set; }

    /// <summary>Developer tools only (<c>--motion --cap 60</c>): the clock behaves as on Windows' energy saver, whatever the machine says.</summary>
    internal static bool CapAtSixty { get; set; }

    internal static IFrameSource Best(Action frame) =>
        new ThreadedFrameSource(Waiter(), frame, CapAtSixty ? () => true : null);

    private static IFrameWaiter Waiter() => Choice switch
    {
        WaiterChoice.Compositor => new CompositorClockWaiter(),
        WaiterChoice.DwmFlush => new DwmFlushWaiter(),
        _ => HasCompositorClock.Value ? new CompositorClockWaiter() : new DwmFlushWaiter(),
    };
}

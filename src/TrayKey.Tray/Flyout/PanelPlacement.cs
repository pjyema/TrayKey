// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Flyout;

/// <summary>Where a flyout goes: against the taskbar's edge, near the place the tray icon was clicked, wherever the taskbar is. All geometry and no
/// Windows calls, so it is tested with plain rectangles. The taskbar's edge is read from the screen itself: a docked taskbar takes its
/// strip out of the work area, so the side the work area lost is the taskbar's (what
/// <c>SHAppBarMessage(ABM_GETTASKBARPOS)</c> would say, per monitor, with no P/Invoke). An auto-hiding taskbar takes nothing, and then the
/// click says where it is: the nearest edge.</summary>
internal static class PanelPlacement
{
    /// <summary>Windows 11's flyouts sit 12 px off the taskbar, in logical (96 DPI) pixels.</summary>
    public const int FlyoutGap = 12;

    public static TaskbarEdge EdgeOf(Rectangle screen, Rectangle workArea, Point click)
    {
        (TaskbarEdge Edge, int Taken)[] lost =
        [
            (TaskbarEdge.Left, workArea.Left - screen.Left),
            (TaskbarEdge.Top, workArea.Top - screen.Top),
            (TaskbarEdge.Right, screen.Right - workArea.Right),
            (TaskbarEdge.Bottom, screen.Bottom - workArea.Bottom),
        ];

        (TaskbarEdge edge, int taken) = lost.MaxBy(side => side.Taken);
        if (taken > 0)
        {
            return edge;
        }

        (TaskbarEdge Edge, int Distance)[] distances =
        [
            (TaskbarEdge.Left, click.X - screen.Left),
            (TaskbarEdge.Top, click.Y - screen.Top),
            (TaskbarEdge.Right, screen.Right - click.X),
            (TaskbarEdge.Bottom, screen.Bottom - click.Y),
        ];

        return distances.MinBy(side => side.Distance).Edge;
    }

    /// <summary>The top-left corner for a panel of <paramref name="size"/>: <paramref name="gap"/> off the taskbar's edge, centred on the
    /// click along that edge, and always inside the work area.</summary>
    public static Point Locate(Rectangle screen, Rectangle workArea, Point click, Size size, int gap)
    {
        int x = ClampInside(click.X - (size.Width / 2), workArea.Left, workArea.Right, size.Width, gap);
        int y = ClampInside(click.Y - (size.Height / 2), workArea.Top, workArea.Bottom, size.Height, gap);

        return EdgeOf(screen, workArea, click) switch
        {
            TaskbarEdge.Bottom => new Point(x, workArea.Bottom - size.Height - gap),
            TaskbarEdge.Top => new Point(x, workArea.Top + gap),
            TaskbarEdge.Left => new Point(workArea.Left + gap, y),
            _ => new Point(workArea.Right - size.Width - gap, y),
        };
    }

    /// <summary>Where the notification area is, for when there is no click to say: the far end of the taskbar's edge (Windows puts the tray at the
    /// right of a horizontal taskbar and at the bottom of a vertical one), so a panel opened by a hotkey appears where the icon is, not
    /// wherever the pointer happens to be.</summary>
    public static Point TrayCorner(Rectangle screen, Rectangle workArea)
    {
        // With no click, an auto-hiding taskbar (which takes nothing from the work area) is taken to be at the bottom,
        // which is where Windows puts it unless told otherwise.
        TaskbarEdge edge = EdgeOf(screen, workArea, new Point(screen.Right - 1, screen.Bottom - 1));
        return edge switch
        {
            TaskbarEdge.Top => new Point(screen.Right - 1, screen.Top),
            TaskbarEdge.Left => new Point(screen.Left, screen.Bottom - 1),
            _ => new Point(screen.Right - 1, screen.Bottom - 1),   // the bottom or the right
        };
    }

    /// <summary>The place a person put a pinned panel at, if it can still go there: only when the panel would lie wholly inside one of the working
    /// areas (a monitor that is gone, or a resolution that has changed, leaves it off screen). Otherwise <c>null</c>: near the tray, as if
    /// it had never been moved.</summary>
    public static Point? Restore(Point saved, Size size, IReadOnlyList<Rectangle> workingAreas)
    {
        var placed = new Rectangle(saved, size);
        return workingAreas.Any(area => area.Contains(placed)) ? saved : null;
    }

    /// <summary>Where a panel a person moved goes when it changes size (a section appears, a track is added): it grows away from the nearer edge of
    /// the screen, keeping its top edge when its centre is in the upper half of the working area and its bottom edge otherwise, and never
    /// spilling out of it. <paramref name="placed"/> is where it was, at its old size.</summary>
    public static Point Keep(Rectangle placed, Size newSize, Rectangle workArea)
    {
        bool upperHalf = placed.Top + (placed.Height / 2) <= workArea.Top + (workArea.Height / 2);
        int y = upperHalf ? placed.Top : placed.Bottom - newSize.Height;
        int x = placed.Left;
        return new Point(
            Math.Clamp(x, workArea.Left, Math.Max(workArea.Left, workArea.Right - newSize.Width)),
            Math.Clamp(y, workArea.Top, Math.Max(workArea.Top, workArea.Bottom - newSize.Height)));
    }

    private static int ClampInside(int start, int low, int high, int length, int gap)
    {
        int first = low + gap;
        int last = Math.Max(first, high - length - gap);
        return Math.Clamp(start, first, last);
    }
}

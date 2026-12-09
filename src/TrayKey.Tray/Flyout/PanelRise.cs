// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Animation;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Flyout;

/// <summary>The panel rising into its place as it opens from the tray, as Windows 11's own flyouts do: it starts a few pixels lower than its place
/// and comes up fast and then gently. It moves the window and nothing in it (no layout), on the panel's frame clock, from the time since it
/// began. Anything else that moves the panel while it rises (a reading that makes it taller, the person dragging it) is answered: a new place
/// is the new target, and a window that is not where this put it was moved by someone else and is left alone.</summary>
internal sealed class PanelRise(Form panel) : IAnimated
{
    /// <summary>How far below its place the panel starts, in logical pixels: the gap Windows 11 leaves between a flyout and the taskbar, so it
    /// never covers the taskbar.</summary>
    internal const int LogicalPixels = PanelPlacement.FlyoutGap;

    /// <summary>The time in which the distance left halves: with 12 logical pixels the panel has arrived, to the pixel, in about a fifth of a
    /// second.</summary>
    internal const double HalfLife = 0.035;

    private Point place;
    private int distance;
    private Point put;
    private int below;
    private TimeSpan? startedAt;

    public bool IsRising { get; private set; }

    /// <summary>How far, in device pixels, a panel rises at <paramref name="dpi"/>.</summary>
    internal static int DistanceAt(int dpi) => LogicalUnits.ToDevice(LogicalPixels, dpi);

    /// <summary>Puts the panel <paramref name="device"/> pixels below <paramref name="finalPlace"/>; the frames bring it up.</summary>
    public void Begin(Point finalPlace, int device)
    {
        place = finalPlace;
        distance = device;
        startedAt = null;
        IsRising = device > 0;
        Put(device);
    }

    /// <summary>The place the panel is to arrive at has changed; it keeps the distance it has left.</summary>
    public void Retarget(Point newPlace)
    {
        place = newPlace;
        Put(IsRising ? below : 0);
    }

    /// <summary>Puts the panel at its place and stops: it was hidden, or has arrived.</summary>
    public void Finish()
    {
        if (IsRising)
        {
            IsRising = false;
            panel.Location = place;
        }
    }

    public bool Step(TimeSpan now)
    {
        if (!IsRising)
        {
            return false;
        }

        if (panel.Location != put)
        {
            IsRising = false;       // someone else moved it: it is theirs
            return false;
        }

        startedAt ??= now;
        double left = distance * Easing.Decelerate((now - startedAt.Value).TotalSeconds, HalfLife);
        if (left < 0.5)
        {
            Finish();
            return false;
        }

        Put((int)Math.Round(left));
        return true;
    }

    private void Put(int pixelsBelow)
    {
        below = pixelsBelow;
        put = new Point(place.X, place.Y + below);
        panel.Location = put;
    }
}

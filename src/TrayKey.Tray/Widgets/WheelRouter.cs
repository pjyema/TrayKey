// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Widgets;

/// <summary>
/// Sends the mouse wheel to what the pointer is over, not to what has the focus: it walks up from the control the message is for to the first
/// <see cref="IWheelScrollable"/> and scrolls that, so the wheel over a closed choice box or a switch scrolls the page and never changes a setting.
/// A choice box with its list dropped down keeps its own wheel. The movement is the notch's delta over 120, times the lines the person has
/// set the wheel to scroll times a line's height (a setting of one page is a page a notch), kept as a fraction, so a precision touchpad's
/// small deltas add up to a line. It is a message filter that exists only while a scrolling window has a handle: the first one made adds
/// it and the last one destroyed takes it away.
/// </summary>
internal sealed class WheelRouter : IMessageFilter
{
    private const int WmMouseWheel = 0x020A;
    private const int NotchDelta = 120;

    private static readonly WheelRouter Instance = new();
    private static int users;

    /// <summary>The lines a notch scrolls, or -1 for a page: the person's setting, unless a test says otherwise.</summary>
    internal static Func<int> LinesPerNotch { get; set; } = () => SystemInformation.MouseWheelScrollLines;

    /// <summary>Whether the filter is installed.</summary>
    internal static bool IsAttached { get; private set; }

    /// <summary>A scrolling window got a handle.</summary>
    internal static void Attach()
    {
        if (users++ == 0)
        {
            Application.AddMessageFilter(Instance);
            IsAttached = true;
        }
    }

    /// <summary>A scrolling window lost its handle.</summary>
    internal static void Detach()
    {
        if (users > 0 && --users == 0)
        {
            Application.RemoveMessageFilter(Instance);
            IsAttached = false;
        }
    }

    public bool PreFilterMessage(ref Message m)
    {
        if (m.Msg != WmMouseWheel)
        {
            return false;
        }

        int delta = (short)(((long)m.WParam >> 16) & 0xFFFF);
        return Route(m.HWnd, delta);
    }

    /// <summary>Scrolls what the wheel is over by <paramref name="delta"/> (120 a notch, negative towards the person) and says whether it did, so the
    /// message is not delivered as well.</summary>
    internal static bool Route(IntPtr window, int delta)
    {
        for (Control? control = Control.FromChildHandle(window); control is not null; control = control.Parent)
        {
            if (control is ComboBox { DroppedDown: true })
            {
                return false;       // its list is scrolling
            }

            if (control is IWheelScrollable { CanScroll: true } scrollable)
            {
                int lines = LinesPerNotch();
                double notches = delta / (double)NotchDelta;
                double pixels = lines < 0 ? notches * scrollable.PageHeight : notches * lines * scrollable.LineHeight;
                scrollable.ScrollBy(-pixels);       // a notch towards the person is a negative delta, and scrolls down
                return true;
            }
        }

        return false;
    }
}

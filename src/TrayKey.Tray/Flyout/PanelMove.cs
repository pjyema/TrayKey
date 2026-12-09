// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Platform;
using TrayKey.Tray.Widgets;

namespace TrayKey.Tray.Flyout;

/// <summary>Moving a pinned panel by pressing anywhere on it that is not a control of its own: Windows' own move loop, as if the panel had a title
/// bar, and noticing where it is let go.</summary>
internal sealed class PanelMove
{
    private const int WmEnterSizeMove = 0x0231;
    private const int WmExitSizeMove = 0x0232;
    private const int WmNcLeftButtonDown = 0x00A1;
    private static readonly IntPtr HitCaption = new(2);

    private readonly Form panel;
    private readonly Func<bool> isPinned;
    private readonly Action<Point> letGo;
    private Point placeBeforeMove;

    public PanelMove(Form panel, Func<bool> isPinned, Action<Point> letGo)
    {
        this.panel = panel;
        this.isPinned = isPinned;
        this.letGo = letGo;
    }

    /// <summary>Whether a press on <paramref name="control"/> may start moving the panel: the background, the labels, the tile and the
    /// notes, but never a button or the list of tracks.</summary>
    internal static bool StartsAMove(Control control) => control is not (ButtonBase or ListBox or ThinScrollBar);

    /// <summary>Lets a press on the panel, and on every control on it that may start a move, do so. Called once the panel's controls are
    /// all made.</summary>
    public void Attach()
    {
        panel.MouseDown += Begin;
        Hook(panel);
    }

    private void Hook(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            if (StartsAMove(child))
            {
                child.MouseDown += Begin;
            }

            Hook(child);
        }
    }

    public void Observe(in Message m)
    {
        if (m.Msg == WmEnterSizeMove)
        {
            placeBeforeMove = panel.Location;
        }
        else if (m.Msg == WmExitSizeMove && isPinned() && panel.Location != placeBeforeMove)
        {
            // Let go somewhere else: that is where it stays until it is unpinned. (A press that did not move it is not a choice.)
            letGo(panel.Location);
        }
    }

    private void Begin(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && isPinned() && panel.IsHandleCreated)
        {
            _ = User32.ReleaseCapture();
            _ = User32.SendMessage(panel.Handle, WmNcLeftButtonDown, HitCaption, IntPtr.Zero);
        }
    }
}

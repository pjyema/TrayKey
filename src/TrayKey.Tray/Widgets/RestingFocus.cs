// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Widgets;

/// <summary>Where keyboard focus rests when a window opens: a control that does nothing, draws nothing and takes no room, first in the tab order.
/// Without it a form hands focus to the first button, or keeps it on the last one the person pressed, and Space then presses that
/// button on its own; leaving <c>ActiveControl</c> empty does not help, since WinForms picks the first button again.</summary>
internal sealed class RestingFocus : Control
{
    public RestingFocus()
    {
        TabStop = true;
        TabIndex = 0;
        Size = new Size(1, 1);
        AccessibleRole = AccessibleRole.Client;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
    }

    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
    }
}

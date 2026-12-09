// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Widgets;

/// <summary>Whether the pointer is over a control and pressing it: the state the panel's own-drawn buttons paint their fill and text from, by
/// composition (the buttons derive from <see cref="Button"/> and
/// <see cref="CheckBox"/>). It lives and dies with its control, so it never unsubscribes.</summary>
internal sealed class PointerState
{
    private readonly Control control;

    public PointerState(Control control)
    {
        this.control = control;
        control.MouseEnter += (_, _) => Change(hovered: true, Pressed);
        control.MouseLeave += (_, _) => Change(hovered: false, pressed: false);
        control.MouseDown += (_, e) => Change(Hovered, e.Button == MouseButtons.Left);
        control.MouseUp += (_, _) => Change(Hovered, pressed: false);
    }

    public bool Hovered { get; private set; }

    public bool Pressed { get; private set; }

    public bool Lit => Hovered || Pressed;

    /// <summary>Shows the control as if the pointer were on it (and pressing it): for tests and the snapshot tool, which cannot move the
    /// real pointer.</summary>
    public void ShowAsPointedAt(bool hovered, bool pressed) => Change(hovered, pressed);

    public void Reset() => Change(hovered: false, pressed: false);

    private void Change(bool hovered, bool pressed)
    {
        Hovered = hovered;
        Pressed = pressed;
        control.Invalidate();
    }
}

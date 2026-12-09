// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Drawing2D;
using TrayKey.Tray.Platform;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Widgets;

/// <summary>A drop-down list in Windows 11's look: the closed box is a softly filled rounded rectangle (radius 4, 32 logical pixels high)
/// with a one pixel border, the chosen text and a chevron, lighter under the pointer; the items are drawn from the palette, the chosen one
/// marked with an accent bar. It is still a <see cref="ComboBox"/> (drop-down list), so the keyboard (Up and Down, Alt+Down, letters), the
/// list Windows draws and what Narrator reads (the name, the value) are the system's own. Only the closed box is painted here, in answer
/// to <c>WM_PAINT</c>, and the mouse wheel over it never changes the choice: it is for scrolling the page it sits on.</summary>
internal sealed class ChoiceBox : ComboBox
{
    internal const int LogicalHeight = 32;
    internal const int LogicalWidth = 200;

    private const int WmEraseBackground = 0x0014;
    private const int WmPaint = 0x000F;
    private const int WmPrintClient = 0x0318;
    private static readonly string ChevronDown = "";       // a glyph of the icon font, not a word (CA1303 would take a const for one)

    private readonly PointerState pointer;
    private readonly Font chevronFont = Typeface.IconOf(9f);
    private ThemePalette palette = WindowsTheme.Of(dark: false);
    private int inForce = -1;

    public ChoiceBox()
    {
        pointer = new PointerState(this);
        DropDownStyle = ComboBoxStyle.DropDownList;
        DrawMode = DrawMode.OwnerDrawFixed;
        FlatStyle = FlatStyle.Flat;
        IntegralHeight = false;
        Cursor = Cursors.Hand;
        Width = LogicalWidth;
        ApplyPalette();
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public ThemePalette Palette
    {
        get => palette;
        set
        {
            palette = value;
            ApplyPalette();
        }
    }

    /// <summary>The height of the closed box at <paramref name="dpi"/>.</summary>
    internal static int HeightAt(int dpi) => LogicalUnits.ToDevice(LogicalHeight, dpi);

    /// <summary>Where the chosen text starts, and how far the chevron is from the right, at <paramref name="dpi"/>: twelve logical pixels.</summary>
    internal static int PaddingAt(int dpi) => LogicalUnits.ToDevice(Spacing.M, dpi);

    private void ApplyPalette()
    {
        BackColor = palette.Fill;       // the list's own background, which Windows asks the control for
        ForeColor = palette.Text;
        Invalidate();
    }

    /// <summary>The combo box's height is its item height and Windows' own frame, and cannot be set: the item height is adjusted until the box is the
    /// 32 logical pixels the design asks for.</summary>
    private void FitHeight()
    {
        int wanted = HeightAt(DeviceDpi);
        for (int attempt = 0; attempt < 3 && Height != wanted; attempt++)
        {
            ItemHeight = Math.Max(1, ItemHeight + (wanted - Height));
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        FitHeight();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        FitHeight();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        if (IsHandleCreated)
        {
            FitHeight();
        }
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        pointer.Reset();
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        base.OnEnabledChanged(e);
    }

    /// <summary>Code or a key on the closed box chooses. While the list is open the event is not a choice: a pointer that is already over the
    /// list as it opens (the person's own) gets this event for the entry it is on, which is why the choice is taken from
    /// <see cref="OnSelectionChangeCommitted"/> there.</summary>
    protected override void OnSelectedIndexChanged(EventArgs e)
    {
        if (!DroppedDown)
        {
            inForce = SelectedIndex;
        }

        base.OnSelectedIndexChanged(e);
    }

    /// <summary>The person clicked an entry of the open list, or pressed Enter on one: that is the choice.</summary>
    protected override void OnSelectionChangeCommitted(EventArgs e)
    {
        inForce = SelectedIndex;
        base.OnSelectionChangeCommitted(e);
    }

    protected override void OnDropDown(EventArgs e)
    {
        base.OnDropDown(e);
        Invalidate();
    }

    protected override void OnDropDownClosed(EventArgs e)
    {
        base.OnDropDownClosed(e);
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (DroppedDown)
        {
            base.OnMouseWheel(e);
        }
        else if (e is HandledMouseEventArgs handled)
        {
            handled.Handled = true;       // not for the choice: the page it is on scrolls
        }
    }

    /// <summary>The entry the open list marks with the accent bar: the choice in force. Not <see cref="ComboBox.SelectedIndex"/>, which Windows
    /// moves to whichever entry the pointer is over, with or without a <c>SelectedIndexChanged</c>, and puts back if the list closes
    /// unchosen.</summary>
    internal int MarkedIndex => inForce;

    /// <summary>Shows the box as if the pointer were on it: for the snapshot tool and tests.</summary>
    internal void ShowAsPointedAt(bool hovered) => pointer.ShowAsPointedAt(hovered, pressed: false);

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case WmEraseBackground:
                m.Result = 1;      // painted whole in WM_PAINT
                return;

            case WmPaint when m.WParam == IntPtr.Zero:
                IntPtr hdc = User32.BeginPaint(Handle, out User32.PaintStruct paint);
                try
                {
                    PaintClosedBox(hdc);
                }
                finally
                {
                    _ = User32.EndPaint(Handle, in paint);
                }

                m.Result = IntPtr.Zero;
                return;

            case WmPaint or WmPrintClient when m.WParam != IntPtr.Zero:
                PaintClosedBox(m.WParam);       // asked to print into a device context: DrawToBitmap, and Narrator's magnifier
                m.Result = IntPtr.Zero;
                return;

            default:
                base.WndProc(ref m);
                return;
        }
    }

    private void PaintClosedBox(IntPtr hdc)
    {
        Rectangle client = ClientRectangle;
        if (client.Width <= 0 || client.Height <= 0)
        {
            return;
        }

        using BufferedGraphics buffered = BufferedGraphicsManager.Current.Allocate(hdc, client);
        Draw(buffered.Graphics, client);
        buffered.Render();
    }

    private Color Ground()
    {
        for (Control? ancestor = Parent; ancestor is not null; ancestor = ancestor.Parent)
        {
            if (ancestor.BackColor.A == 255)
            {
                return ancestor.BackColor;
            }
        }

        return palette.Card;
    }

    private void Draw(Graphics graphics, Rectangle client)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        Color ground = Ground();
        graphics.Clear(ground);

        float scale = DeviceDpi / 96f;
        float stroke = Math.Max(1f, scale);
        bool lit = Enabled && (pointer.Hovered || DroppedDown);
        Color fill = lit ? palette.FillHover : palette.Fill;
        Color border = palette.HighContrast ? palette.Text : palette.Border;
        Color text = lit ? palette.HoverText : palette.Text;
        Color chevron = palette.MutedText;
        if (!Enabled)
        {
            border = ColourMath.Mix(border, ground, 0.5);
            text = ColourMath.Mix(palette.MutedText, ground, 0.45);
            chevron = text;
        }

        var bounds = new RectangleF(stroke / 2, stroke / 2, client.Width - stroke, client.Height - stroke);
        using (GraphicsPath path = Shapes.RoundedRectangle(bounds, LogicalUnits.ToDevice((float)Radius.Control, DeviceDpi)))
        using (var brush = new SolidBrush(fill))
        using (var pen = new Pen(border, stroke))
        {
            graphics.FillPath(brush, path);
            graphics.DrawPath(pen, path);
        }

        int pad = PaddingAt(DeviceDpi);
        Size chevronSize = TextRenderer.MeasureText(
            graphics, ChevronDown, chevronFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        var chevronBox = new Rectangle(client.Width - pad - chevronSize.Width, 0, chevronSize.Width, client.Height);
        TextRenderer.DrawText(graphics, ChevronDown, chevronFont, chevronBox, chevron,
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

        string chosen = SelectedItem is { } item ? GetItemText(item) ?? string.Empty : string.Empty;
        var textBox = new Rectangle(pad, 0, Math.Max(0, chevronBox.Left - pad - pad), client.Height);
        TextRenderer.DrawText(graphics, chosen, Font, textBox, text,
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis
            | TextFormatFlags.SingleLine);

        if (Focused && ShowFocusCues)
        {
            // The accent, inset from the edge, as the buttons' ring is: 3:1 against the surface by construction.
            using GraphicsPath ring = Shapes.RoundedRectangle(RectangleF.Inflate(bounds, -2 * scale, -2 * scale), 3 * scale);
            using var ringPen = new Pen(palette.Accent, Math.Max(2f, 2 * scale));
            graphics.DrawPath(ringPen, ring);
        }
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || (e.State & DrawItemState.ComboBoxEdit) != 0)
        {
            // Windows redraws the closed box's text area itself, straight to the screen and through this owner-draw call, whenever the choice
            // or the entries change (the window opening, a refill after a language change). Nothing is drawn here, so that redraw erased the
            // text and left it blank until the pointer's hover painted the box again: ask for the whole box now, which WM_PAINT draws.
            Invalidate();
            return;
        }

        DrawListItem(e.Graphics, e.Bounds, e.Index, hot: (e.State & DrawItemState.Selected) != 0);
    }

    /// <summary>One entry of the open list: lighter when it is the one the pointer or the keyboard is on, with a short accent bar at the left of the
    /// choice in force (<see cref="MarkedIndex"/>), as Windows 11's own lists mark it.</summary>
    internal void DrawListItem(Graphics graphics, Rectangle bounds, int index, bool hot)
    {
        Color back = hot ? palette.FillHover : palette.Fill;
        Color text = hot ? palette.HoverText : palette.Text;
        using (var brush = new SolidBrush(back))
        {
            graphics.FillRectangle(brush, bounds);
        }

        int pad = PaddingAt(DeviceDpi);
        if (index == inForce)
        {
            int bar = Math.Max(2, LogicalUnits.ToDevice(3, DeviceDpi));
            int barHeight = bounds.Height / 2;
            using var accent = new SolidBrush(palette.Accent);
            graphics.FillRectangle(accent, bounds.Left + (bar / 2), bounds.Top + ((bounds.Height - barHeight) / 2), bar, barHeight);
        }

        var textBox = new Rectangle(bounds.Left + pad, bounds.Top, Math.Max(0, bounds.Width - (2 * pad)), bounds.Height);
        TextRenderer.DrawText(graphics, GetItemText(Items[index]), Font, textBox, text,
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis
            | TextFormatFlags.SingleLine);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            chevronFont.Dispose();
        }

        base.Dispose(disposing);
    }
}

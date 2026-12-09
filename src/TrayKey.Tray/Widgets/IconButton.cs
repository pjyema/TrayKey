// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Widgets;

/// <summary>A button that is one glyph from the icon font, in Windows 11's <i>subtle</i> style: no fill and no border until the pointer is over it.
/// A real <see cref="Button"/>, so Narrator, Tab, Space and
/// Enter work (give it an accessible name: it has no text); it paints from the palette the panel hands it, never from the registry.</summary>
internal sealed class IconButton : Button
{
    internal const int LogicalSize = 32;

    private readonly PointerState pointer;
    private ThemePalette palette = WindowsTheme.Of(dark: false);

    public IconButton(string glyph)
    {
        pointer = new PointerState(this);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        FlatStyle = FlatStyle.Flat;
        AutoSize = true;     // so a layout asks GetPreferredSize instead of taking the size it happens to have
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
        Font = Typeface.IconOf(12f);
        Text = glyph;
    }

    public override Size GetPreferredSize(Size proposedSize) => new(LogicalToDeviceUnits(LogicalSize), LogicalToDeviceUnits(LogicalSize));

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public ThemePalette Palette
    {
        get => palette;
        set
        {
            palette = value;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e) =>
        IconGlyph.Paint(
            e.Graphics, ClientRectangle, DeviceDpi, [new IconLayer(Text, pointer.Lit ? palette.HoverText : palette.Text)],
            Font, palette, pointer.Hovered, pointer.Pressed, Focused && ShowFocusCues);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Font.Dispose();
        }

        base.Dispose(disposing);
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.ComponentModel;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Widgets;

/// <summary>A button in the panel that is one glyph from the icon font and is either on or off: the same subtle look as the gear, and what it draws
/// for each state is its use's (<see cref="PinButton"/>, <see cref="MicrophoneButton"/>). A <see cref="CheckBox"/> drawn as a button, so Space,
/// Narrator's toggle pattern and the checked state are WinForms' own; it has no text, and the accessible name is what Narrator reads.</summary>
internal abstract class ToggleIconButton : CheckBox
{
    private readonly PointerState pointer;
    private ThemePalette palette = WindowsTheme.Of(dark: false);

    protected ToggleIconButton()
    {
        pointer = new PointerState(this);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        Appearance = Appearance.Button;
        AutoCheck = true;
        FlatStyle = FlatStyle.Flat;
        AutoSize = true;     // so a layout asks GetPreferredSize instead of taking the size it happens to have
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
        Font = Typeface.IconOf(12f);
    }

    /// <summary>Sets the accessible name and description in the language the app speaks now (the panel owns the tooltip).</summary>
    public abstract void ApplyText();

    /// <summary>What to draw for a state.</summary>
    protected abstract ToggleLook LookFor(bool on, bool hovered, bool pressed, ThemePalette palette);

    public override Size GetPreferredSize(Size proposedSize) =>
        new(LogicalToDeviceUnits(IconButton.LogicalSize), LogicalToDeviceUnits(IconButton.LogicalSize));

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ThemePalette Palette
    {
        get => palette;
        set
        {
            palette = value;
            Invalidate();
        }
    }

    /// <summary>Shows the button as if the pointer were on it, for tests and the snapshot tool, which cannot move the real pointer.</summary>
    internal void ShowAsPointedAt(bool hovered, bool pressed) => pointer.ShowAsPointedAt(hovered, pressed);

    protected override void OnCheckedChanged(EventArgs e)
    {
        Invalidate();
        base.OnCheckedChanged(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        ToggleLook look = LookFor(Checked, pointer.Hovered, pointer.Pressed, palette);
        IconGlyph.Paint(
            e.Graphics, ClientRectangle, DeviceDpi, look.Layers, Font, palette, pointer.Hovered, pointer.Pressed, Focused && ShowFocusCues,
            look.Fill);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Font.Dispose();
        }

        base.Dispose(disposing);
    }
}

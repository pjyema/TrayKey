// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Flyout;

/// <summary>A row of small coloured tiles, one for each key that mixes with the current one, in the wheel's own colours: a DJ reads compatibility
/// off the colour before the text. The tiles are the same badges as the panel's big one and the tray icon, drawn at paint time so they are
/// sharp at every DPI. The strip has no interaction of its own; what it says is in its accessible name.</summary>
internal sealed class ChipStrip : Control
{
    private const int LogicalSize = 28;
    private const int LogicalGap = 6;

    private IReadOnlyList<(string Code, Color Colour)> chips = [];
    private KeyNotationStyle notation;
    private bool faded;
    private ThemePalette palette = WindowsTheme.Of(dark: false);

    public ChipStrip()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        TabStop = false;
        AutoSize = true;     // so a layout asks GetPreferredSize instead of taking the size it happens to have
        AccessibleRole = AccessibleRole.StaticText;
    }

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

    /// <summary>Sets the tiles: each key's code in <paramref name="style"/> and its wheel colour; <paramref name="fade"/> dims them, for a
    /// key that is only the last one heard.</summary>
    public void SetChips(IReadOnlyList<(string Code, Color Colour)> value, KeyNotationStyle style, bool fade)
    {
        if (chips.SequenceEqual(value) && style == notation && fade == faded)
        {
            return;
        }

        chips = value;
        notation = style;
        faded = fade;
        PerformLayout();     // a different number of tiles is a different width
        Invalidate();
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        int size = LogicalToDeviceUnits(LogicalSize);
        int gap = LogicalToDeviceUnits(LogicalGap);
        return new Size(chips.Count == 0 ? 0 : (chips.Count * size) + ((chips.Count - 1) * gap), size);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        int size = LogicalToDeviceUnits(LogicalSize);
        int gap = LogicalToDeviceUnits(LogicalGap);
        int y = (Height - size) / 2;

        for (int i = 0; i < chips.Count; i++)
        {
            // High contrast has no wheel colours: every tile is the system's highlight.
            Color colour = palette.HighContrast ? palette.Accent : chips[i].Colour;
            using Bitmap tile = CamelotBadge.Render(chips[i].Code, colour, size, faded, notation);
            e.Graphics.DrawImage(tile, i * (size + gap), y);
        }
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.ComponentModel;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Flyout;

/// <summary>A hairline between sections.</summary>
internal sealed class Divider : Control
{
    private ThemePalette palette = WindowsTheme.Of(dark: false);

    public Divider()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Height = 1;
        Dock = DockStyle.Fill;
        TabStop = false;
    }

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

    protected override Size DefaultSize => new(100, 1);

    protected override void OnPaint(PaintEventArgs e) => e.Graphics.Clear(palette.Border);
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.ComponentModel;
using System.Drawing.Drawing2D;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Onboarding;

/// <summary>The dots at the foot of a paged window: one for each page, the current one filled. A picture of "page 2 of 4", so it is named in words
/// for a screen reader and is never a stop on the Tab key.</summary>
internal sealed class PageDots : Control
{
    private const int DotLogicalSize = 8;
    private const int GapLogicalSize = 8;
    private const int OtherLogicalSize = 5;

    private ThemePalette palette = WindowsTheme.Of(dark: false);
    private int count = 1;
    private int current;

    public PageDots()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw,
            true);
        TabStop = false;
        AccessibleRole = AccessibleRole.StaticText;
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

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Count
    {
        get => count;
        set
        {
            count = Math.Max(1, value);
            ApplyText();
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Current
    {
        get => current;
        set
        {
            current = Math.Clamp(value, 0, count - 1);
            ApplyText();
            Invalidate();
        }
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        int dot = LogicalToDeviceUnits(DotLogicalSize);
        int gap = LogicalToDeviceUnits(GapLogicalSize);
        return new Size((count * dot) + ((count - 1) * gap), LogicalToDeviceUnits(DotLogicalSize * 2));
    }

    /// <summary>What a screen reader calls the dots ("Page 2 of 4"), in the language the app speaks now.</summary>
    public void ApplyText() => AccessibleName = Words.Format(Strings.Welcome_PageOfCount, current + 1, count);

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(BackColor);      // the ground it stands on: the foot's band

        // Windows 11's pips: the page shown a full dot in the accent, the others smaller and quieter, each on the same centre.
        float scale = DeviceDpi / 96f;
        float dot = DotLogicalSize * scale;
        float step = dot + (GapLogicalSize * scale);
        float middle = ClientSize.Height / 2f;
        float small = OtherLogicalSize * scale;
        using var filled = new SolidBrush(palette.Accent);
        using var other = new SolidBrush(palette.MutedText);
        for (int index = 0; index < count; index++)
        {
            float centre = (index * step) + (dot / 2f);
            float size = index == current ? dot : small;
            graphics.FillEllipse(index == current ? filled : other, centre - (size / 2f), middle - (size / 2f), size, size);
        }
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Drawing2D;
using TrayKey.Tray.Hotkeys;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Widgets;

/// <summary>A shortcut field in Windows 11's look: the <see cref="HotkeyBox"/> as it always was (press the keys, hear what it heard,
/// Backspace or Delete to clear it), borderless inside a painted host (the control fill, a one pixel border, radius 4, the accent ring
/// while it listens), with a
/// <see cref="FluentButton"/> beside it that clears the shortcut. Its events are the box's, and the field's name and description are the box's: they
/// are what a screen reader says on arriving in it.</summary>
internal sealed class HotkeyField : Control
{
    internal const int LogicalFieldWidth = 200;
    internal const int LogicalHeight = 32;

    private readonly HotkeyBox box = new() { BorderStyle = BorderStyle.None };
    private readonly FluentButton clear = new() { MinimumLogicalWidth = 0, TabStop = true };
    private ThemePalette palette = WindowsTheme.Of(dark: false);

    public HotkeyField()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        SetStyle(ControlStyles.SupportsTransparentBackColor, true);
        // it sits on a card: what its rounded corners and its button's are painted in is the card's, not a colour of its own
        BackColor = Color.Transparent;
        TabStop = false;
        AutoSize = true;
        box.GotFocus += (_, _) => Invalidate();
        box.LostFocus += (_, _) => Invalidate();
        box.ValueChanged += (_, _) => ValueChanged?.Invoke(this, EventArgs.Empty);
        box.Rejected += (_, why) => Rejected?.Invoke(this, why);
        box.RecordingChanged += (_, _) => RecordingChanged?.Invoke(this, EventArgs.Empty);
        clear.Click += (_, _) => Clear();
        Controls.Add(box);
        Controls.Add(clear);
        ApplyPalette();
    }

    public event EventHandler? ValueChanged;

    public event EventHandler<string>? Rejected;

    public event EventHandler? RecordingChanged;

    /// <summary>What the field holds. Setting it changes what is shown but is not a press: it raises nothing.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Hotkey? Value
    {
        get => box.Value;
        set => box.Value = value;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Recording => box.Recording;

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

    /// <summary>The box inside, for the tests and for a window that needs the shortcut text it shows.</summary>
    internal HotkeyBox Box => box;

    /// <summary>The button that clears: its text and accessible name are the window's to set, in the language it speaks.</summary>
    internal FluentButton ClearButton => clear;

    /// <summary>The words of the box in the language the app speaks now.</summary>
    public void ApplyText() => box.ApplyText();

    /// <summary>The name and the description a screen reader says for the field: they belong on the box, which is what takes focus.</summary>
    internal void SetAccessible(string name, string? description)
    {
        box.AccessibleName = name;
        box.AccessibleDescription = description ?? box.AccessibleDescription;
    }

    /// <summary>What the field measures at <paramref name="dpi"/> beside a clear button <paramref name="buttonWidth"/> wide: the box,
    /// eight logical pixels, the button, and 32 logical high.</summary>
    internal static Size PreferredAt(int buttonWidth, int dpi) => new(
        LogicalUnits.ToDevice(LogicalFieldWidth, dpi) + LogicalUnits.ToDevice(Spacing.S, dpi) + buttonWidth,
        LogicalUnits.ToDevice(LogicalHeight, dpi));

    public override Size GetPreferredSize(Size proposedSize) => PreferredAt(clear.GetPreferredSize(Size.Empty).Width, DeviceDpi);

    private void Clear()
    {
        box.Value = null;
        ValueChanged?.Invoke(this, EventArgs.Empty);
        box.Focus();
    }

    private void ApplyPalette()
    {
        box.BackColor = palette.Fill;
        box.ForeColor = palette.Text;
        clear.Palette = palette;
        Invalidate();
    }

    /// <summary>The painted host, where the box sits: the field's width less the gap and the button.</summary>
    private Rectangle Host()
    {
        int button = clear.GetPreferredSize(Size.Empty).Width;
        return new Rectangle(0, 0, Math.Max(0, Width - LogicalUnits.ToDevice(Spacing.S, DeviceDpi) - button), Height);
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        Rectangle host = Host();
        Size button = clear.GetPreferredSize(Size.Empty);
        clear.SetBounds(Width - button.Width, (Height - button.Height) / 2, button.Width, button.Height);
        int pad = LogicalUnits.ToDevice(Spacing.M, DeviceDpi);
        int boxHeight = box.PreferredHeight;
        box.SetBounds(host.Left + pad, (Height - boxHeight) / 2, Math.Max(0, host.Width - (2 * pad)), boxHeight);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        Color ground = Ground();
        graphics.Clear(ground);

        float scale = DeviceDpi / 96f;
        float stroke = Math.Max(1f, scale);
        Rectangle host = Host();
        var bounds = new RectangleF(stroke / 2, stroke / 2, host.Width - stroke, host.Height - stroke);
        Color border = palette.HighContrast ? palette.Text : palette.Border;

        using GraphicsPath path = Shapes.RoundedRectangle(bounds, LogicalUnits.ToDevice((float)Radius.Control, DeviceDpi));
        using (var brush = new SolidBrush(palette.Fill))
        using (var pen = new Pen(border, stroke))
        {
            graphics.FillPath(brush, path);
            graphics.DrawPath(pen, path);
        }

        if (box.Focused)
        {
            using GraphicsPath ring = Shapes.RoundedRectangle(RectangleF.Inflate(bounds, -2 * scale, -2 * scale), 3 * scale);
            using var ringPen = new Pen(palette.Accent, Math.Max(2f, 2 * scale));
            graphics.DrawPath(ringPen, ring);
        }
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
}

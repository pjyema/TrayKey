// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Drawing2D;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Widgets;

/// <summary>A slider from 0 to 100 for the song's volume: a thin track with the accent filled up to a round thumb, and the accent ring the buttons
/// have when the keyboard is on it. The keys move it (Left and Right or Up and Down 5, Page Up and Down 10, Home and End the ends), the wheel 5 a
/// notch and the pointer to where it is, and a screen reader meets a Slider whose value is the percentage. It says <see cref="ValueChanged"/> as
/// the person moves it and <see cref="Committed"/> once a move is done (a key, a wheel notch, the pointer let go), which is when to remember it.
/// Sizes are logical pixels, made device pixels from the DPI; it paints from the palette it is handed.</summary>
internal sealed class VolumeSlider : Control
{
    internal const int LogicalWidth = 96;
    internal const int LogicalHeight = 32;

    private const int ThumbDiameter = 12;
    private const int TrackHeight = 4;
    private const int TrackMargin = 12;     // clear of the focus ring (2 in, 2 wide) and the thumb's half width
    private const int Step = 5;
    private const int BigStep = 10;

    private ThemePalette palette = WindowsTheme.Of(dark: false);
    private int value;
    private bool dragging;

    public VolumeSlider()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.Slider;
        // Built in logical units like every control: the window scales it once, and a layout asks GetPreferredSize.
        Size = SizeAt(96);
        AutoSize = true;
    }

    /// <summary>Said as the person moves the slider (not when the value is set from code).</summary>
    public event EventHandler? ValueChanged;

    /// <summary>Said once a move by the person is done: the time to keep the value.</summary>
    public event EventHandler? Committed;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal ThemePalette Palette
    {
        set
        {
            palette = value;
            Invalidate();
        }
    }

    /// <summary>The percentage, 0 to 100; setting it from code says nothing.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int Value
    {
        get => value;
        set
        {
            int clamped = Math.Clamp(value, 0, 100);
            if (clamped != this.value)
            {
                this.value = clamped;
                Invalidate();
            }
        }
    }

    internal static Size SizeAt(int dpi) => new(LogicalUnits.ToDevice(LogicalWidth, dpi), LogicalUnits.ToDevice(LogicalHeight, dpi));

    /// <summary>The line the thumb's centre travels along, in a control of <paramref name="size"/> at <paramref name="dpi"/>.</summary>
    internal static Rectangle TrackAt(Size size, int dpi)
    {
        int margin = LogicalUnits.ToDevice(TrackMargin, dpi), height = LogicalUnits.ToDevice(TrackHeight, dpi);
        return new Rectangle(margin, (size.Height - height) / 2, Math.Max(1, size.Width - (2 * margin)), height);
    }

    public override Size GetPreferredSize(Size proposedSize) => SizeAt(DeviceDpi);

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.Modifiers) == 0 && (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End
            or Keys.PageUp or Keys.PageDown || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        e.Handled |= HandleKey(e.KeyData);
    }

    /// <summary>What a key does to the value; true if it is one of the slider's keys (even where the value stays, at an end).</summary>
    internal bool HandleKey(Keys key)
    {
        int? target = key switch
        {
            Keys.Right or Keys.Up => value + Step,
            Keys.Left or Keys.Down => value - Step,
            Keys.PageUp => value + BigStep,
            Keys.PageDown => value - BigStep,
            Keys.Home => 0,
            Keys.End => 100,
            _ => null,
        };
        if (target is null)
        {
            return false;
        }

        MoveTo(target.Value, commit: true);
        return true;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        Wheel(e.Delta);
        if (e is HandledMouseEventArgs handled)
        {
            handled.Handled = true;      // the notch is for the volume, not for whatever the window might scroll
        }
    }

    /// <summary>A turn of the wheel of <paramref name="delta"/> (120 a notch, up is positive): 5 a notch.</summary>
    internal void Wheel(int delta) => MoveTo(value + (Step * delta / 120), commit: true);

    /// <summary>The value for the pointer at <paramref name="x"/> along <paramref name="track"/>, set as the person moving it.</summary>
    internal void PointAt(int x, Rectangle track) =>
        MoveTo((int)Math.Round(100.0 * (x - track.Left) / track.Width), commit: false);

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            Focus();
            dragging = true;
            PointAt(e.X, TrackAt(ClientSize, DeviceDpi));
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragging)
        {
            PointAt(e.X, TrackAt(ClientSize, DeviceDpi));
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (dragging)
        {
            dragging = false;
            Committed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void MoveTo(int percent, bool commit)
    {
        int before = value;
        Value = percent;
        if (value == before)
        {
            return;
        }

        ValueChanged?.Invoke(this, EventArgs.Empty);
        AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        if (commit)
        {
            Committed?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e) => Draw(e.Graphics, ClientSize, DeviceDpi, Focused && ShowFocusCues);

    /// <summary>Paints the slider into <paramref name="bitmap"/>, with or without the focus ring, which a test cannot get by focusing.</summary>
    internal void DrawTo(Bitmap bitmap, bool focused)
    {
        using Graphics graphics = Graphics.FromImage(bitmap);
        Draw(graphics, bitmap.Size, DeviceDpi, focused);
    }

    private void Draw(Graphics graphics, Size size, int dpi, bool focusCue)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(palette.Surface);
        float scale = dpi / 96f;
        Rectangle track = TrackAt(size, dpi);
        float thumbX = track.Left + (track.Width * value / 100f);
        float centreY = track.Top + (track.Height / 2f);

        using (GraphicsPath groove = Shapes.RoundedRectangle(track, track.Height / 2f))
        using (var brush = new SolidBrush(palette.Border))
        {
            graphics.FillPath(brush, groove);
        }

        if (thumbX > track.Left)
        {
            var part = new Rectangle(track.Left, track.Top, (int)Math.Round(thumbX - track.Left), track.Height);
            using GraphicsPath filled = Shapes.RoundedRectangle(part, track.Height / 2f);
            using var brush = new SolidBrush(palette.Accent);
            graphics.FillPath(brush, filled);
        }

        // The thumb has a ring of the ground round it, so it stands off the filled track at any value and in high contrast.
        float radius = ThumbDiameter * scale / 2, ring = 2 * scale;
        using (var around = new SolidBrush(palette.Surface))
        {
            graphics.FillEllipse(around, thumbX - radius - ring, centreY - radius - ring, 2 * (radius + ring), 2 * (radius + ring));
        }

        using (var thumb = new SolidBrush(palette.Accent))
        {
            graphics.FillEllipse(thumb, thumbX - radius, centreY - radius, 2 * radius, 2 * radius);
        }

        if (focusCue)
        {
            var bounds = new RectangleF(0.5f, 0.5f, size.Width - 1.5f, size.Height - 1.5f);
            using GraphicsPath outline = Shapes.RoundedRectangle(RectangleF.Inflate(bounds, -2 * scale, -2 * scale), 3 * scale);
            using var pen = new Pen(palette.Accent, Math.Max(2f, 2 * scale));
            graphics.DrawPath(pen, outline);
        }
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new SliderAccessibility(this);

    private sealed class SliderAccessibility(VolumeSlider owner) : ControlAccessibleObject(owner)
    {
        public override AccessibleRole Role => AccessibleRole.Slider;

        public override string? Value
        {
            get => Words.Format(Strings.Analysis_VolumeValue, owner.value);
            set
            {
                if (int.TryParse(value?.Trim().TrimEnd('%').Trim(), out int percent))
                {
                    owner.MoveTo(percent, commit: true);
                }
            }
        }
    }
}

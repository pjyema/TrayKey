// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Drawing2D;
using TrayKey.Tray.App;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Widgets;

/// <summary>
/// A scroll bar the way Windows 11 draws one: a thin thumb (3 logical pixels wide) that widens to 8 under the pointer or while it is
/// dragged, with the track behind it shown only then, in a gutter 16 logical pixels wide that the parent gives it and that is all
/// hit-testable. It is the model's size and position in whole units of the caller's own choosing: <see cref="Maximum"/> is how much there
/// is, <see cref="LargeChange"/> how much shows at once, <see cref="Value"/> where the shown part starts (0 to <c>Maximum -
/// LargeChange</c>). <see cref="ValueChanged"/> is raised only when the person moves it, by dragging the thumb, pressing the track (which
/// pages, then repeats after half a second, every 50 ms, from a timer that exists only while the button is held) or a screen reader's page
/// actions; setting <see cref="Value"/> raises nothing. It takes no focus, since what it scrolls does.
/// </summary>
/// <remarks>Sizes are logical and made device pixels from the DPI whenever they are laid out or painted, never kept scaled. It paints
/// nothing while there is nothing to scroll. It is always in its wide form when Windows says scroll bars do not hide
/// (<see cref="ScrollBarPreference"/>).</remarks>
internal sealed class ThinScrollBar : Control
{
    internal const int LogicalGutter = 16;
    internal const int LogicalThumbAtRest = 3;
    internal const int LogicalThumbWide = 8;
    internal const int LogicalMinimumThumb = 24;
    internal const int LogicalEdge = 4;
    internal const int LogicalEnds = 2;

    private const int FirstRepeatMilliseconds = 500;
    private const int RepeatMilliseconds = 50;

    private readonly BarAccessibleObject accessible;
    private ThemePalette palette = WindowsTheme.Of(dark: false);
    private int maximum;
    private int largeChange;
    private int value;
    private bool hovered;
    private bool dragging;
    private bool alwaysWide;
    private int grabOffset;
    private int pagingDirection;
    private System.Windows.Forms.Timer? pageTimer;
    private IDisposable? watch;

    public ThinScrollBar()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw
            | ControlStyles.Opaque, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        accessible = new BarAccessibleObject(this);
    }

    /// <summary>Raised when the person moves the bar; not when <see cref="Value"/> is set.</summary>
    public event EventHandler? ValueChanged;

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

    /// <summary>How much there is to scroll through, in the caller's units.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int Maximum
    {
        get => maximum;
        set
        {
            maximum = Math.Max(0, value);
            Reclamp();
        }
    }

    /// <summary>How much shows at once, in the same units: a page.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int LargeChange
    {
        get => largeChange;
        set
        {
            largeChange = Math.Max(0, value);
            Reclamp();
        }
    }

    /// <summary>Where the part that shows starts, from 0 to <c>Maximum - LargeChange</c>. Setting it is not the person's doing: it raises
    /// nothing.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int Value
    {
        get => value;
        set
        {
            int clamped = Math.Clamp(value, 0, Range);
            if (clamped != this.value)
            {
                this.value = clamped;
                Invalidate();
            }
        }
    }

    /// <summary>Whether there is more than shows: only then is anything drawn.</summary>
    public bool Scrollable => maximum > largeChange && largeChange > 0;

    /// <summary>How far the bar can be moved: the amount that does not show.</summary>
    private int Range => Math.Max(0, maximum - largeChange);

    /// <summary>The wide form: under the pointer, while dragging, or always when Windows does not hide scroll bars.</summary>
    internal bool Wide => hovered || dragging || alwaysWide;

    /// <summary>How far down the content shown is, as a whole percentage.</summary>
    internal int Percent => Range == 0 ? 0 : (int)Math.Round(100.0 * value / Range);

    /// <summary>Reads Windows' preference again: when the bar is shown, and when Windows says it changed.</summary>
    internal void ReadPreference()
    {
        bool always = !ScrollBarPreference.AutoHides;
        if (always != alwaysWide)
        {
            alwaysWide = always;
            Invalidate();
        }
    }

    private void Reclamp()
    {
        int clamped = Math.Clamp(value, 0, Range);
        value = clamped;
        Invalidate();
    }

    /// <summary>The length of the track the thumb runs in, in device pixels: the bar's height less a little at each end.</summary>
    internal static int TrackLengthAt(int height, int dpi) => Math.Max(0, height - (2 * LogicalUnits.ToDevice(LogicalEnds, dpi)));

    /// <summary>The thumb's rectangle in a gutter <paramref name="size"/> big, for a content of <paramref name="maximum"/> of which
    /// <paramref name="largeChange"/> shows from <paramref name="value"/>; empty when there is nothing to scroll. It is as long as the
    /// shown part is of the whole, never under 24 logical pixels, and rests against the right edge.</summary>
    internal static Rectangle ThumbAt(Size size, int maximum, int largeChange, int value, bool wide, int dpi)
    {
        if (maximum <= largeChange || largeChange <= 0)
        {
            return Rectangle.Empty;
        }

        int track = TrackLengthAt(size.Height, dpi);
        int proportional = (int)Math.Round((double)track * largeChange / maximum);
        int length = Math.Min(track, Math.Max(LogicalUnits.ToDevice(LogicalMinimumThumb, dpi), proportional));
        int range = maximum - largeChange;
        int top = LogicalUnits.ToDevice(LogicalEnds, dpi) + (int)Math.Round((double)(track - length) * Math.Clamp(value, 0, range) / range);
        int width = LogicalUnits.ToDevice(wide ? LogicalThumbWide : LogicalThumbAtRest, dpi);
        return new Rectangle(size.Width - LogicalUnits.ToDevice(LogicalEdge, dpi) - width, top, width, length);
    }

    /// <summary>The value that puts the thumb's top at <paramref name="thumbTop"/>: the inverse of <see cref="ThumbAt"/>.</summary>
    internal static int ValueForThumbTop(int thumbTop, Size size, int maximum, int largeChange, int dpi)
    {
        Rectangle thumb = ThumbAt(size, maximum, largeChange, 0, wide: false, dpi);
        int track = TrackLengthAt(size.Height, dpi);
        int room = track - thumb.Height;
        int range = maximum - largeChange;
        if (thumb.IsEmpty || room <= 0)
        {
            return 0;
        }

        double share = (double)(thumbTop - LogicalUnits.ToDevice(LogicalEnds, dpi)) / room;
        return Math.Clamp((int)Math.Round(share * range), 0, range);
    }

    private Rectangle Thumb => ThumbAt(ClientSize, maximum, largeChange, value, Wide, DeviceDpi);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ReadPreference();
        watch = ScrollBarPreference.Watch(() => UiThread.Post(this, ReadPreference));
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        watch?.Dispose();
        watch = null;
        StopPaging();
        base.OnHandleDestroyed(e);
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        hovered = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (!dragging)
        {
            hovered = false;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !Scrollable)
        {
            return;
        }

        Rectangle thumb = Thumb;
        if (e.Y >= thumb.Top && e.Y < thumb.Bottom)
        {
            dragging = true;
            grabOffset = e.Y - thumb.Top;
            Capture = true;
            Invalidate();
            return;
        }

        pagingDirection = e.Y < thumb.Top ? -1 : 1;
        Capture = true;
        PageBy(pagingDirection);
        StartPaging();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!dragging)
        {
            return;
        }

        int wanted = ValueForThumbTop(e.Y - grabOffset, ClientSize, maximum, largeChange, DeviceDpi);
        MoveTo(wanted);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        EndPress();
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture)
        {
            EndPress();
        }
    }

    private void EndPress()
    {
        bool wasDragging = dragging;
        dragging = false;
        StopPaging();
        if (Capture)
        {
            Capture = false;
        }

        hovered = ClientRectangle.Contains(PointToClient(MousePosition));
        if (wasDragging || !hovered)
        {
            Invalidate();
        }
    }

    /// <summary>Moves by a page in the direction (-1 up, 1 down), as the person's doing: it raises <see cref="ValueChanged"/> if it moved.</summary>
    internal void PageBy(int direction) => MoveTo(value + (direction * Math.Max(1, largeChange)));

    private void MoveTo(int wanted)
    {
        int clamped = Math.Clamp(wanted, 0, Range);
        if (clamped == value)
        {
            return;
        }

        value = clamped;
        Invalidate();
        ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    private void StartPaging()
    {
        StopPaging();
        pageTimer = new System.Windows.Forms.Timer { Interval = FirstRepeatMilliseconds };
        pageTimer.Tick += (_, _) =>
        {
            pageTimer!.Interval = RepeatMilliseconds;
            Point pointer = PointToClient(MousePosition);
            Rectangle thumb = Thumb;
            bool pointerStillBeyondThumb = pagingDirection < 0 ? pointer.Y < thumb.Top : pointer.Y >= thumb.Bottom;
            if (pointerStillBeyondThumb)
            {
                PageBy(pagingDirection);
            }
            else
            {
                StopPaging();
            }
        };
        pageTimer.Start();
    }

    /// <summary>Whether the repeat timer is running: it exists only while the person holds the track.</summary>
    internal bool IsPaging => pageTimer is not null;

    private void StopPaging()
    {
        pageTimer?.Dispose();
        pageTimer = null;
    }

    /// <summary>Shows the bar as if the pointer were on it: for the snapshot tool and tests.</summary>
    internal void ShowAsPointedAt(bool pointedAt)
    {
        hovered = pointedAt;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        graphics.Clear(BackColor);
        if (!Scrollable)
        {
            return;
        }

        Rectangle thumb = Thumb;
        if (Wide)
        {
            int ends = LogicalUnits.ToDevice(LogicalEnds, DeviceDpi);
            var track = new Rectangle(thumb.Left, ends, thumb.Width, Math.Max(0, Height - (2 * ends)));
            using GraphicsPath trackPath = Shapes.RoundedRectangle(track, track.Width / 2f);
            using var trackBrush = new SolidBrush(palette.Fill);
            graphics.FillPath(trackBrush, trackPath);
        }

        using GraphicsPath thumbPath = Shapes.RoundedRectangle(thumb, thumb.Width / 2f);
        using var thumbBrush = new SolidBrush(hovered || dragging ? palette.ScrollThumbHover : palette.ScrollThumb);
        graphics.FillPath(thumbBrush, thumbPath);
    }

    protected override AccessibleObject CreateAccessibilityInstance() => accessible;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            StopPaging();
            watch?.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>What a screen reader gets: a scroll bar whose value is a percentage, with the page up part, the thumb and the page down part as
    /// children, and the two pages as actions.</summary>
    private sealed class BarAccessibleObject : ControlAccessibleObject
    {
        private readonly ThinScrollBar bar;
        private readonly PartAccessibleObject pageUp;
        private readonly PartAccessibleObject thumb;
        private readonly PartAccessibleObject pageDown;

        public BarAccessibleObject(ThinScrollBar bar)
            : base(bar)
        {
            this.bar = bar;
            pageUp = new PartAccessibleObject(bar, this, Part.PageUp);
            thumb = new PartAccessibleObject(bar, this, Part.Thumb);
            pageDown = new PartAccessibleObject(bar, this, Part.PageDown);
        }

        public override AccessibleRole Role => AccessibleRole.ScrollBar;

        public override string? Name
        {
            get => string.IsNullOrEmpty(bar.AccessibleName) ? Strings.Scroll_BarName : bar.AccessibleName;
            set => bar.AccessibleName = value;
        }

        public override string? Value
        {
            get => Words.Format(Strings.Scroll_Value, bar.Percent);
            set
            {
                // a scroll bar's position is moved by its pages and its thumb, not set as text
            }
        }

        public override int GetChildCount() => 3;

        public override AccessibleObject? GetChild(int index) => index switch
        {
            0 => pageUp,
            1 => thumb,
            2 => pageDown,
            _ => null,
        };
    }

    private enum Part
    {
        PageUp,
        Thumb,
        PageDown,
    }

    private sealed class PartAccessibleObject(ThinScrollBar bar, AccessibleObject parent, Part part) : AccessibleObject
    {
        public override AccessibleRole Role => part == Part.Thumb ? AccessibleRole.Indicator : AccessibleRole.PushButton;

        public override string? Name
        {
            get => part switch
            {
                Part.PageUp => Strings.Scroll_PageUp,
                Part.PageDown => Strings.Scroll_PageDown,
                _ => Strings.Scroll_Thumb,
            };
            set
            {
                // fixed words, in the language the app speaks
            }
        }

        public override AccessibleObject? Parent => parent;

        public override string? DefaultAction => part == Part.Thumb ? null : Name;

        public override Rectangle Bounds
        {
            get
            {
                Rectangle thumb = bar.Thumb;
                var gutter = new Rectangle(0, 0, bar.ClientSize.Width, bar.ClientSize.Height);
                Rectangle area = part switch
                {
                    Part.PageUp => new Rectangle(gutter.Left, gutter.Top, gutter.Width, Math.Max(0, thumb.Top)),
                    Part.PageDown => new Rectangle(gutter.Left, thumb.Bottom, gutter.Width, Math.Max(0, gutter.Bottom - thumb.Bottom)),
                    _ => new Rectangle(gutter.Left, thumb.Top, gutter.Width, thumb.Height),
                };
                return bar.RectangleToScreen(area);
            }
        }

        public override void DoDefaultAction()
        {
            if (part != Part.Thumb)
            {
                bar.PageBy(part == Part.PageUp ? -1 : 1);
            }
        }
    }
}

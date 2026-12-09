// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Drawing2D;
using TrayKey.Tray.Styling;
using TrayKey.Tray.Widgets;

namespace TrayKey.Tray.Flyout;

/// <summary>The recent tracks, one row each, newest first: pick one (click, or Enter) and it is copied. A real <see cref="ListBox"/> underneath, so
/// arrow keys, Home and End and Narrator's list semantics come for free; only the drawing is its own, and so is its scroll bar: the system's is
/// not shown (the list has no <c>WS_VSCROLL</c>) and a <see cref="ThinScrollBar"/> beside it, given to <see cref="AttachBar"/>, follows
/// what the list shows and moves it. The wheel is the <see cref="WheelRouter"/>'s. Its rows are rebuilt only when they change, because a reading
/// arrives every few seconds and rebuilding would throw the scroll position away.</summary>
internal sealed class TrackList : ListBox, IWheelScrollable, IOwnsDpiFonts
{
    private const int LogicalRowHeight = 30;
    private const int WsVerticalScroll = 0x00200000;

    private Font titleFont = Typeface.Of(Typeface.Body);
    private Font detailFont = Typeface.Of(Typeface.Caption);

    private IReadOnlyList<TrackRow> rows = [];
    private ThemePalette palette = WindowsTheme.Of(dark: false);
    private int hovered = -1;
    private ThinScrollBar? bar;
    private bool syncing;      // asking the list where it is sends it a message, which must not ask again
    private double exactTop;      // the row at the top with what is less than a row, so a touchpad's small deltas add up

    public TrackList()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        BorderStyle = BorderStyle.None;
        IntegralHeight = false;
        DoubleBuffered = true;
        ApplyText();
    }

    public void ApplyText()
    {
        AccessibleName = Strings.Panel_RecentTracks;
        AccessibleDescription = Strings.Panel_RecentTracksDescription;
    }

    public event EventHandler<TrackEntry>? TrackChosen;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public ThemePalette Palette
    {
        get => palette;
        set
        {
            palette = value;
            BackColor = value.Surface;
            if (bar is not null)
            {
                bar.Palette = value;
                bar.BackColor = value.Surface;
            }

            Invalidate();
        }
    }

    /// <summary>The system's scroll bar is never shown: the thin one beside the list is the list's.</summary>
    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams parameters = base.CreateParams;
            parameters.Style &= ~WsVerticalScroll;
            return parameters;
        }
    }

    /// <summary>Gives the list the bar that shows it and moves it. The bar is visible only when there are more rows than fit.</summary>
    public void AttachBar(ThinScrollBar scrollBar)
    {
        bar = scrollBar;
        bar.Palette = palette;
        bar.BackColor = palette.Surface;
        bar.ValueChanged += (_, _) => TopIndex = Math.Clamp((int)Math.Round((double)bar.Value / RowStep), 0, MaxTop);
        SyncBar();
    }

    /// <summary>How many rows the panel gives the list room for. The panel sets it, and sets the list's height from it a little later, so what
    /// fits is taken from here rather than from a height that has not caught up yet; 0 takes it from the list's height.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int RowsThatFit { get; set; }

    private int RowStep => Math.Max(1, ItemHeight);

    private int VisibleRows => RowsThatFit > 0 ? RowsThatFit : Math.Max(1, ClientSize.Height / RowStep);

    /// <summary>The highest row the list can start at: the one that leaves the last row at the bottom.</summary>
    private int MaxTop => Math.Max(0, Items.Count - VisibleRows);

    /// <summary>Puts the bar where the list is: how much there is, how much shows, where it starts, and whether there is more than shows.</summary>
    internal void SyncBar()
    {
        if (bar is null || syncing)
        {
            return;
        }

        syncing = true;
        try
        {
            bar.Maximum = Items.Count * RowStep;
            bar.LargeChange = VisibleRows * RowStep;
            bar.Value = TopIndex * RowStep;
            bar.Visible = Items.Count > VisibleRows;
        }
        finally
        {
            syncing = false;
        }
    }

    /// <summary>The messages that can move the list by themselves: a key, a click, a resize, and the ones a program sends a list box to change
    /// what it holds or shows (add, insert, delete, reset, select, set the top row, the caret, the row height), not the ones that ask.</summary>
    private static bool MovesTheList(int message) =>
        message is 0x0005 or 0x0100 or 0x0115 or 0x0201 or 0x0202 or 0x020A
            or 0x0180 or 0x0181 or 0x0182 or 0x0184 or 0x0185 or 0x0186 or 0x0197 or 0x019E or 0x01A0;

    bool IWheelScrollable.CanScroll => Items.Count > VisibleRows;

    int IWheelScrollable.LineHeight => RowStep;

    int IWheelScrollable.PageHeight => VisibleRows * RowStep;

    void IWheelScrollable.ScrollBy(double pixels)
    {
        if ((int)Math.Round(exactTop) != TopIndex)
        {
            exactTop = TopIndex;       // the list moved by itself (a key, a click): start from where it is
        }

        exactTop = Math.Clamp(exactTop + (pixels / RowStep), 0, MaxTop);
        int top = (int)Math.Round(exactTop);
        if (top != TopIndex)
        {
            TopIndex = top;
            SyncBar();
        }
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (bar is not null && MovesTheList(m.Msg))
        {
            SyncBar();
        }
    }

    public int RowHeight => LogicalToDeviceUnits(LogicalRowHeight);

    public void SetRows(IReadOnlyList<TrackRow> value)
    {
        if (rows.SequenceEqual(value))
        {
            return;
        }

        rows = value;
        BeginUpdate();
        try
        {
            Items.Clear();
            foreach (TrackRow row in value)
            {
                Items.Add(row);
            }
        }
        finally
        {
            EndUpdate();
        }

        SyncBar();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ItemHeight = RowHeight;
        WheelRouter.Attach();
        SyncBar();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        SyncBar();      // how much shows has changed
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        WheelRouter.Detach();
        base.OnHandleDestroyed(e);
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        ItemHeight = RowHeight;
    }

    public void ScaleFonts(float factor)
    {
        (Font oldTitle, Font oldDetail) = (titleFont, detailFont);
        titleFont = DpiFonts.Scaled(oldTitle, factor);
        detailFont = DpiFonts.Scaled(oldDetail, factor);
        oldTitle.Dispose();
        oldDetail.Dispose();
        Invalidate();
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count || Items[e.Index] is not TrackRow row)
        {
            return;
        }

        Graphics graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = DeviceDpi / 96f;

        bool selected = (e.State & DrawItemState.Selected) != 0 && Focused;
        bool lit = selected || e.Index == hovered;
        using (var background = new SolidBrush(palette.Surface))
        {
            graphics.FillRectangle(background, e.Bounds);
        }

        var inner = RectangleF.Inflate(e.Bounds, -2 * scale, -1 * scale);
        if (lit)
        {
            using GraphicsPath path = Shapes.RoundedRectangle(inner, Radius.Control * scale);
            using var brush = new SolidBrush(selected ? palette.FillHover : palette.Fill);
            graphics.FillPath(brush, path);
            if (palette.HighContrast)
            {
                using var pen = new Pen(palette.Text, Math.Max(1f, scale));
                graphics.DrawPath(pen, path);
            }
        }

        Color text = lit && palette.HighContrast ? palette.HoverText : palette.Text;
        Color muted = lit && palette.HighContrast ? palette.HoverText : palette.MutedText;
        int padding = (int)(10 * scale);
        int detailWidth = row.Detail.Length == 0
            ? 0
            : TextRenderer.MeasureText(graphics, row.Detail, detailFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;

        var detailBox = new Rectangle(e.Bounds.Right - padding - detailWidth, e.Bounds.Top, detailWidth, e.Bounds.Height);
        var titleBox = new Rectangle(
            e.Bounds.Left + padding, e.Bounds.Top, Math.Max(0, detailBox.Left - e.Bounds.Left - (2 * padding)), e.Bounds.Height);

        const TextFormatFlags Line = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding
            | TextFormatFlags.SingleLine;
        TextRenderer.DrawText(graphics, row.Title, titleFont, titleBox, text, Line | TextFormatFlags.EndEllipsis);
        if (detailWidth > 0)
        {
            TextRenderer.DrawText(graphics, row.Detail, detailFont, detailBox, muted, Line | TextFormatFlags.Right);
        }

        if (selected)
        {
            // The keyboard's place, in the accent: a short bar at the left edge, as Windows 11's own lists do.
            float height = Math.Min(16 * scale, inner.Height - (4 * scale));
            var bar = new RectangleF(inner.Left + (1 * scale), inner.Top + ((inner.Height - height) / 2), 3 * scale, height);
            using GraphicsPath path = Shapes.RoundedRectangle(bar, 1.5f * scale);
            using var brush = new SolidBrush(palette.Accent);
            graphics.FillPath(brush, path);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Hover(IndexFromPoint(e.Location));
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        Hover(-1);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && IndexFromPoint(e.Location) is var index and >= 0 && Items[index] is TrackRow row)
        {
            TrackChosen?.Invoke(this, row.Entry);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Enter or Keys.Space && SelectedItem is TrackRow row)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            TrackChosen?.Invoke(this, row.Entry);
        }
    }

    private void Hover(int index)
    {
        if (index == hovered)
        {
            return;
        }

        int previous = hovered;
        hovered = index;
        Repaint(previous);
        Repaint(index);
    }

    private void Repaint(int index)
    {
        if (index >= 0 && index < Items.Count)
        {
            Invalidate(GetItemRectangle(index));
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            titleFont.Dispose();
            detailFont.Dispose();
        }

        base.Dispose(disposing);
    }
}

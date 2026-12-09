// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Widgets;

/// <summary>
/// A window onto a taller piece of content, scrolled by a <see cref="ThinScrollBar"/> in a gutter at its right that is reserved whether or
/// not there is anything to scroll, so nothing moves when the bar appears and no control can sit under it. The content is as wide as the
/// viewport less the gutter and as tall as it says it needs at that width; <see cref="Offset"/> is how far its top is above the
/// viewport's. Focusing a control on the content scrolls it into view (with 8 logical pixels to spare), Page Up, Page Down, Home and End
/// scroll when the control with the focus does not use them (a text box, a choice box with its list open), and the mouse wheel is the
/// <see cref="WheelRouter"/>'s.
/// </summary>
internal sealed class ScrollViewport : Control, IWheelScrollable
{
    private readonly Control content;
    private readonly ThinScrollBar bar = new();
    private double exactOffset;        // the offset with what is less than a pixel, so small wheel deltas add up
    private int offset;
    private int contentHeight;
    private bool refitting;
    private ThemePalette palette = WindowsTheme.Of(dark: false);

    public ScrollViewport(Control content)
    {
        this.content = content;
        SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
        TabStop = false;
        bar.ValueChanged += (_, _) => SetOffset(bar.Value);
        Controls.Add(content);
        Controls.Add(bar);
        HookFocus(content);
        Refit();
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public ThemePalette Palette
    {
        get => palette;
        set
        {
            palette = value;
            bar.Palette = value;
            Invalidate();
        }
    }

    /// <summary>The scroll bar in the gutter, for tests.</summary>
    internal ThinScrollBar Bar => bar;

    /// <summary>How far the top of the content is above the top of the viewport, in device pixels, between 0 and what does not fit.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int Offset
    {
        get => offset;
        set => SetOffset(value);
    }

    /// <summary>Whether the content is taller than the viewport.</summary>
    public bool Scrolls => contentHeight > ClientSize.Height;

    /// <summary>Whether Home and End scroll to the top and the bottom. A window that gives them a meaning of its own, such as the start and the
    /// end of a song, turns it off; Page Up and Page Down still scroll.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool HomeAndEndScroll { get; set; } = true;

    bool IWheelScrollable.CanScroll => Scrolls;

    /// <summary>The width reserved at the right for the scroll bar, in device pixels.</summary>
    public int GutterWidth => LogicalUnits.ToDevice(ThinScrollBar.LogicalGutter, DeviceDpi);

    /// <summary>How tall the content is at the width it has now: what a window wanting to fit its viewport to the content asks.</summary>
    public int ContentHeight => contentHeight;

    public int LineHeight => Math.Max(1, FontHeight);

    public int PageHeight => Math.Max(1, ClientSize.Height);

    /// <summary>The content's width for a viewport <paramref name="width"/> wide at <paramref name="dpi"/>: all but the gutter.</summary>
    internal static int ContentWidthAt(int width, int dpi) => Math.Max(0, width - LogicalUnits.ToDevice(ThinScrollBar.LogicalGutter, dpi));

    /// <summary>The offset that brings the span <paramref name="top"/> to <paramref name="bottom"/> (in the viewport's own coordinates, as
    /// it is now) into a viewport <paramref name="height"/> tall with <paramref name="margin"/> to spare, from <paramref name="current"/>:
    /// the same if it is already in
    /// view, and the span's top at the margin if it is taller than the room.</summary>
    internal static int OffsetToShow(int top, int bottom, int height, int margin, int current)
    {
        if (bottom - top > height - (2 * margin) || top < margin)
        {
            return current + (top - margin);
        }

        return bottom > height - margin ? current + (bottom - (height - margin)) : current;
    }

    /// <summary>Measures the content again and lays everything out: the content's height may have changed (a longer text, a card that grew), as may
    /// the viewport's size.</summary>
    public void Refit()
    {
        if (refitting)
        {
            return;
        }

        refitting = true;
        try
        {
            int width = ContentWidthAt(ClientSize.Width, DeviceDpi);
            contentHeight = Math.Max(0, content.GetPreferredSize(new Size(width, 0)).Height);
            bar.SetBounds(ClientSize.Width - GutterWidth, 0, GutterWidth, ClientSize.Height);
            bar.Maximum = contentHeight;
            bar.LargeChange = ClientSize.Height;
            bar.Visible = Scrolls;
            Place(offset);
            content.SetBounds(0, -offset, width, contentHeight);
        }
        finally
        {
            refitting = false;
        }
    }

    /// <summary>Puts the content at <paramref name="wanted"/> pixels from the top, held between 0 and what does not fit.</summary>
    private void Place(int wanted)
    {
        offset = Math.Clamp(wanted, 0, Math.Max(0, contentHeight - ClientSize.Height));
        content.Top = -offset;
        bar.Value = offset;
    }

    private void SetOffset(int wanted)
    {
        Place(wanted);
        exactOffset = offset;
    }

    public void ScrollBy(double pixels)
    {
        if (!Scrolls)
        {
            return;
        }

        double target = Math.Clamp(exactOffset + pixels, 0, Math.Max(0, contentHeight - ClientSize.Height));
        Place((int)Math.Round(target));
        exactOffset = target;
    }

    /// <summary>Scrolls so that <paramref name="control"/>, a descendant of the content, is wholly in view, with 8 logical pixels to spare.</summary>
    public void ScrollIntoView(Control control)
    {
        Rectangle bounds = RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
        int margin = LogicalUnits.ToDevice(Spacing.S, DeviceDpi);
        SetOffset(OffsetToShow(bounds.Top, bounds.Bottom, ClientSize.Height, margin, offset));
    }

    private void HookFocus(Control control)
    {
        control.GotFocus += (sender, _) =>
        {
            if (sender is Control focused && !ReferenceEquals(focused, content))
            {
                ScrollIntoView(focused);
            }
        };
        control.ControlAdded += (_, e) => HookFocus(e.Control!);
        foreach (Control child in control.Controls)
        {
            HookFocus(child);
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WheelRouter.Attach();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        WheelRouter.Detach();
        base.OnHandleDestroyed(e);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (content is not null)
        {
            Refit();
        }
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        Refit();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) => HandleKey(keyData) || base.ProcessCmdKey(ref msg, keyData);

    /// <summary>Scrolls for Page Up, Page Down, Home and End unless the control with the focus uses the key itself; says whether it did.</summary>
    internal bool HandleKey(Keys keyData)
    {
        if (!Scrolls || keyData is not (Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End) || FocusedControlUsesKeys()
            || (keyData is Keys.Home or Keys.End && !HomeAndEndScroll))
        {
            return false;
        }

        int page = Math.Max(1, ClientSize.Height - LineHeight);
        int wanted = keyData switch
        {
            Keys.PageUp => offset - page,
            Keys.PageDown => offset + page,
            Keys.Home => 0,
            _ => contentHeight,
        };
        SetOffset(wanted);
        return true;
    }

    /// <summary>A text box takes these keys to move its caret, and a choice box with its list open to move through the list.</summary>
    private bool FocusedControlUsesKeys()
    {
        Control? focused = FindForm();
        while (focused is ContainerControl { ActiveControl: { } next })
        {
            focused = next;
        }

        return focused is TextBoxBase or ComboBox { DroppedDown: true };
    }
}

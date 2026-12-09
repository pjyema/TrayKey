// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Widgets;

/// <summary>
/// One setting in a <see cref="Card"/>, as in Windows 11's Settings: the name of the setting on the left over a caption in the muted colour that
/// wraps, and the control that changes it on the right, vertically centred. At least 48 logical pixels high, 64 with a caption, with 16 by 12
/// of padding and a one pixel line under it unless it is the card's last. The name is the control's accessible name and the caption its accessible
/// description, so a screen reader says them with the control and not as separate text to find.
/// </summary>
/// <remarks>It lays its three parts out itself, from the width it is given: the text takes what the control leaves, wraps in it, and the row is as
/// tall as the taller of the two. The sizes are logical and made device pixels when they are laid out, at the window's DPI.</remarks>
internal sealed class SettingRow : Control, ICardRow
{
    internal const int LogicalMinimumHeight = 48;
    internal const int LogicalMinimumHeightWithCaption = 64;

    private readonly Label nameLabel = new() { AutoSize = true, UseMnemonic = false };
    private readonly Label captionLabel = new() { AutoSize = true, UseMnemonic = false, Visible = false };
    private readonly Font nameFont = Typeface.Of(Typeface.Body);
    private readonly Font captionFont = Typeface.Of(Typeface.Caption);
    private readonly Control control;
    private ThemePalette palette = WindowsTheme.Of(dark: false);
    private bool showDivider;
    private string labelText = string.Empty;
    private string? captionText;

    public SettingRow(Control control)
    {
        this.control = control;
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        TabStop = false;
        AccessibleRole = AccessibleRole.Grouping;
        nameLabel.Font = nameFont;
        captionLabel.Font = captionFont;
        nameLabel.BackColor = captionLabel.BackColor = Color.Transparent;
        Controls.Add(nameLabel);
        Controls.Add(captionLabel);
        Controls.Add(control);
        control.EnabledChanged += (_, _) => ApplyPalette();
        ApplyPalette();
    }

    /// <summary>The control this row is for.</summary>
    public Control Control => control;

    /// <summary>The name of the setting.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string LabelText
    {
        get => labelText;
        set
        {
            labelText = value;
            nameLabel.Text = value;
            AccessibleName = value;
            ApplyAccessible();
            PerformLayout();
        }
    }

    /// <summary>The line under the name, or <c>null</c> for none.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string? CaptionText
    {
        get => captionText;
        set
        {
            captionText = value;
            captionLabel.Text = value ?? string.Empty;
            captionLabel.Visible = !string.IsNullOrEmpty(value);
            ApplyAccessible();
            PerformLayout();
        }
    }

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

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool ShowDivider
    {
        get => showDivider;
        set
        {
            if (showDivider != value)
            {
                showDivider = value;
                Invalidate();
            }
        }
    }

    /// <summary>The least a row measures at <paramref name="dpi"/>.</summary>
    internal static int MinimumHeightAt(bool hasCaption, int dpi) =>
        LogicalUnits.ToDevice(hasCaption ? LogicalMinimumHeightWithCaption : LogicalMinimumHeight, dpi);

    /// <summary>How tall a row is at <paramref name="dpi"/>, given what its text and its control need: both with the vertical padding, and
    /// never under the minimum.</summary>
    internal static int HeightAt(bool hasCaption, int textHeight, int controlHeight, int dpi) =>
        Math.Max(MinimumHeightAt(hasCaption, dpi), Math.Max(textHeight, controlHeight) + (2 * LogicalUnits.ToDevice(Spacing.M, dpi)));

    /// <summary>The name and the description a screen reader says with the control: the shortcut field's are on the box inside it, which is what
    /// takes focus.</summary>
    private void ApplyAccessible()
    {
        control.AccessibleName = labelText;
        control.AccessibleDescription = captionText;
        (control as HotkeyField)?.SetAccessible(labelText, captionText);
    }

    private bool HasCaption => !string.IsNullOrEmpty(captionText);

    /// <summary>The text is the palette's, and fainter while the control is disabled, so the whole row reads as unavailable.</summary>
    private void ApplyPalette()
    {
        bool enabled = control.Enabled;
        nameLabel.ForeColor = enabled ? palette.Text : ColourMath.Mix(palette.MutedText, palette.Card, 0.45);
        captionLabel.ForeColor = enabled ? palette.MutedText : ColourMath.Mix(palette.MutedText, palette.Card, 0.45);
        Invalidate();
    }

    private Size ControlSize() => control.AutoSize ? control.GetPreferredSize(Size.Empty) : control.Size;

    /// <summary>Works out the parts' sizes for a row <paramref name="width"/> wide: the text takes what the control and the gaps leave.</summary>
    private (Size Name, Size Caption, Size Control, int Height) Measure(int width)
    {
        int pad = LogicalUnits.ToDevice(Spacing.L, DeviceDpi);
        Size controlSize = ControlSize();
        int textWidth = Math.Max(1, width - (2 * pad) - controlSize.Width - pad);
        SuspendLayout();      // setting a limit on a label asks for a layout, and this is part of one
        nameLabel.MaximumSize = new Size(textWidth, 0);
        captionLabel.MaximumSize = new Size(textWidth, 0);
        ResumeLayout(performLayout: false);
        Size name = nameLabel.GetPreferredSize(new Size(textWidth, 0));
        Size caption = HasCaption ? captionLabel.GetPreferredSize(new Size(textWidth, 0)) : Size.Empty;
        int text = name.Height + (HasCaption ? LogicalUnits.ToDevice(2, DeviceDpi) + caption.Height : 0);
        return (name, caption, controlSize, HeightAt(HasCaption, text, controlSize.Height, DeviceDpi));
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        int width = proposedSize.Width > 0 ? proposedSize.Width : Width;
        return new Size(width, Measure(width).Height);
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        (Size name, Size caption, Size controlSize, _) = Measure(Width);
        int pad = LogicalUnits.ToDevice(Spacing.L, DeviceDpi);
        int gap = HasCaption ? LogicalUnits.ToDevice(2, DeviceDpi) : 0;
        int textHeight = name.Height + (HasCaption ? gap + caption.Height : 0);
        int top = Math.Max(0, (Height - textHeight) / 2);
        nameLabel.SetBounds(pad, top, name.Width, name.Height);
        captionLabel.SetBounds(pad, top + name.Height + gap, caption.Width, caption.Height);
        control.SetBounds(Width - pad - controlSize.Width, Math.Max(0, (Height - controlSize.Height) / 2), controlSize.Width, controlSize.Height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (showDivider)
        {
            int stroke = Card.StrokeAt(DeviceDpi);
            using var brush = new SolidBrush(palette.CardStroke);
            e.Graphics.FillRectangle(brush, 0, Height - stroke, Width, stroke);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            nameFont.Dispose();
            captionFont.Dispose();
        }

        base.Dispose(disposing);
    }
}

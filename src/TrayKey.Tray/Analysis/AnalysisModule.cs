// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Styling;
using TrayKey.Tray.Widgets;

namespace TrayKey.Tray.Analysis;

/// <summary>One module of the analysis window (Song, Chords, Tempo): a <see cref="Card"/> that holds, from the top, 16 logical pixels of padding, a
/// title row 32 tall (the title at the left, an optional aside 12 after it, optional controls right-aligned and centred), 8, the content one view
/// under another, and 16 of padding. It is not a control: it owns the card and the labels, and works out where each goes from a width, as
/// <see cref="AnalysisLayout"/> does for the window. The card's accessible name is its title.</summary>
internal sealed class AnalysisModule : IDisposable
{
    private const TextFormatFlags WrapFlags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;

    // A label draws with the padding a plain measurement includes: without it the last letters are cut.
    private const TextFormatFlags LineFlags = TextFormatFlags.NoPrefix;

    /// <summary>The title row's height: the 32 logical pixels of a button, so controls in it need no more room than a title does.</summary>
    internal const int TitleRowHeight = 32;

    private readonly List<(Control View, int Gap)> content = [];
    private FlowLayoutPanel? controls;

    /// <param name="name">The card's name; the title is <c>name + "Title"</c> and the aside <c>name + "Aside"</c>.</param>
    /// <param name="titleFont">The font of the title (the window owns it and disposes it).</param>
    public AnalysisModule(string name, Font titleFont)
    {
        Card = new Card { Name = name };
        Title = new Label
        {
            Name = name + "Title",
            AutoSize = false,
            UseMnemonic = false,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = titleFont,
        };
        Aside = new Label
        {
            Name = name + "Aside",
            AutoSize = false,
            AutoEllipsis = true,
            UseMnemonic = false,
            TextAlign = ContentAlignment.MiddleLeft,
            Visible = false,
        };
        Card.Controls.AddRange([Title, Aside]);
    }

    public Card Card { get; }

    public Label Title { get; }

    /// <summary>What follows the title on its row, in the body font and muted; hidden when it says nothing.</summary>
    public Label Aside { get; }

    /// <summary>Whether the module is shown at all.</summary>
    public bool Visible
    {
        get => Card.Visible;
        set => Card.Visible = value;
    }

    /// <summary>Sets the title, which is also the card's name for a screen reader.</summary>
    public void SetTitle(string title)
    {
        Title.Text = title;
        Card.AccessibleName = title;
    }

    /// <summary>Puts a view in the content, under the ones before it with <paramref name="gapBefore"/> logical pixels between them. A view whose
    /// <see cref="Control.Visible"/> is false takes no room.</summary>
    public void Add(Control view, int gapBefore = 0)
    {
        content.Add((view, gapBefore));
        Card.Controls.Add(view);
    }

    /// <summary>Puts controls at the right of the title row, side by side. Added after the content, so that Tab reaches the content first.</summary>
    public FlowLayoutPanel SetTitleControls(params Control[] items)
    {
        controls = new FlowLayoutPanel
        {
            Name = Card.Name + "Controls",
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        controls.Controls.AddRange(items);
        Card.Controls.Add(controls);
        return controls;
    }

    /// <summary>Lays the title row and the content out for a card <paramref name="width"/> wide at <paramref name="dpi"/> (device pixels), and
    /// says how tall the card then is. The card's own bounds are the window's to set.</summary>
    public int LayOut(int width, int dpi)
    {
        int padding = Px(Spacing.L, dpi), row = Px(TitleRowHeight, dpi), inner = Math.Max(0, width - (2 * padding));

        Size titleSize = TextRenderer.MeasureText(Title.Text, Title.Font, Size.Empty, LineFlags);
        Title.SetBounds(padding, padding, Math.Min(inner, titleSize.Width + Px(Spacing.Xs, dpi)), row);

        int controlsLeft = width - padding;
        if (controls is { Visible: true })
        {
            Size size = controls.GetPreferredSize(Size.Empty);
            controlsLeft = width - padding - size.Width;
            controls.Location = new Point(controlsLeft, padding + ((row - size.Height) / 2));
        }

        int asideLeft = Title.Right + Px(Spacing.M, dpi);
        Aside.SetBounds(asideLeft, padding, Math.Max(0, controlsLeft - Px(Spacing.M, dpi) - asideLeft), row);

        int y = padding + row + Px(Spacing.S, dpi);
        bool first = true;
        foreach ((Control view, int gap) in content.Where(item => item.View.Visible))
        {
            y += first ? 0 : Px(gap, dpi);
            int height = HeightOf(view, inner);
            view.SetBounds(padding, y, inner, height);
            y += height;
            first = false;
        }

        return y + padding;
    }

    /// <summary>Lets the card go, with everything on it.</summary>
    public void Dispose() => Card.Dispose();

    /// <summary>A text wraps to the width; any other view says its own height.</summary>
    private static int HeightOf(Control view, int width) => view is Label label
        ? TextRenderer.MeasureText(label.Text, label.Font, new Size(width, 0), WrapFlags).Height
        : view.GetPreferredSize(new Size(width, 0)).Height;

    private static int Px(int logical, int dpi) => LogicalUnits.ToDevice(logical, dpi);
}

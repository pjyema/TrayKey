// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Styling;
using TrayKey.Tray.Widgets;

namespace TrayKey.Tray.Analysis;

/// <summary>Where everything in the analysis window goes, worked out from the client size, the DPI and the sizes text decides: a pure function with
/// no control in it, so a test asks it at 96, 144 and 192 DPI without a window. The window runs it on a new state, a resize and a change of DPI,
/// never on a frame. Rectangles of the title, header, body and foot are in the client's coordinates; those of the header's parts are in the header's
/// and those of the foot's parts in the foot's, since each is a control that holds its own.</summary>
internal sealed record AnalysisLayout
{
    /// <summary>The window's side margin, which the title, the tile, the notes and the foot's first control all start at.</summary>
    internal const int Side = Spacing.Xl;

    /// <summary>The header's hero row: the tile is this square, and the notes are this tall, as the panel's pair are.</summary>
    internal const int HeroHeight = 104;

    /// <summary>The panel's content width (its 360 less 16 each side): the notes are as wide as the panel's, so a bar is as wide as there.</summary>
    internal const int NotesWidth = 328;

    /// <summary>The narrowest the words beside the tile may get before the notes give way.</summary>
    internal const int WordsMinimumWidth = 240;

    /// <summary>The foot's height: the transport's 32 px buttons with 16 above and below.</summary>
    internal const int FootHeight = 64;

    public Rectangle Title { get; init; }

    public Rectangle Header { get; init; }

    public Rectangle Body { get; init; }

    public Rectangle Foot { get; init; }

    public Rectangle Tile { get; init; }

    public Rectangle Words { get; init; }

    public Rectangle KeyName { get; init; }

    public Rectangle Bpm { get; init; }

    public Rectangle Certainty { get; init; }

    public Rectangle Length { get; init; }

    public Rectangle MixLabel { get; init; }

    public Rectangle Chips { get; init; }

    public Rectangle Notes { get; init; }

    public Rectangle Transport { get; init; }

    public Rectangle Open { get; init; }

    /// <summary>The modules, one under another, in the coordinates of what the scroll viewport holds; an empty rectangle for one that is not
    /// shown.</summary>
    public IReadOnlyList<Rectangle> Modules { get; init; } = [];

    /// <summary>How tall what the scroll viewport holds is: the modules and a margin under the last.</summary>
    public int ContentHeight { get; init; }

    /// <summary>The tile in the loading column, in the client's coordinates (the tile is a child of the window, so it moves from here to the
    /// header without being made again).</summary>
    public Rectangle LoadingTile { get; init; }

    public Rectangle Working { get; init; }

    public Rectangle Stages { get; init; }

    public Rectangle Message { get; init; }

    /// <summary><i>Cancel</i> while a song is analysed, <i>Open another file…</i> with a problem.</summary>
    public Rectangle LoadingButton { get; init; }

    /// <summary>What holds the working line, the chips, the message and the button: the smallest rectangle round them.</summary>
    public Rectangle LoadingView { get; init; }

    /// <summary>The column of the loading state is at most this wide, in logical pixels.</summary>
    internal const int ColumnMaximumWidth = 560;

    /// <summary>A problem's message wraps at this width, in logical pixels.</summary>
    internal const int MessageMaximumWidth = 480;

    /// <summary>The width of the centred column of the loading state: 560 logical pixels, or what the window leaves between its side
    /// margins.</summary>
    public static int ColumnWidth(int clientWidth, int dpi) =>
        Math.Max(0, Math.Min(Px(ColumnMaximumWidth, dpi), clientWidth - (2 * Px(Side, dpi))));

    /// <summary>The width a problem's message is wrapped to.</summary>
    public static int MessageWidth(int clientWidth, int dpi) => Math.Min(Px(MessageMaximumWidth, dpi), ColumnWidth(clientWidth, dpi));

    /// <summary>The width of a module: the viewport's, less the gutter of its scroll bar and the side margin at the left.</summary>
    public static int ModuleWidth(int clientWidth, int dpi) =>
        Math.Max(0, ScrollViewport.ContentWidthAt(Math.Max(0, clientWidth), dpi) - Px(Side, dpi));

    public static AnalysisLayout For(AnalysisLayoutInput input)
    {
        if (input.Loading is { } loading)
        {
            return ForLoading(input, loading);
        }

        int dpi = input.Dpi;
        int side = Px(Side, dpi);
        int width = Math.Max(0, input.Client.Width), height = Math.Max(0, input.Client.Height);
        var title = new Rectangle(side, Px(Spacing.L, dpi), Math.Max(0, width - (2 * side)), input.TitleLineHeight);

        int hero = Px(HeroHeight, dpi);
        Rectangle header = input.ShowHeader ? new Rectangle(0, title.Bottom + Px(Spacing.M, dpi), width, hero) : Rectangle.Empty;
        int bodyTop = input.ShowHeader ? header.Bottom + Px(Spacing.Xl, dpi) : title.Bottom + Px(Spacing.M, dpi);

        int footHeight = input.ShowFoot ? Px(FootHeight, dpi) : 0;
        var foot = new Rectangle(0, height - footHeight, width, footHeight);
        var body = new Rectangle(0, bodyTop, width, Math.Max(0, foot.Top - bodyTop));

        AnalysisLayout layout = new() { Title = title, Header = header, Body = body, Foot = foot };
        if (input.ShowHeader)
        {
            layout = layout.WithHeader(input, hero, side);
        }

        if (input.ShowHeader && input.ModuleHeights is { } heights)
        {
            layout = layout.WithModules(heights, dpi, side);
        }

        return input.ShowFoot ? layout.WithFoot(input, footHeight, side) : layout;
    }

    /// <summary>The modules one under another, 12 logical pixels apart, with 16 under the last; one with no height has no place.</summary>
    private AnalysisLayout WithModules(IReadOnlyList<int> heights, int dpi, int side)
    {
        int width = ModuleWidth(Body.Width, dpi), gap = Px(Spacing.M, dpi), y = 0;
        List<Rectangle> placed = [];
        foreach (int height in heights)
        {
            if (height <= 0)
            {
                placed.Add(Rectangle.Empty);
                continue;
            }

            y += y > 0 ? gap : 0;
            placed.Add(new Rectangle(side, y, width, height));
            y += height;
        }

        return this with { Modules = placed, ContentHeight = y > 0 ? y + Px(Spacing.L, dpi) : 0 };
    }

    /// <summary>No result to show: the tile, the song's name, then the stages and <i>Cancel</i> (or the message and <i>Open another file…</i>),
    /// one column centred in the window both ways.</summary>
    private static AnalysisLayout ForLoading(AnalysisLayoutInput input, AnalysisLoadingInput loading)
    {
        int dpi = input.Dpi;
        int width = Math.Max(0, input.Client.Width), height = Math.Max(0, input.Client.Height);
        int column = ColumnWidth(width, dpi), hero = Px(HeroHeight, dpi);
        int stack = hero + Px(Spacing.L, dpi) + loading.Title.Height + Px(Spacing.Xs, dpi)
            + (loading.Problem ? loading.Message.Height : loading.Working.Height + Px(Spacing.L, dpi) + loading.Stages.Height)
            + Px(Spacing.Xl, dpi) + loading.Button.Height;
        int y = Math.Max(Px(Spacing.L, dpi), (height - stack) / 2);
        int left = (width - column) / 2;

        Rectangle Centred(int top, Size size)
        {
            int w = Math.Min(size.Width, column);
            return new Rectangle(((width - w) / 2), top, w, size.Height);
        }

        var tile = new Rectangle((width - hero) / 2, y, hero, hero);
        var title = new Rectangle(left, tile.Bottom + Px(Spacing.L, dpi), column, loading.Title.Height);
        int next = title.Bottom + Px(Spacing.Xs, dpi);
        Rectangle working = Rectangle.Empty, stages = Rectangle.Empty, message = Rectangle.Empty;
        if (loading.Problem)
        {
            message = Centred(next, new Size(MessageWidth(width, dpi), loading.Message.Height));
            next = message.Bottom;
        }
        else
        {
            working = new Rectangle(left, next, column, loading.Working.Height);
            stages = Centred(working.Bottom + Px(Spacing.L, dpi), loading.Stages);
            next = stages.Bottom;
        }

        Rectangle button = Centred(next + Px(Spacing.Xl, dpi), loading.Button);
        Rectangle view = Hull(working, stages, message, button);
        return new AnalysisLayout
        {
            Title = title,
            LoadingTile = tile,
            Working = working,
            Stages = stages,
            Message = message,
            LoadingButton = button,
            LoadingView = view,
        };
    }

    private AnalysisLayout WithHeader(AnalysisLayoutInput input, int hero, int side)
    {
        int dpi = input.Dpi, width = Header.Width;
        int wordsLeft = side + hero + Px(Spacing.L, dpi);
        int gap = Px(Spacing.Xl, dpi);

        // The notes are the panel's width while the words beside the tile keep their minimum; short of that they shrink, to the same minimum.
        int room = Math.Max(0, width - side - gap - wordsLeft);
        int minimum = Px(WordsMinimumWidth, dpi);
        int notesWidth = Math.Clamp(room - minimum, Math.Min(minimum, Px(NotesWidth, dpi)), Px(NotesWidth, dpi));
        var notes = new Rectangle(width - side - notesWidth, 0, notesWidth, hero);
        var words = new Rectangle(wordsLeft, 0, Math.Max(0, notes.Left - gap - wordsLeft), hero);

        // The words are stacked and centred on the tile: the key's name, the facts, and the keys that mix.
        int factsHeight = Math.Max(input.Bpm.Height, Math.Max(input.Certainty.Height, input.Length.Height));
        int mixHeight = Math.Max(input.MixLabel.Height, input.Chips.Height);
        int stack = input.KeyName.Height
            + (factsHeight > 0 ? Px(Spacing.Xs, dpi) + factsHeight : 0)
            + (mixHeight > 0 ? Px(Spacing.S, dpi) + mixHeight : 0);
        int top = Math.Max(0, (hero - stack) / 2);

        var keyName = new Rectangle(words.Left, top, Math.Min(input.KeyName.Width, words.Width), input.KeyName.Height);
        int factsTop = keyName.Bottom + Px(Spacing.Xs, dpi);
        int mixTop = factsTop + factsHeight + Px(Spacing.S, dpi);

        int x = words.Left;
        Rectangle Fact(Size size)
        {
            int widthLeft = Math.Max(0, words.Right - x);
            var placed = new Rectangle(x, factsTop + ((factsHeight - size.Height) / 2), Math.Min(size.Width, widthLeft), size.Height);
            if (size.Width > 0)
            {
                x += placed.Width + Px(Spacing.L, dpi);
            }

            return placed;
        }

        Rectangle bpm = Fact(input.Bpm), certainty = Fact(input.Certainty), length = Fact(input.Length);
        var mixLabel = new Rectangle(words.Left, mixTop + ((mixHeight - input.MixLabel.Height) / 2), input.MixLabel.Width, input.MixLabel.Height);
        int chipsLeft = mixLabel.Right + (input.MixLabel.Width > 0 ? Px(Spacing.M, dpi) : 0);
        var chips = new Rectangle(
            chipsLeft, mixTop + ((mixHeight - input.Chips.Height) / 2), Math.Min(input.Chips.Width, Math.Max(0, words.Right - chipsLeft)),
            input.Chips.Height);

        return this with
        {
            Tile = new Rectangle(side, 0, hero, hero),
            Words = words,
            KeyName = keyName,
            Bpm = bpm,
            Certainty = certainty,
            Length = length,
            MixLabel = mixLabel,
            Chips = chips,
            Notes = notes,
        };
    }

    private AnalysisLayout WithFoot(AnalysisLayoutInput input, int footHeight, int side)
    {
        int width = Foot.Width;
        Rectangle Centred(int left, Size size) => new(left, (footHeight - size.Height) / 2, size.Width, size.Height);

        return this with
        {
            Transport = Centred(side, input.Transport),
            Open = Centred(width - side - input.Open.Width, input.Open),
        };
    }

    /// <summary>The smallest rectangle round the parts that are there; an empty one has no place and adds nothing.</summary>
    private static Rectangle Hull(params Rectangle[] parts)
    {
        Rectangle[] present = [.. parts.Where(part => !part.IsEmpty)];
        return present.Length == 0 ? Rectangle.Empty : present.Aggregate(Rectangle.Union);
    }

    private static int Px(int logical, int dpi) => LogicalUnits.ToDevice(logical, dpi);
}

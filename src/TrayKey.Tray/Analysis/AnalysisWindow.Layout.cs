// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Analysis;

/// <content>The layout pass. It runs on a new state, a resize and a change of DPI (and when the window is first shown), and never on a frame or a
/// tick: it measures what text decides, asks <see cref="AnalysisLayout"/> where everything goes, and applies the rectangles.</content>
internal sealed partial class AnalysisWindow
{
    private const TextFormatFlags WrapFlags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;

    // Letters with an ascender and a descender, to measure a line by; not a word anyone reads.
    private static readonly string TallestLetters = "Ag";

    /// <summary>How many times the window has been laid out: a test plays frames and checks that this did not move.</summary>
    internal int LayoutCount { get; private set; }

    private void LayOut()
    {
        if (!built)
        {
            return;       // a size set while the window is made
        }

        LayoutCount++;
        bool done = report is not null;
        bool noResult = !done && (analysing || problem is not null);
        bool hasKey = done && report!.Key is not null;

        // The title row is as tall as its font's line, measured from the font in force (it changes with the DPI) and never a constant: a row that
        // takes its height from a default cuts the descenders.
        int line = TextRenderer.MeasureText(TallestLetters, fileLabel.Font, Size.Empty, TextFormatFlags.NoPadding).Height;
        int titleLine = line + LogicalToDeviceUnits(Spacing.Xs);

        Size Wanted(Control control, bool shown) => shown ? control.GetPreferredSize(Size.Empty) : Size.Empty;
        AnalysisLoadingInput? loadingInput = noResult ? MeasureLoading(line) : null;

        // Each module works out its height for the width the layout will give it; a module that is not shown has none.
        int moduleWidth = AnalysisLayout.ModuleWidth(ClientSize.Width, DeviceDpi);
        int[]? moduleHeights = done ? [.. Modules.Select(module => module.Visible ? module.LayOut(moduleWidth, DeviceDpi) : 0)] : null;
        AnalysisLayout layout = AnalysisLayout.For(new AnalysisLayoutInput(
            ClientSize, DeviceDpi, titleLine, ShowHeader: done, ShowFoot: done,
            Wanted(keyLabel, done), Wanted(tempoLabel, done && tempoLabel.Text.Length > 0),
            Wanted(certaintyLabel, done && certaintyLabel.Text.Length > 0), Wanted(lengthLabel, done), Wanted(mixLabel, hasKey),
            Wanted(chips, hasKey), Wanted(transport, done), Wanted(openButton, done), loadingInput,
            moduleHeights));

        fileLabel.Bounds = layout.Title;
        if (noResult)
        {
            ApplyLoading(layout);
        }

        if (done)
        {
            header.Bounds = layout.Header;
            tile.Bounds = layout.Tile with { Y = layout.Header.Top + layout.Tile.Y };
            keyLabel.Bounds = layout.KeyName;
            tempoLabel.Bounds = layout.Bpm;
            certaintyLabel.Bounds = layout.Certainty;
            lengthLabel.Bounds = layout.Length;
            mixLabel.Bounds = layout.MixLabel;
            chips.Bounds = layout.Chips;
            notes.Bounds = layout.Notes;
            foot.Bounds = layout.Foot;
            transport.Bounds = layout.Transport;
            openButton.Bounds = layout.Open;

            // The modules sit on the window's own ground, a side's width in from the left; the gutter of the scroll bar is at the right.
            scroller.Bounds = layout.Body;
            foreach ((AnalysisModule module, Rectangle place) in Modules.Zip(layout.Modules))
            {
                if (!place.IsEmpty)
                {
                    module.Card.Bounds = place;
                }
            }

            modulesHost.ContentHeight = layout.ContentHeight;
            scroller.Refit();
        }
    }

    /// <summary>What text decides in the loading column: the name on one line or two, the working line, the chips wrapped to the column, and
    /// the message wrapped to its width.</summary>
    private AnalysisLoadingInput MeasureLoading(int line)
    {
        int column = AnalysisLayout.ColumnWidth(ClientSize.Width, DeviceDpi);
        int messageWidth = AnalysisLayout.MessageWidth(ClientSize.Width, DeviceDpi);
        int extra = LogicalToDeviceUnits(Spacing.Xs);
        bool problemShown = problem is not null && !analysing;

        // The name takes two lines at most; a longer one is cut with an ellipsis.
        int wrapped = TextRenderer.MeasureText(fileLabel.Text, fileLabel.Font, new Size(column, 0), WrapFlags).Height;
        var title = new Size(column, Math.Min(Math.Max(wrapped, line), 2 * line) + extra);
        var working = new Size(column, loading.Working.GetPreferredSize(Size.Empty).Height);
        Size stages = loading.Stages.GetPreferredSize(new Size(column, 0));
        int wrappedMessage = TextRenderer.MeasureText(loading.Message.Text, loading.Message.Font, new Size(messageWidth, 0), WrapFlags).Height;
        var message = new Size(messageWidth, problemShown ? wrappedMessage + extra : 0);
        Size button = (problemShown ? loading.OpenButton : loading.CancelButton).GetPreferredSize(Size.Empty);
        return new AnalysisLoadingInput(problemShown, title, working, stages, message, button);
    }

    private void ApplyLoading(AnalysisLayout layout)
    {
        tile.Bounds = layout.LoadingTile;
        loading.Bounds = layout.LoadingView;
        Point origin = layout.LoadingView.Location;

        void Place(Control control, Rectangle part)
        {
            if (!part.IsEmpty)
            {
                control.Bounds = part with { Location = part.Location - new Size(origin) };
            }
        }

        Place(loading.Working, layout.Working);
        Place(loading.Stages, layout.Stages);
        Place(loading.Message, layout.Message);
        Place(loading.CancelButton, layout.LoadingButton);
        Place(loading.OpenButton, layout.LoadingButton);
    }
}

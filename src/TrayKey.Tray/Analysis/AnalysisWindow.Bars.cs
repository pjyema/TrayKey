// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Song;
using TrayKey.Tray.Styling;
using TrayKey.Tray.Widgets;

namespace TrayKey.Tray.Analysis;

/// <summary>The bars the person chooses for the chord timeline's ruler: how many beats to a bar.
/// The first bar starts at the first beat the analysis found.</summary>
internal sealed partial class AnalysisWindow
{
    private const int FewestBeatsPerBar = 2;
    private const int MostBeatsPerBar = 9;

    /// <summary>The cell the beats box stands in: a choice box asks for a height before it is shown, so it has a fixed cell (64 by 32 logical
    /// pixels).</summary>
    private const int BeatsCellWidth = 64;

    private readonly Label beatsLabel = new() { Name = "AnalysisBeatsLabel", AutoSize = true, UseMnemonic = false };
    private readonly ChoiceBox beatsBox = new() { Name = "AnalysisBeatsPerBar", Dock = DockStyle.Fill };
    private int beatsPerBar = 4;

    internal int BeatsPerBar => beatsPerBar;

    internal ChoiceBox BeatsBox => beatsBox;

    /// <summary>The tooltip the beats box has: the reason it is disabled, or nothing.</summary>
    internal string BarsTipForTest => tips.GetToolTip(beatsBox) ?? string.Empty;

    /// <summary>The controls for the bars, which stand at the right of the Chords module's title row: the label and the box.</summary>
    private Control[] BuildBars()
    {
        for (int beats = FewestBeatsPerBar; beats <= MostBeatsPerBar; beats++)
        {
            _ = beatsBox.Items.Add(beats.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        beatsBox.SelectedIndex = beatsPerBar - FewestBeatsPerBar;
        beatsBox.SelectedIndexChanged += (_, _) => SetBeatsPerBar(FewestBeatsPerBar + beatsBox.SelectedIndex);

        // A flow centres a control that is anchored at its left only, so the label's words sit on the box's middle.
        beatsLabel.Anchor = AnchorStyles.Left;
        beatsLabel.Margin = new Padding(0, 0, Spacing.S, 0);
        var cell = new Panel
        {
            Name = "AnalysisBeatsCell",
            Size = new Size(BeatsCellWidth, AnalysisModule.TitleRowHeight),
            Margin = new Padding(0, 0, Spacing.S, 0),
        };
        cell.Controls.Add(beatsBox);
        cell.Margin = Padding.Empty;
        return [beatsLabel, cell];
    }

    private void ApplyBarsText()
    {
        beatsLabel.Text = Strings.Analysis_BeatsPerBar;
        ShowBars();
    }

    private void ApplyBarsTheme()
    {
        beatsLabel.ForeColor = palette.Text;
        beatsBox.Palette = palette;
    }

    internal void SetBeatsPerBar(int beats)
    {
        beatsPerBar = Math.Clamp(beats, FewestBeatsPerBar, MostBeatsPerBar);
        ShowBars();
    }

    /// <summary>The bars the person chose, on the timeline's ruler at once: the choice is stored and the ruler repainted, with no clock and no
    /// layout. A song with no beat has no bars, so the box says why it does nothing.</summary>
    private void ShowBars()
    {
        bool hasBars = report is null || report.BeatSeconds.Count >= 2;       // with no report the controls are hidden anyway
        timeline.SetBars(report is null ? [] : BarGrid.Downbeats(report.BeatSeconds, beatsPerBar));
        beatsBox.Enabled = hasBars;
        tips.SetToolTip(beatsBox, hasBars ? string.Empty : Strings.Analysis_NoBeats);
    }
}

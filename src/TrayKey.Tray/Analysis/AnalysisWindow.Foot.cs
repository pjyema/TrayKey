// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Widgets;

namespace TrayKey.Tray.Analysis;

/// <content>The foot, outside what scrolls: the player at the left, and what the window does as a whole at the right. It stands on the palette's
/// surface, with an edge along its top like the settings window's, so a button that works on the whole song is never below the fold.</content>
internal sealed partial class AnalysisWindow
{
    private readonly Panel foot = new() { Name = "AnalysisFoot", AccessibleRole = AccessibleRole.Grouping };
    private readonly FluentButton openButton = new() { Name = "AnalysisOpenAnother" };
    private readonly ToolTip tips = new();

    private void BuildFoot()
    {
        openButton.Click += (_, _) => OpenAnotherRequested?.Invoke(this, EventArgs.Empty);
        foot.Paint += (_, e) => PaintFootEdge(e.Graphics);
        foot.Controls.AddRange([transport, openButton]);
        Controls.Add(foot);
    }

    private void ApplyFootText()
    {
        foot.AccessibleName = Strings.Analysis_FootName;
        openButton.Text = Strings.Analysis_OpenAnother;
        tips.SetToolTip(openButton, Strings.Analysis_OpenTip);
        tips.SetToolTip(transport.BackButton, Strings.Analysis_Back5Tip);
        tips.SetToolTip(transport.PlayPauseButton, Strings.Analysis_PlayTip);
        tips.SetToolTip(transport.ForwardButton, Strings.Analysis_Forward5Tip);
        tips.SetToolTip(transport.VolumeSlider, Strings.Analysis_VolumeTip);
        tips.SetToolTip(transport.MuteButton, transport.MuteButton.AccessibleName ?? string.Empty);
    }

    /// <summary>The foot's line along its top, in the card outline's colour.</summary>
    private void PaintFootEdge(Graphics graphics)
    {
        using var brush = new SolidBrush(palette.CardStroke);
        graphics.FillRectangle(brush, 0, 0, foot.Width, Card.StrokeAt(DeviceDpi));
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Drawing2D;
using TrayKey.Core.Song;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Analysis;

/// <content>A chord the app is unsure of (<see cref="ChordSegment.Unsure"/>) is drawn with a dashed frame on its usual fill: the dash survives
/// high contrast, where every block has the one fill. A fainter fill was tried and dropped, since on the dark palette it left two chords' names
/// under 4.5:1. A stretch with no chord is not a chord to be unsure of.</content>
internal sealed partial class ChordTimeline
{
    /// <summary>How far inside the block's edge the dashed frame runs, in logical pixels: clear of the selection's border and of the bar along the
    /// sounding block's foot (<see cref="LogicalSoundingHeight"/> high, starting <see cref="LogicalSelectionClearance"/> in), so it shows when
    /// selected.</summary>
    internal const int LogicalUnsureInset = LogicalSelectionClearance + LogicalSoundingHeight + 1;

    private const int LogicalUnsureDash = 3;

    private int unsureCount;

    /// <summary>How many chords are drawn unsure: the window shows its explaining line only when there is one.</summary>
    internal int UnsureCount => unsureCount;

    /// <summary>Whether chord <paramref name="index"/> is drawn, spoken and tipped as unsure.</summary>
    internal bool IsUnsure(int index) => segments[index] is { Chord: not null, Unsure: true };

    private void CountUnsure() => unsureCount = Enumerable.Range(0, segments.Count).Count(IsUnsure);

    /// <summary>The frame of an unsure block: 1 logical pixel, dashes as long as their gaps, in the colour its name has on the fill.</summary>
    private void PaintUnsureFrame(Graphics g, Rectangle block, Color fill)
    {
        int inset = LogicalToDeviceUnits(LogicalUnsureInset);
        if (block.Width <= 2 * (inset + 2))
        {
            return;       // too narrow for a frame to be told from the block's own edge
        }

        float width = Math.Max(1, LogicalToDeviceUnits(1));
        float dash = LogicalToDeviceUnits(LogicalUnsureDash) / width;
        using var pen = new Pen(ChordColours.NameOn(fill), width) { DashStyle = DashStyle.Custom, DashPattern = [dash, dash] };
        g.DrawRectangle(pen, block.X + inset, block.Y + inset, block.Width - 1 - (2 * inset), block.Height - 1 - (2 * inset));
    }
}

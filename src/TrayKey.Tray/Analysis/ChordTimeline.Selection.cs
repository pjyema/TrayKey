// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Analysis;

/// <content>The selected block's border: one rule for every block. A square ring in the palette's text colour along the block's edge, and a hair
/// of the surface colour just inside it, so that the ring is read against the surface, not against whatever fill it sits on (no one colour reaches
/// 3:1 on all twenty-four chord fills). The sounding bar and the unsure frame start inside both, so that neither covers any of it.</content>
internal sealed partial class ChordTimeline
{
    internal const int LogicalSelectionRing = 2;
    internal const int LogicalSelectionKeyline = 1;

    /// <summary>How far inside a block's edge the sounding bar and the unsure frame start, in logical pixels: clear of the ring and its
    /// keyline.</summary>
    internal const int LogicalSelectionClearance = LogicalSelectionRing + LogicalSelectionKeyline;

    /// <summary>The strips of the ring (outermost <paramref name="ring"/> pixels of <paramref name="block"/>) and of the keyline just inside it, in
    /// device pixels, none over another: every pixel exact whatever the DPI.</summary>
    internal static (Rectangle[] Ring, Rectangle[] Keyline) SelectionStrips(Rectangle block, int ring, int keyline)
    {
        Rectangle inner = Rectangle.Inflate(block, -ring, -ring);
        return (WaveformStrip.Edges(block, ring), inner.Width > 0 && inner.Height > 0 ? WaveformStrip.Edges(inner, keyline) : []);
    }

    private void PaintSelection(Graphics g, Rectangle block)
    {
        (Rectangle[] ring, Rectangle[] keyline) = SelectionStrips(
            block, Math.Max(1, LogicalToDeviceUnits(LogicalSelectionRing)), Math.Max(1, LogicalToDeviceUnits(LogicalSelectionKeyline)));
        using (var keylineBrush = new SolidBrush(ChordColours.KeylineOn(palette)))
        {
            g.FillRectangles(keylineBrush, keyline);
        }

        using var ringBrush = new SolidBrush(ChordColours.SelectionOn(palette));
        g.FillRectangles(ringBrush, ring);
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Preferences;

/// <summary>What the settings window scrolls: section headers and the cards under them, one under another. A card is as wide as the stack less
/// 24 logical pixels at the left and 8 at the right (the scroll bar's gutter is the viewport's, beside these), a header has 24 above it
/// (none above the first) and 8 below, and there are 16 at the top and the bottom. It lays itself out from the width it is given, so a
/// header that wraps in a longer language takes the room it needs, and says how tall it is for that width.</summary>
internal sealed class SectionStack : Control
{
    internal const int LogicalLeft = Spacing.Xl;
    internal const int LogicalRight = Spacing.S;
    internal const int LogicalAboveHeader = Spacing.Xl;
    internal const int LogicalBelowHeader = Spacing.S;
    internal const int LogicalEnds = Spacing.L;

    public SectionStack() => TabStop = false;

    /// <summary>How wide a card or a header is in a stack <paramref name="width"/> wide, at <paramref name="dpi"/>.</summary>
    internal static int CardWidthAt(int width, int dpi) =>
        Math.Max(0, width - LogicalUnits.ToDevice(LogicalLeft, dpi) - LogicalUnits.ToDevice(LogicalRight, dpi));

    private Size Place(int width, bool apply)
    {
        int dpi = DeviceDpi;
        int left = LogicalUnits.ToDevice(LogicalLeft, dpi);
        int cardWidth = CardWidthAt(width, dpi);
        int y = LogicalUnits.ToDevice(LogicalEnds, dpi);
        bool first = true;
        foreach (Control child in Controls)
        {
            if (child is Label header)
            {
                y += first ? 0 : LogicalUnits.ToDevice(LogicalAboveHeader, dpi);
                header.MaximumSize = new Size(cardWidth, 0);
                Size size = header.GetPreferredSize(new Size(cardWidth, 0));
                if (apply)
                {
                    header.SetBounds(left, y, size.Width, size.Height);
                }

                y += size.Height + LogicalUnits.ToDevice(LogicalBelowHeader, dpi);
            }
            else
            {
                int height = child.GetPreferredSize(new Size(cardWidth, 0)).Height;
                if (apply)
                {
                    child.SetBounds(left, y, cardWidth, height);
                }

                y += height;
            }

            first = false;
        }

        return new Size(width, y + LogicalUnits.ToDevice(LogicalEnds, dpi));
    }

    public override Size GetPreferredSize(Size proposedSize) => Place(proposedSize.Width > 0 ? proposedSize.Width : Width, apply: false);

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        _ = Place(Width, apply: true);
    }
}

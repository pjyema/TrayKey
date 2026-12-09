// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Drawing2D;

namespace TrayKey.Tray.Styling;

/// <summary>A key code laid out on a baseline: the paths to fill, and the accidental to fill and stroke. Everything is a path, so
/// every part is antialiased alike and scales exactly with the size it was composed at.</summary>
internal sealed class KeyGlyphRun(GraphicsPath solid, GraphicsPath accidental, float strokeWidth, float capTop) : IDisposable
{
    public GraphicsPath Solid { get; } = solid;

    public GraphicsPath Accidental { get; } = accidental;

    public float StrokeWidth { get; } = strokeWidth;

    /// <summary>Where the capital letters end, relative to <see cref="Baseline"/>, so negative: the same wherever the run is moved.</summary>
    public float CapTop { get; } = capTop;

    /// <summary>Where the letters stand: 0 as composed, and wherever <see cref="Offset"/> moved it.</summary>
    public float Baseline { get; private set; }

    /// <summary>The ink of everything drawn, the stroke included.</summary>
    public RectangleF Ink
    {
        get
        {
            bool hasSolid = Solid.PointCount > 0;
            bool hasAccidental = Accidental.PointCount > 0;
            RectangleF accidentalInk =
                hasAccidental ? RectangleF.Inflate(Accidental.GetBounds(), StrokeWidth / 2, StrokeWidth / 2) : RectangleF.Empty;
            return hasSolid && hasAccidental ? RectangleF.Union(Solid.GetBounds(), accidentalInk)
                : hasSolid ? Solid.GetBounds()
                : accidentalInk;
        }
    }

    public void Offset(float dx, float dy)
    {
        using var move = new Matrix();
        move.Translate(dx, dy);
        Solid.Transform(move);
        Accidental.Transform(move);
        Baseline += dy;
    }

    public void Draw(Graphics graphics, Color colour)
    {
        using var brush = new SolidBrush(colour);
        graphics.FillPath(brush, Solid);
        if (Accidental.PointCount == 0)
        {
            return;
        }

        graphics.FillPath(brush, Accidental);
        using var stroke = new Pen(colour, StrokeWidth) { LineJoin = LineJoin.Round };
        graphics.DrawPath(stroke, Accidental);
    }

    public void Dispose()
    {
        Solid.Dispose();
        Accidental.Dispose();
    }
}

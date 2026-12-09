// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>
/// How far the light may turn before a pixel of the tile can show it: a frame that turned less than that from the one on screen need not be drawn.
/// </summary>
public class TileLightVisibleTurnTests
{
    private static readonly Color[] Wheel = [.. Enumerable.Range(0, MusicalKey.Count).Select(i => CamelotBadge.ColourOf(MusicalKey.FromIndex(i)))];

    private const int Size = 144;

    /// <summary>The colour of a pixel of the gradient: along the axis, the tint, the fill in the middle, the shade (what the tile's brush
    /// does).</summary>
    private static double[] GradientAt(Color tint, Color fill, Color shade, PointF from, PointF to, float x, float y)
    {
        double axisX = to.X - from.X;
        double axisY = to.Y - from.Y;
        double t = Math.Clamp((((x - from.X) * axisX) + ((y - from.Y) * axisY)) / ((axisX * axisX) + (axisY * axisY)), 0, 1);
        (Color a, Color b, double u) = t < 0.5 ? (tint, fill, t * 2) : (fill, shade, (t - 0.5) * 2);
        return [a.R + ((b.R - a.R) * u), a.G + ((b.G - a.G) * u), a.B + ((b.B - a.B) * u)];
    }

    [Fact]
    public void ATurnOfVisibleTurn_MovesNoPixelByMoreThanHalfALevel()
    {
        double worst = 0;
        foreach (Color fill in Wheel)
        {
            foreach (double searching in new[] { 0.0, 1.0 })
            {
                (Color tint, Color shade) = TileLight.Stops(fill, searching, 1);
                double turn = TileLight.VisibleTurn(tint, fill, shade);
                for (double angle = 0; angle < Math.PI * 2; angle += 0.37)
                {
                    (PointF from, PointF to) = TileLight.Axis(angle, Size);
                    (PointF from2, PointF to2) = TileLight.Axis(angle + turn, Size);
                    for (float y = 0; y < Size; y += 3)
                    {
                        for (float x = 0; x < Size; x += 3)
                        {
                            double[] before = GradientAt(tint, fill, shade, from, to, x, y);
                            double[] after = GradientAt(tint, fill, shade, from2, to2, x, y);
                            worst = Math.Max(worst, Enumerable.Range(0, 3).Max(c => Math.Abs(after[c] - before[c])));
                        }
                    }
                }
            }
        }

        Assert.True(worst <= 0.5 + 1e-6, $"a turn of VisibleTurn moves a pixel by {worst:0.000} levels");
    }

    [Fact]
    public void ATurnTwiceVisibleTurn_CanMoveAPixelByAWholeLevel()
    {
        // the bound is tight enough to be worth having: twice the turn shows
        (Color tint, Color shade) = TileLight.Stops(Wheel[5], 0, 1);
        double turn = TileLight.VisibleTurn(tint, Wheel[5], shade) * 2;
        double biggest = 0;
        for (double angle = 0; angle < Math.PI * 2; angle += 0.05)
        {
            (PointF from, PointF to) = TileLight.Axis(angle, Size);
            (PointF from2, PointF to2) = TileLight.Axis(angle + turn, Size);
            for (float y = 0; y < Size; y += 2)
            {
                for (float x = 0; x < Size; x += 2)
                {
                    double[] before = GradientAt(tint, Wheel[5], shade, from, to, x, y);
                    double[] after = GradientAt(tint, Wheel[5], shade, from2, to2, x, y);
                    biggest = Math.Max(biggest, Enumerable.Range(0, 3).Max(c => Math.Abs(after[c] - before[c])));
                }
            }
        }

        Assert.True(biggest > 0.75, $"twice the turn moves a pixel by only {biggest:0.00} levels");
    }

    [Fact]
    public void AColourWithNoLight_NeverNeedsAFrameForTheTurn()
    {
        Color fill = Wheel[0];

        Assert.Equal(double.PositiveInfinity, TileLight.VisibleTurn(fill, fill, fill));
    }

    [Fact]
    public void TheMoreTheLightChangesTheColour_TheLessItMayTurn()
    {
        Color fill = Wheel[7];
        (Color softTint, Color softShade) = TileLight.Stops(fill, 0, 0.3);
        (Color tint, Color shade) = TileLight.Stops(fill, 1, 1);

        Assert.True(TileLight.VisibleTurn(softTint, fill, softShade) > TileLight.VisibleTurn(tint, fill, shade));
    }

    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(0.00833, 0.004165)]
    [InlineData(0.0166667, 0.00833335)]
    [InlineData(0.032, 0.016)]
    [InlineData(0.05, 0.025)]
    [InlineData(0.5, 0.025)]
    [InlineData(-1.0, 0.0)]
    public void FrameLead_IsHalfAFrame_AtMost25ms(double periodSeconds, double expected)
    {
        Assert.Equal(expected, TileLight.FrameLead(periodSeconds), precision: 9);
    }
}

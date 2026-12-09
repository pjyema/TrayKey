// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>
/// The maths of the key tile's light: where its two ends are, how fast it turns, how long the glow lasts, and that it never costs
/// the code its readability. No window and no drawing.
/// </summary>
public class TileLightTests
{
    private static readonly Color[] Wheel = [.. Enumerable.Range(0, MusicalKey.Count).Select(i => CamelotBadge.ColourOf(MusicalKey.FromIndex(i)))];

    private static readonly Color[] WheelAndIdle = [.. Wheel, CamelotBadge.IdleColour];

    /// <summary>How far, 0-1, a stop has moved from the fill toward white or black: the largest share over the three channels.</summary>
    private static double Moved(Color fill, Color stop)
    {
        static double Channel(int from, int to) =>
            to > from ? (to - from) / (255.0 - from) : to < from ? (from - to) / (double)from : 0;

        return Math.Max(Channel(fill.R, stop.R), Math.Max(Channel(fill.G, stop.G), Channel(fill.B, stop.B)));
    }

    [Fact]
    public void AtNoMotion_TheLightIsTheKeysOwnColour()
    {
        foreach (Color fill in WheelAndIdle)
        {
            foreach (double searching in new[] { 0, 0.5, 1 })
            {
                Assert.Equal((fill, fill), TileLight.Stops(fill, searching, motion: 0));
            }
        }
    }

    [Fact]
    public void TheLightNeverCostsTheCodeItsReadability()
    {
        foreach (Color fill in WheelAndIdle)
        {
            Color code = CamelotBadge.TextColourOn(fill);
            double floor = Math.Min(4.5, ColourMath.Contrast(fill, code));
            foreach (double searching in new[] { 0, 0.5, 1 })
            {
                foreach (double motion in new[] { 0, 0.5, 1 })
                {
                    (Color tint, Color shade) = TileLight.Stops(fill, searching, motion);

                    Assert.True(ColourMath.Contrast(tint, code) >= floor - 1e-9,
                        $"tint of {fill} ({searching}, {motion}): {ColourMath.Contrast(tint, code):0.00}:1, needs {floor:0.00}");
                    Assert.True(ColourMath.Contrast(shade, code) >= floor - 1e-9,
                        $"shade of {fill} ({searching}, {motion}): {ColourMath.Contrast(shade, code):0.00}:1, needs {floor:0.00}");
                }
            }
        }
    }

    [Fact]
    public void EveryKeysLightVisiblyMoves()
    {
        foreach (Color fill in Wheel)
        {
            (Color tint, Color shade) = TileLight.Stops(fill, searching: 0, motion: 1);

            double best = Math.Max(Moved(fill, tint), Moved(fill, shade));

            Assert.True(best >= 0.08, $"{fill}: the light moves at most {best:P0} from the key's colour");
        }
    }

    [Fact]
    public void TheLightTurnsOnceIn20Seconds_Playing_AndIn6_Searching()
    {
        Assert.Equal(2 * Math.PI / 20, TileLight.TurnRate(0), 1e-9);
        Assert.Equal(2 * Math.PI / 6, TileLight.TurnRate(1), 1e-9);

        double previous = TileLight.TurnRate(0);
        for (int step = 1; step <= 10; step++)
        {
            double rate = TileLight.TurnRate(step / 10.0);

            Assert.True(rate > previous, $"the turn quickens as the search does: {previous} then {rate}");
            previous = rate;
        }
    }

    [Fact]
    public void TheAxisSpansTheWholeTile()
    {
        const int Size = 144;
        for (int step = 0; step < 8; step++)
        {
            double angle = step * Math.PI / 4;

            (PointF from, PointF to) = TileLight.Axis(angle, Size);

            Assert.Equal(1.5 * Size, Math.Sqrt(Math.Pow(to.X - from.X, 2) + Math.Pow(to.Y - from.Y, 2)), 0.01);
            Assert.Equal((Size - 1) / 2.0, (from.X + to.X) / 2, 0.01);
            Assert.Equal((Size - 1) / 2.0, (from.Y + to.Y) / 2, 0.01);
        }
    }

    [Fact]
    public void TheGlowStartsAt170_AndIsGoneAfter1200Milliseconds()
    {
        Assert.Equal(170, TileLight.Glow(0));

        int previous = TileLight.Glow(0);
        for (double seconds = 0.05; seconds < TileLight.GlowEnds; seconds += 0.05)
        {
            int now = TileLight.Glow(seconds);

            Assert.True(now < previous, $"the glow fades: {previous} then {now} at {seconds:0.00} s");
            previous = now;
        }

        Assert.Equal(0, TileLight.Glow(1.2));
        Assert.Equal(0, TileLight.Glow(5));
        Assert.Equal(0, TileLight.Glow(double.PositiveInfinity));
    }
}

/// <summary>
/// The light that follows the music: the shape of the glow on a beat and on a peak, how the energy and the beat's stability scale it, and
/// that it is subtle enough never to flash by WCAG's own definition. No window and no drawing.
/// </summary>
public class TilePulseLightTests
{
    private static readonly Color[] Wheel = [.. Enumerable.Range(0, MusicalKey.Count).Select(i => CamelotBadge.ColourOf(MusicalKey.FromIndex(i)))];

    private const double Period128 = 60.0 / 128;

    [Fact]
    public void ThePulse_IsBrightestAtTheBeat_FallsOffInAQuarterOfAPeriod_AndIsGoneBeforeTheNext()
    {
        int peak = TileLight.Pulse(0, Period128, 1);

        Assert.Equal(TileLight.PulseAlpha, peak);
        Assert.Equal(TileLight.PulseAlpha * Math.Exp(-1), TileLight.Pulse(0.25 * Period128, Period128, 1), 1.0);       // one time constant: 37 %
        Assert.Equal(0, TileLight.Pulse(0.8 * Period128, Period128, 1));
        Assert.Equal(0, TileLight.Pulse(Period128, Period128, 1));                                                      // gone before the next beat
        for (double t = 0; t < 0.8 * Period128; t += 0.01)
        {
            Assert.True(TileLight.Pulse(t + 0.01, Period128, 1) <= TileLight.Pulse(t, Period128, 1), $"it only falls ({t:0.00} s)");
        }
    }

    [Fact]
    public void BeforeTheBeat_ThereIsNoGlow_AndNoHeightIsNoGlow()
    {
        Assert.Equal(0, TileLight.Pulse(-0.01, Period128, 1));
        Assert.Equal(0, TileLight.Pulse(0, Period128, 0));
        Assert.Equal(0, TileLight.Peak(-0.01, 1));
        Assert.Equal(0, TileLight.Peak(0, 0));
    }

    [Theory]
    [InlineData(0.5)]                               // 120 BPM
    [InlineData(60.0 / 174)]
    [InlineData(60.0 / 90)]
    public void TheGlow_ScalesWithTheBeatsPeriod_SoItIsGoneBeforeTheNextAtAnyTempo(double period)
    {
        Assert.Equal(0, TileLight.Pulse(period, period, 1));
        Assert.True(TileLight.Pulse(0.1 * period, period, 1) > 0);
    }

    [Fact]
    public void AHeightScalesTheGlow_Linearly()
    {
        Assert.Equal(TileLight.PulseAlpha / 2.0, TileLight.Pulse(0, Period128, 0.5), 1.0);
        Assert.Equal(TileLight.PulseAlpha, TileLight.Pulse(0, Period128, 3));                                          // and never over its strength
    }

    [Fact]
    public void ThePeak_JumpsAtOnce_AndFallsAwayInAboutAFifthOfASecond()
    {
        Assert.Equal(TileLight.PeakAlpha, TileLight.Peak(0, 1));
        Assert.True(TileLight.Peak(0.1, 1) < TileLight.PeakAlpha / 2);
        Assert.Equal(0, TileLight.Peak(TileLight.PeakEnds, 1));
        Assert.Equal(0, TileLight.Peak(1, 1));
    }

    [Theory]
    [InlineData(0.0, 0.5)]
    [InlineData(0.5, 0.75)]
    [InlineData(1.0, 1.0)]
    [InlineData(-1.0, 0.5)]
    [InlineData(2.0, 1.0)]
    public void TheEnergy_RunsTheLightFromHalfItsStrengthToFull(double energy, double strength)
    {
        Assert.Equal(strength, TileLight.EnergyStrength(energy), 9);
    }

    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(0.1, 0.0)]                          // the replay's fade: under 0.1 the pulse is not sure
    [InlineData(0.15, 0.5)]
    [InlineData(0.2, 1.0)]
    [InlineData(0.9, 1.0)]
    public void TheBeatsStability_FadesThePulseOutUnderTheReplaysThreshold(double stability, double strength)
    {
        Assert.Equal(strength, TileLight.PulseStrength(stability), 9);
    }

    [Fact]
    public void ASubtlePulse_NeverChangesAnyKeysRelativeLuminanceByTenPercent_SoItNeverFlashesByWcagsDefinition()
    {
        double worst = 0;
        string which = string.Empty;
        foreach (Color fill in Wheel.Append(CamelotBadge.IdleColour))
        {
            Color glow = TileLight.Stops(fill, 0, 1).Tint;
            // the middle of the glow at its peak, over the plain fill
            Color brightest = ColourMath.Mix(fill, glow, TileLight.PulseAlpha / 255.0);
            double change = ColourMath.Luminance(brightest) - ColourMath.Luminance(fill);
            if (change > worst)
            {
                (worst, which) = (change, fill.ToString());
            }
        }

        Assert.True(worst < 0.10, $"{which} changes by {worst:0.000}");
    }

    [Fact]
    public void ThePulseIsDimmerThanTheSettleGlow_AndAPeakIsNoMore()
    {
        Assert.True(TileLight.PulseAlpha < TileLight.GlowAlpha);
        Assert.True(TileLight.PeakAlpha <= TileLight.PulseAlpha);
    }

    [Fact]
    public void TheFlashes_AreNeverCloserThanAThirdOfASecond_SoNeverMoreThanThreeInASecond()
    {
        Assert.Equal(1.0 / 3, TileLight.MinimumFlashGapSeconds, 9);
    }
}

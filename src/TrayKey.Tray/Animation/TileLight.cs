// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Animation;

/// <summary>The maths of the key tile's light: a soft gradient that turns across the tile's fixed rounded square while music plays, and a glow when
/// a key settles. All numbers and no drawing, so every promise it makes is a test. The tile never changes its outline (the code fills 86 %
/// of its width, so no shape that moves inside it can hold the code); motion is light instead: a lighter tint, the key's own colour and a
/// darker shade along an axis that turns, kept from costing the code its contrast.</summary>
internal static class TileLight
{
    /// <summary>Seconds the light takes to turn once while the music plays and the key is settled: slow enough to be calm.</summary>
    internal const double PlayingTurnSeconds = 20;

    /// <summary>Seconds it takes while the key is still being found: quick enough to read as "working on it".</summary>
    internal const double SearchingTurnSeconds = 6;

    /// <summary>How far toward white the tint goes at full motion (a share of the way).</summary>
    internal const double Tint = 0.20;

    internal const double SearchingTint = 0.06;

    /// <summary>How far toward black the shade goes at full motion.</summary>
    internal const double Shade = 0.16;

    internal const double SearchingShade = 0.04;

    /// <summary>The gradient's axis reaches this share of the tile's side either side of the centre: longer than half the tile's diagonal
    /// (0.707), so every pixel of the tile lies between its two ends and the brush never has to repeat.</summary>
    internal const double AxisShare = 0.75;

    /// <summary>The glow's opacity at the moment a key settles, of 255.</summary>
    internal const int GlowAlpha = 170;

    internal const double GlowSeconds = 0.35;

    /// <summary>After this many seconds the glow is gone, whatever is left of the curve (it has fallen to 3 % of its start by then).</summary>
    internal const double GlowEnds = 1.2;

    /// <summary>The radius of the glow's circle as a share of the tile's side: wider than the tile, so it fills the corners.</summary>
    internal const double GlowRadiusShare = 0.95;

    /// <summary>The glow of a beat at its brightest, of 255: under the settle glow's <see cref="GlowAlpha"/>, and low enough that the middle of the
    /// glow, at its peak, changes no key colour's relative luminance by 0.10 or more, so by WCAG's definition it is not a flash (tested on
    /// every wheel colour).</summary>
    internal const int PulseAlpha = 130;

    /// <summary>The glow of a peak at its brightest, of 255: a loud hit stands out no more than a beat does.</summary>
    internal const int PeakAlpha = 130;

    /// <summary>The time constant of a beat's glow, as a share of the beat's period: it has fallen to 37 % a quarter of a period after the
    /// beat.</summary>
    internal const double PulseDecayShare = 0.25;

    /// <summary>A beat's glow is gone at this share of the period, whatever is left of the curve (it has fallen to 4 % by then), so it is
    /// dark before the next beat.</summary>
    internal const double PulseEndShare = 0.8;

    internal const double PeakSeconds = 0.07;

    internal const double PeakEnds = 0.2;

    /// <summary>The least time between two flashes of the light, a beat's or a peak's: three a second at the most (WCAG 2.3.1), so above 180 BPM it
    /// flashes on every other beat.</summary>
    internal const double MinimumFlashGapSeconds = 1.0 / 3;

    /// <summary>How far ahead of its frame the light is drawn, in seconds: half a frame, so the frame nearest a beat is the one that draws its
    /// peak. A frame is as long as the view's own steps have been lately (<paramref name="periodSeconds"/>: 32 ms on the old timer, 8 on a
    /// 120 Hz display), and never more than 50 ms, so a stall does not throw the light ahead. The beats are known before they are heard: a
    /// loopback packet is stamped with the time it will play, about 42 ms ahead of its arrival.</summary>
    internal static double FrameLead(double periodSeconds) => 0.5 * Math.Clamp(periodSeconds, 0, 0.05);

    /// <summary>The stability under which the pulse is not sure enough to show (the beats expected a period ahead were more often wrong
    /// than right there), and the one it is full from.</summary>
    internal const double PulseFadeBelow = 0.1;

    internal const double PulseFullFrom = 0.2;

    /// <summary>The glow's opacity (of 255) <paramref name="sinceBeat"/> seconds after a beat of a pulse <paramref name="period"/> seconds long:
    /// <see cref="PulseAlpha"/> times <paramref name="height"/> (0 to 1: the stability and
    /// the energy), falling away with the period, none before the beat and none from <see cref="PulseEndShare"/> of a period on.</summary>
    internal static int Pulse(double sinceBeat, double period, double height) =>
        sinceBeat < 0 || period <= 0 || sinceBeat >= PulseEndShare * period
            ? 0
            : (int)Math.Round(PulseAlpha * Math.Clamp(height, 0, 1) * Math.Exp(-sinceBeat / (PulseDecayShare * period)));

    /// <summary>The glow's opacity <paramref name="sinceHit"/> seconds after a peak that stood out by <paramref name="height"/> (0 to 1):
    /// it jumps at once and falls away over about a fifth of a second.</summary>
    internal static int Peak(double sinceHit, double height) =>
        sinceHit < 0 || sinceHit >= PeakEnds ? 0 : (int)Math.Round(PeakAlpha * Math.Clamp(height, 0, 1) * Math.Exp(-sinceHit / PeakSeconds));

    /// <summary>How much of its strength the light has at this energy (0 to 1): half in the quietest part of the recent music, all of it
    /// in the loudest.</summary>
    internal static double EnergyStrength(double energy) => 0.5 + (0.5 * Math.Clamp(energy, 0, 1));

    /// <summary>How much of the pulse shows at this stability: none under <see cref="PulseFadeBelow"/>, all of it from
    /// <see cref="PulseFullFrom"/>, a ramp between.</summary>
    internal static double PulseStrength(double stability) => Math.Clamp((stability - PulseFadeBelow) / (PulseFullFrom - PulseFadeBelow), 0, 1);

    /// <summary>Radians a second the light turns: the two speeds mixed as speeds, so the turn is never faster than either and there is no
    /// jump when the search ends. <paramref name="searching"/> is 0 (settled) to 1 (finding the key).</summary>
    internal static double TurnRate(double searching) =>
        2 * Math.PI * ((1 / PlayingTurnSeconds) + (((1 / SearchingTurnSeconds) - (1 / PlayingTurnSeconds)) * searching));

    /// <summary>The light at the two ends of the axis: a tint and a shade of the key's colour (<paramref name="fill"/>, as the plain tile has it).
    /// At <paramref name="motion"/> 0 both are the colour itself,
    /// so a still tile is the plain badge; <paramref name="searching"/> (0 settled to 1 finding the key) strengthens the light. Each end
    /// is held to the contrast the code has with the plain fill (at most 4.5:1) by moving it back toward the fill in twentieths: on a
    /// colour whose code is white the tint has little room, and the shade does the moving.</summary>
    internal static (Color Tint, Color Shade) Stops(Color fill, double searching, double motion)
    {
        Color code = CamelotBadge.TextColourOn(fill);
        double floor = Math.Min(4.5, ColourMath.Contrast(fill, code));
        Color tint = ColourMath.Mix(fill, Color.White, (Tint + (SearchingTint * searching)) * motion);
        Color shade = ColourMath.Mix(fill, Color.Black, (Shade + (SearchingShade * searching)) * motion);
        return (Keep(tint, fill, code, floor), Keep(shade, fill, code, floor));
    }

    /// <summary>How far the light may turn (radians) before a pixel of the tile can differ from where it was by half a level of colour in
    /// any channel: a frame that turned less than this from the last one drawn looks the same, so it need not be drawn. The gradient
    /// changes fastest at the tile's corner, which lies <c>(√2 / 2)</c> of a side from the centre, while the axis reaches
    /// <see cref="AxisShare"/> of a side either way, so a turn of one radian moves the colour there by <c>(√2 / 2) / AxisShare</c> times
    /// the largest channel difference between neighbouring stops.</summary>
    internal static double VisibleTurn(Color tint, Color fill, Color shade)
    {
        int delta = 0;
        foreach (Color stop in new[] { tint, shade })
        {
            delta = Math.Max(delta, Math.Max(Math.Abs(stop.R - fill.R), Math.Max(Math.Abs(stop.G - fill.G), Math.Abs(stop.B - fill.B))));
        }

        return delta == 0 ? double.PositiveInfinity : 0.5 / (CornerReachShare / AxisShare * delta);
    }

    /// <summary>The tile's corner from its centre, as a share of its side: half the diagonal.</summary>
    private const double CornerReachShare = 0.7071067811865476;

    /// <summary>The two ends of the gradient's axis when the light has turned <paramref name="angle"/> radians, for a tile
    /// <paramref name="size"/> pixels on a side.</summary>
    internal static (PointF From, PointF To) Axis(double angle, int size)
    {
        double centre = (size - 1) / 2.0;
        double reach = AxisShare * size;
        var offset = new PointF((float)(Math.Cos(angle) * reach), (float)(Math.Sin(angle) * reach));
        return (new PointF((float)centre - offset.X, (float)centre - offset.Y), new PointF((float)centre + offset.X, (float)centre + offset.Y));
    }

    /// <summary>The glow's opacity (of 255) <paramref name="sinceSettle"/> seconds after a key settled: <see cref="GlowAlpha"/>, falling
    /// away, and 0 from <see cref="GlowEnds"/> on.</summary>
    internal static int Glow(double sinceSettle) =>
        sinceSettle >= GlowEnds ? 0 : (int)Math.Round(GlowAlpha * Math.Exp(-Math.Max(0, sinceSettle) / GlowSeconds));

    private static Color Keep(Color stop, Color fill, Color code, double floor)
    {
        for (int step = 0; step < 20; step++)
        {
            Color candidate = ColourMath.Mix(stop, fill, step / 20.0);
            if (ColourMath.Contrast(candidate, code) >= floor)
            {
                return candidate;
            }
        }

        return fill;
    }
}

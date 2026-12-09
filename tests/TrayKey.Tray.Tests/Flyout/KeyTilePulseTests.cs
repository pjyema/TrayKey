// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>
/// The key tile's light that follows the music: on a fake clock and a pulse that is told it is 128 BPM, the glow is brightest on the frame
/// nearest each beat and gone before the next, there is none when the beat is not sure, it flashes at most three times a second at any
/// tempo, it is held back by the person's delay, and with nothing to follow (the setting off, motion off) the tile is today's, to the pixel.
/// </summary>
public partial class KeyTileTests
{
    private const long TicksPerSecond = TimeSpan.TicksPerSecond;
    private const long CaptureBase = 500 * TicksPerSecond;
    private static readonly double[] FrameLengthValues = [0.032, 0.0166667, 0.0083333];       // the old timer's pace, 60 and 120 frames a second

    /// <summary>The frame lengths every fact about the light is held to: it follows the music, not the display's rate.</summary>
    public static TheoryData<double> FrameLengths => [.. FrameLengthValues];

    public static TheoryData<double, double> TemposAtEachFrameLength
    {
        get
        {
            var data = new TheoryData<double, double>();
            foreach (double bpm in new[] { 90.0, 128, 174, 190, 240 })
            {
                foreach (double frameSeconds in FrameLengthValues)
                {
                    data.Add(bpm, frameSeconds);
                }
            }

            return data;
        }
    }

    /// <summary>A tile in motion, stepped a frame at a time, handed a pulse in each.</summary>
    private sealed class PulseRig : IDisposable
    {
        private readonly Form host = new();
        private readonly FrameClock clock;
        private double seconds;

        public PulseRig(LightFollows follows = LightFollows.Beat, int delayMilliseconds = 0, bool animate = true, int size = 72,
            double frameSeconds = 0.032)
        {
            FrameSeconds = frameSeconds;
            clock = new FrameClock(host, new SteppedTime());
            Tile = new KeyTile(clock)
            {
                Size = new Size(size, size),
                Animate = animate,
                Follows = follows,
                LightDelay = TimeSpan.FromMilliseconds(delayMilliseconds)
            };
            clock.Register(Tile);
            Tile.Set("Am", Orange, KeyNotationStyle.Musical, faded: false, "Key code Am");
            Tile.Motion = TileMotion.Playing;
            while (seconds < 2)        // 2 s: eased into motion, and the glow of the key settling is over
            {
                Tile.Step(TimeSpan.FromSeconds(seconds += FrameSeconds));
            }
        }

        public KeyTile Tile { get; }

        /// <summary>How long a frame is: the same 32 ms the frame clock gave before it followed the display, or 16.7 or 8.3.</summary>
        public double FrameSeconds { get; }

        /// <summary>The audio time now, in seconds from where the capture clock's base is.</summary>
        public double Now => seconds;

        /// <summary>One frame: the pulse is handed over as the driver does it, the frame is stepped, and the glow drawn is what comes back.</summary>
        public int Frame(Func<double, PulseState?> pulseAt)
        {
            seconds += FrameSeconds;
            Tile.SetPulse(pulseAt(seconds), CaptureBase + (long)(seconds * TicksPerSecond));
            Tile.Step(TimeSpan.FromSeconds(seconds));
            return Tile.PulseGlowForTest;
        }

        public void Dispose()
        {
            Tile.Dispose();
            clock.Dispose();
            host.Dispose();
        }
    }

    /// <summary>What a pulse at <paramref name="bpm"/> with a beat at 0.2 s says at <paramref name="nowSeconds"/>: the last two beats it
    /// has found, the next two it expects.</summary>
    private static PulseState PulseAt(double nowSeconds, double bpm, double stability = 0.95, double energy = 1, long? peakTicks = null,
        double peakHeight = 0)
    {
        double period = 60.0 / bpm;
        long k = (long)Math.Floor((nowSeconds - 0.2) / period);
        long[] ticks = [.. Enumerable.Range(-1, 4).Select(i => CaptureBase + (long)((0.2 + ((k + i) * period)) * TicksPerSecond))];
        return new PulseState(ticks, 2, period, stability, energy, peakTicks, peakHeight, Segment: 1);
    }

    private static List<(double Time, int Glow)> Glows(PulseRig rig, Func<double, PulseState?> pulseAt, double seconds)
    {
        var frames = new List<(double, int)>();
        for (double end = rig.Now + seconds; rig.Now < end;)
        {
            int glow = rig.Frame(pulseAt);
            frames.Add((rig.Now, glow));
        }

        return frames;
    }

    [Theory]
    [MemberData(nameof(FrameLengths))]
    public void OnABeat_TheGlowIsBrightestOnTheFrameNearestTheBeat_AndGoneBeforeTheNext(double frameSeconds)
    {
        using var rig = new PulseRig(frameSeconds: frameSeconds);
        const double Bpm = 128;
        double period = 60.0 / Bpm;

        List<(double Time, int Glow)> frames = Glows(rig, t => PulseAt(t, Bpm), 4);

        int checkedBeats = 0;
        for (int j = 0; j < 40; j++)
        {
            // the pulse's beats: 0.2 s and every period after, on the capture clock, whose zero is the rig's
            double beat = 0.2 + (j * period);
            if (beat < frames[0].Time + period || beat > frames[^1].Time - (2 * period))
            {
                continue;
            }

            var window = frames.Where(f => f.Time >= beat - frameSeconds && f.Time < beat + period - frameSeconds).ToList();

            (double brightestAt, int brightest) = window.MaxBy(f => f.Glow);
            Assert.True(brightest > 0, $"beat {j}: no glow");
            Assert.True(Math.Abs(brightestAt - beat) <= (frameSeconds / 2) + 1e-6,
                $"beat {j}: brightest at {brightestAt:0.000}, beat at {beat:0.000}");
            // dark before the next beat
            Assert.All(frames.Where(f => f.Time >= beat + (0.85 * period) && f.Time <= beat + period - 0.05), f => Assert.Equal(0, f.Glow));
            checkedBeats++;
        }

        Assert.True(checkedBeats >= 3, "the test saw too few beats");
    }

    [Theory]
    [MemberData(nameof(FrameLengths))]
    public void WhenTheBeatIsNotSure_ThereIsNoPulse_AndTheTileKeepsTurning(double frameSeconds)
    {
        using var rig = new PulseRig(frameSeconds: frameSeconds);

        List<(double Time, int Glow)> frames = Glows(rig, t => PulseAt(t, 128, stability: 0), 3);

        Assert.All(frames, f => Assert.Equal(0, f.Glow));
        Assert.True(rig.Tile.MotionShareForTest > 0.9);
    }

    [Theory]
    [MemberData(nameof(TemposAtEachFrameLength))]
    public void NoTempo_FlashesMoreThanThreeTimesASecond_AboveOneEightyItIsEveryOtherBeat(double bpm, double frameSeconds)
    {
        using var rig = new PulseRig(frameSeconds: frameSeconds);

        List<(double Time, int Glow)> frames = Glows(rig, t => PulseAt(t, bpm), 6);

        // A new flash is a frame brighter than the one before it (a glow only falls after it began).
        double[] starts = [.. frames.Zip(frames.Skip(1), (before, now) => (before,
            now)).Where(pair => pair.now.Glow > pair.before.Glow).Select(pair => pair.now.Time)];
        Assert.True(starts.Length >= 6, $"{starts.Length} flashes in 6 s");
        foreach (double start in starts)
        {
            Assert.True(starts.Count(other => other >= start && other < start + 1.0) <= 3,
                $"more than three flashes in the second after {start:0.00} s at {bpm} BPM");
        }
    }

    [Theory]
    [MemberData(nameof(FrameLengths))]
    public void TheLightDelay_ShiftsTheBrightestFrameByItsValue(double frameSeconds)
    {
        double FirstFlashAt(int delay)
        {
            using var rig = new PulseRig(delayMilliseconds: delay, frameSeconds: frameSeconds);
            List<(double Time, int Glow)> frames = Glows(rig, t => PulseAt(t, 128), 3);
            // a new flash is a frame brighter than the one before it
            return frames.Zip(frames.Skip(1), (before, now) => (before, now)).First(pair => pair.now.Glow > pair.before.Glow).now.Time
                - frames[0].Time;
        }

        double none = FirstFlashAt(0);
        double held = FirstFlashAt(150);

        Assert.InRange(held - none, 0.15 - frameSeconds, 0.15 + frameSeconds);          // 150 ms later, to within a frame
    }

    [Theory]
    [MemberData(nameof(FrameLengths))]
    public void FollowingThePeaks_TheGlowJumpsAtTheHit_AndFallsAwayInAFifthOfASecond_AndTheBeatsAreIgnored(double frameSeconds)
    {
        using var rig = new PulseRig(LightFollows.Peaks, frameSeconds: frameSeconds);
        double hit = rig.Now + 1.0;
        long hitTicks = CaptureBase + (long)(hit * TicksPerSecond);

        List<(double Time, int Glow)> frames = Glows(rig, t => PulseAt(t, 128, peakTicks: t >= hit ? hitTicks : null, peakHeight: 1), 2);

        Assert.All(frames.Where(f => f.Time < hit - 0.02), f => Assert.Equal(0, f.Glow));          // the beats were there, and the light ignores them
        (double at, int peak) = frames.MaxBy(f => f.Glow);
        Assert.True(peak >= TileLight.PeakAlpha * 0.9, $"the peak's glow is {peak}: it jumps to its height at once");
        Assert.True(Math.Abs(at - hit) <= frameSeconds, $"brightest at {at:0.000}, hit at {hit:0.000}");
        Assert.All(frames.Where(f => f.Time >= hit + TileLight.PeakEnds + frameSeconds), f => Assert.Equal(0, f.Glow));
    }

    [Theory]
    [MemberData(nameof(FrameLengths))]
    public void TwoPeaksCloserThanAThirdOfASecond_AreOneFlash(double frameSeconds)
    {
        using var rig = new PulseRig(LightFollows.Peaks, frameSeconds: frameSeconds);
        double first = rig.Now + 0.5;
        double second = first + 0.2;

        List<(double Time, int Glow)> frames = Glows(rig, t => PulseAt(t, 128, peakTicks: CaptureBase
            + (long)((t >= second ? second : first) * TicksPerSecond), peakHeight: 1), 1.2);

        int rises = frames.Zip(frames.Skip(1), (before, now) => now.Glow > before.Glow ? 1 : 0).Sum();
        Assert.Equal(1, rises);
    }

    [Theory]
    [MemberData(nameof(FrameLengths))]
    public void TheEnergy_RunsTheLightsStrengthFromHalfToFull_AndWithNothingToFollowItIsFull(double frameSeconds)
    {
        using var rig = new PulseRig(frameSeconds: frameSeconds);
        Assert.Equal(1.0, rig.Tile.EnergyShareForTest, 9);                                // nothing handed over yet

        _ = rig.Frame(t => PulseAt(t, 128, energy: 0));
        Assert.Equal(0.5, rig.Tile.EnergyShareForTest, 9);
        _ = rig.Frame(t => PulseAt(t, 128, energy: 1));
        Assert.Equal(1.0, rig.Tile.EnergyShareForTest, 9);
        _ = rig.Frame(_ => null);
        Assert.Equal(1.0, rig.Tile.EnergyShareForTest, 9);
    }

    [Theory]
    [MemberData(nameof(FrameLengths))]
    public void ALouderPassage_GivesABrighterGlow(double frameSeconds)
    {
        int GlowAtBeat(double energy)
        {
            using var rig = new PulseRig(frameSeconds: frameSeconds);
            return Glows(rig, t => PulseAt(t, 128, energy: energy), 3).Max(f => f.Glow);
        }

        // the frame that first shows a beat is up to a frame after it, so the brightest frame has fallen by up to a frame's worth
        double fallenAtMost = Math.Exp(-frameSeconds / (TileLight.PulseDecayShare * 60.0 / 128));
        Assert.True(GlowAtBeat(1) > GlowAtBeat(0));
        Assert.InRange(GlowAtBeat(1), (TileLight.PulseAlpha * fallenAtMost) - 1, TileLight.PulseAlpha + 1);
        Assert.InRange(GlowAtBeat(0), (TileLight.PulseAlpha * fallenAtMost / 2) - 2, (TileLight.PulseAlpha / 2.0) + 2);
    }

    [Fact]
    public void WithTheLightOff_TheTileIsTodaysTile_ToThePixel_WhateverThePulseSays()
    {
        using var following = new PulseRig(LightFollows.Off);
        using var plain = new PulseRig(LightFollows.Off);

        for (int i = 0; i < 90; i++)
        {
            _ = following.Frame(t => PulseAt(t, 128));
            _ = plain.Frame(_ => null);
            if (i % 15 == 14)
            {
                using Bitmap a = Picture(following.Tile);
                using Bitmap b = Picture(plain.Tile);
                Assert.Equal(Pixels(b).Cast<int>(), Pixels(a).Cast<int>());
            }
        }

        Assert.Equal(0, following.Tile.PulseGlowForTest);
        Assert.Equal(1.0, following.Tile.EnergyShareForTest, 9);
    }

    [Fact]
    public void WithMotionOff_ThePulseIsIgnored_AndTheTileIsTheStillBadge()
    {
        using var rig = new PulseRig(animate: false);

        List<(double Time, int Glow)> frames = Glows(rig, t => PulseAt(t, 128), 2);

        Assert.All(frames, f => Assert.Equal(0, f.Glow));
        using Bitmap drawn = Picture(rig.Tile);
        using var still = new PulseRig(LightFollows.Off, animate: false);
        using Bitmap stillDrawn = Picture(still.Tile);
        Assert.Equal(Pixels(stillDrawn).Cast<int>(), Pixels(drawn).Cast<int>());
    }

    [Theory]
    [MemberData(nameof(FrameLengths))]
    public void ANewSegment_StartsTheLightOver_SoANewTracksFirstBeatFlashes(double frameSeconds)
    {
        using var rig = new PulseRig(frameSeconds: frameSeconds);
        _ = Glows(rig, t => PulseAt(t, 128), 2);

        // The next track's first beat, 0.1 s after the last flash began: a gap that would have kept it dark within one segment.
        int glow = rig.Frame(t => PulseAt(t, 128) with
        {
            Segment = 2,
            BeatTicks = [CaptureBase + (long)((t - 0.01) * TicksPerSecond), CaptureBase
            + (long)((t + 0.4) * TicksPerSecond)]
        });

        Assert.True(glow > 0, "the new segment's beat was held back by the old segment's last flash");
    }

    [Fact]
    public void EveryPixelOfTheFill_KeepsTheCodeReadable_WithPulsesAtFullHeight_OnEveryWheelColour()
    {
        const int Side = 72;
        foreach (int index in Enumerable.Range(0, MusicalKey.Count))
        {
            MusicalKey key = MusicalKey.FromIndex(index);
            Color fill = CamelotBadge.ColourOf(key);
            Color code = CamelotBadge.TextColourOn(fill);
            double floor = Math.Min(4.5, ColourMath.Contrast(fill, code)) - 0.1;
            string text = DisplayText.Code(key, KeyNotationStyle.Musical);

            using var ink = new Bitmap(Side, Side);
            using (Graphics g = Graphics.FromImage(ink))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using KeyGlyphRun run = KeyGlyphs.Place(text, KeyGlyphs.SharedEm(KeyNotationStyle.Musical, Side), Side);
                run.Draw(g, Color.Black);
            }

            int[,] inked = Pixels(ink);
            using var rig = new PulseRig(size: Side);
            rig.Tile.Set(text, fill, KeyNotationStyle.Musical, faded: false, "Key code");
            for (int i = 0; i < 40; i++)
            {
                _ = rig.Frame(_ => null);
            }

            int brightest = 0;
            for (int moment = 0; moment < 40; moment++)
            {
                int glow = rig.Frame(t => PulseAt(t, 128, stability: 1, energy: 1));
                if (glow < brightest && glow > 0)
                {
                    continue;
                }

                brightest = Math.Max(brightest, glow);
                using Bitmap picture = Picture(rig.Tile);
                int[,] tile = Pixels(picture);
                int[,] shape = BadgeMask(rig.Tile, fill, faded: false);
                for (int y = 2; y < Side - 2; y++)
                {
                    for (int x = 2; x < Side - 2; x++)
                    {
                        if (((inked[x, y] >> 24) & 0xFF) != 0 || ((shape[x, y] >> 24) & 0xFF) != 255)
                        {
                            continue;
                        }

                        double contrast = ColourMath.Contrast(Color.FromArgb(tile[x, y]), code);
                        Assert.True(contrast >= floor, $"{text}, glow {glow}: ({x}, {y}) has {contrast:0.00}:1 with the code, needs {floor:0.00}");
                    }
                }
            }

            Assert.True(brightest > 0, $"{text}: the pulse never glowed");
        }
    }

    [Fact]
    public void ThePulseGlowIsDrawn_AndMakesTheMiddleOfTheTileBrighterThanWithout()
    {
        using var pulsing = new PulseRig(size: 72);
        using var plain = new PulseRig(LightFollows.Off, size: 72);
        int glow = 0;
        for (int i = 0; i < 60 && glow < TileLight.PulseAlpha * 0.9; i++)
        {
            glow = pulsing.Frame(t => PulseAt(t, 128));
            _ = plain.Frame(_ => null);
        }

        Assert.True(glow >= TileLight.PulseAlpha * 0.9);
        using Bitmap lit = Picture(pulsing.Tile);
        using Bitmap dark = Picture(plain.Tile);
        Color a = lit.GetPixel(3, 36);          // in the margin, left of the code, in the glow
        Color b = dark.GetPixel(3, 36);
        Assert.True(ColourMath.Luminance(a) > ColourMath.Luminance(b), $"{a} against {b}");
    }
}

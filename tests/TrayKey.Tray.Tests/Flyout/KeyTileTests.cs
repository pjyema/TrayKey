// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace TrayKey.Tray.Tests;

/// <summary>
/// The key tile: still it is the badge the panel always drew, and while music plays a light turns across it, eased in, slowed to a stop in a rest,
/// cross-faded to a new key and glowing once as a key settles; the outline never changes, the code never moves and is readable all the way through.
/// </summary>
[Collection(WindowsCollection.Name)]
public partial class KeyTileTests
{
    private const int Size = 144;

    private static readonly Color Orange = CamelotBadge.ColourOf(KeyNotation.Parse("A minor"));
    private static readonly Color Blue = CamelotBadge.ColourOf(KeyNotation.Parse("D major"));

    private sealed class Rig : IDisposable
    {
        private readonly Form host = new();
        private readonly FrameClock clock;
        private TimeSpan now;

        public Rig(bool animate = true, int size = Size)
        {
            clock = new FrameClock(host, new SteppedTime());
            Tile = new KeyTile(clock) { Size = new Size(size, size), Animate = animate };
            clock.Register(Tile);
        }

        public KeyTile Tile { get; }

        /// <summary>Steps the tile through <paramref name="total"/> in equal frames, and says whether it was still going at the end.</summary>
        public bool Run(TimeSpan total, int frames = 20)
        {
            bool going = false;
            for (int i = 0; i < frames; i++)
            {
                now += total / frames;
                going = Tile.Step(now);
            }

            return going;
        }

        public void Dispose()
        {
            Tile.Dispose();
            clock.Dispose();
            host.Dispose();
        }
    }

    private static Bitmap Picture(KeyTile tile)
    {
        var picture = new Bitmap(tile.Width, tile.Height);
        tile.DrawToBitmap(picture, new Rectangle(0, 0, tile.Width, tile.Height));
        return picture;
    }

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint GetGuiResources(IntPtr process, uint flags);

    private static int GdiObjects()
    {
        // objects an earlier test left to the finalizer must be gone before the count, not vanish in the middle of it
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        using Process self = Process.GetCurrentProcess();
        return (int)GetGuiResources(self.Handle, 0);
    }

    [Theory]
    [InlineData("Am", false)]
    [InlineData("Am", true)]
    [InlineData("B♭m", false)]
    [InlineData("♪", true)]
    public void AtRest_ItIsTheBadgeThePanelAlwaysDrew(string code, bool faded)
    {
        using var rig = new Rig();
        rig.Tile.Set(code, Orange, KeyNotationStyle.Musical, faded, "Key code");

        using Bitmap drawn = Picture(rig.Tile);

        // What the old tile drew: the badge, over the panel's surface.
        using var expected = new Bitmap(Size, Size);
        using (Graphics g = Graphics.FromImage(expected))
        using (Bitmap badge = CamelotBadge.Render(code, Orange, Size, faded, KeyNotationStyle.Musical))
        {
            g.Clear(WindowsTheme.Of(dark: false).Surface);
            g.DrawImage(badge, 0, 0);
        }

        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                Assert.Equal(expected.GetPixel(x, y), drawn.GetPixel(x, y));
            }
        }
    }

    [Fact]
    public void WithMotionOff_EveryChangeIsAtOnce_AndItNeverMoves()
    {
        using var rig = new Rig(animate: false);
        rig.Tile.Set("Am", Orange, KeyNotationStyle.Musical, faded: false, "Key code Am");
        rig.Tile.Motion = TileMotion.Playing;

        rig.Tile.Set("D", Blue, KeyNotationStyle.Musical, faded: false, "Key code D");

        Assert.Equal(Blue.ToArgb(), rig.Tile.FillForTest.ToArgb());
        Assert.Equal("D", rig.Tile.ShownTextForTest);
        Assert.False(rig.Tile.ChangingForTest);
        Assert.False(rig.Run(TimeSpan.FromSeconds(1)));
        Assert.Equal(0, rig.Tile.MotionShareForTest);
    }

    [Fact]
    public void ItEasesIntoMotion_In600Milliseconds_AndBackOut_AndThenStops()
    {
        using var rig = new Rig();
        rig.Tile.Set("Am", Orange, KeyNotationStyle.Musical, faded: false, "Key code Am");

        rig.Tile.Motion = TileMotion.Playing;
        rig.Run(TimeSpan.FromMilliseconds(300), frames: 10);
        Assert.InRange(rig.Tile.MotionShareForTest, 0.4, 0.6);
        Assert.True(rig.Run(TimeSpan.FromMilliseconds(330), frames: 11), "moving: it goes on asking for frames");
        Assert.Equal(1, rig.Tile.MotionShareForTest);
        Assert.True(rig.Run(TimeSpan.FromSeconds(5), frames: 100), "and keeps turning for as long as the music plays");

        rig.Tile.Motion = TileMotion.Still;
        rig.Run(TimeSpan.FromMilliseconds(300), frames: 10);
        Assert.InRange(rig.Tile.MotionShareForTest, 0.4, 0.6);

        Assert.False(rig.Run(TimeSpan.FromMilliseconds(400), frames: 20), "back to a still tile: the clock may stop");
        Assert.Equal(0, rig.Tile.MotionShareForTest);
    }

    [Fact]
    public void InARest_ItSlowsToAStopOver1500Milliseconds_KeepingItsLight_AndResumesWithTheMusic()
    {
        using var rig = new Rig();
        rig.Tile.Set("Am", Orange, KeyNotationStyle.Musical, faded: false, "Key code Am");
        rig.Tile.Motion = TileMotion.Playing;
        rig.Run(TimeSpan.FromSeconds(3), frames: 60);

        rig.Tile.Motion = TileMotion.Resting;
        rig.Run(TimeSpan.FromMilliseconds(750), frames: 25);
        Assert.InRange(rig.Tile.SpeedForTest, 0.3, 0.7);
        bool going = rig.Run(TimeSpan.FromMilliseconds(1400), frames: 42);

        Assert.False(going, "a tile in a rest is still within 2 s, so the clock stops");
        Assert.Equal(0, rig.Tile.SpeedForTest);
        Assert.Equal(1, rig.Tile.MotionShareForTest);                       // it keeps its light
        double held = rig.Tile.LightAngleForTest;
        Assert.NotEqual(0, held);

        rig.Tile.Motion = TileMotion.Playing;                               // the music comes back: it picks up in 600 ms, quicker than it stopped
        rig.Run(TimeSpan.FromMilliseconds(700), frames: 20);
        Assert.Equal(1, rig.Tile.SpeedForTest);
        Assert.NotEqual(held, rig.Tile.LightAngleForTest);
    }

    [Fact]
    public void ANewKey_CrossFadesTheColourIn400Milliseconds_AndTheCodeChangesAtTheMiddle()
    {
        using var rig = new Rig();
        rig.Tile.Set("Am", Orange, KeyNotationStyle.Musical, faded: false, "Key code Am");
        Assert.Equal(Orange.ToArgb(), rig.Tile.FillForTest.ToArgb());

        rig.Tile.Set("D", Blue, KeyNotationStyle.Musical, faded: false, "Key code D");

        Assert.Equal("Key code D", rig.Tile.AccessibleName);          // a screen reader hears the new key at once
        Assert.Equal(Orange.ToArgb(), rig.Tile.FillForTest.ToArgb());     // and the picture has not started yet
        Assert.Equal("Am", rig.Tile.ShownTextForTest);
        Assert.True(rig.Tile.ChangingForTest);

        rig.Run(TimeSpan.FromMilliseconds(150), frames: 5);
        Assert.Equal("Am", rig.Tile.ShownTextForTest);                // before the middle: still the old code
        Color early = rig.Tile.FillForTest;
        Assert.NotEqual(Orange.ToArgb(), early.ToArgb());
        Assert.NotEqual(Blue.ToArgb(), early.ToArgb());

        rig.Run(TimeSpan.FromMilliseconds(70), frames: 3);
        Assert.Equal("D", rig.Tile.ShownTextForTest);                 // past the middle: the new one

        rig.Run(TimeSpan.FromMilliseconds(200), frames: 7);
        Assert.Equal(Blue.ToArgb(), rig.Tile.FillForTest.ToArgb());
        Assert.False(rig.Tile.ChangingForTest);
    }

    [Fact]
    public void TheCode_IsReadableAllTheWayThroughEveryCrossFade_BetweenEveryPairOfWheelColours()
    {
        // WCAG's bar for large text is 3:1. The code is large text (bold, and far past 18.7 px), and the colour chosen at each step is the better of
        // near-black and white for the fill as it is then; the worst mid-grey gives 4.28:1.
        foreach (KeyNotationStyle notation in Enum.GetValues<KeyNotationStyle>())
        {
            Assert.True(KeyGlyphs.SharedEm(notation, 72) >= 18.7f, $"{notation}: the code is large text");
        }

        Color[] wheel = [.. Enumerable.Range(0, MusicalKey.Count).Select(i => CamelotBadge.ColourOf(MusicalKey.FromIndex(i)))];
        foreach (Color from in wheel)
        {
            foreach (Color to in wheel)
            {
                for (int step = 0; step <= 10; step++)
                {
                    double amount = step / 10.0;
                    var mixed = Color.FromArgb(
                        (int)Math.Round(from.R + ((to.R - from.R) * amount)),
                        (int)Math.Round(from.G + ((to.G - from.G) * amount)),
                        (int)Math.Round(from.B + ((to.B - from.B) * amount)));

                    double contrast = ColourMath.Contrast(CamelotBadge.TextColourOn(mixed), mixed);

                    Assert.True(contrast >= 3.0, $"{from} to {to} at {step}/10: {contrast:0.00}:1");
                }
            }
        }
    }

    [Fact]
    public void TheCodeFollowsTheFill_FrameByFrame_ThroughACrossFade()
    {
        using var rig = new Rig();
        var dark = Color.FromArgb(40, 60, 200);
        var light = Color.FromArgb(230, 220, 90);
        rig.Tile.Set("C", dark, KeyNotationStyle.Musical, faded: false, "Key code C");
        Assert.Equal(Color.White.ToArgb(), rig.Tile.CodeColourForTest.ToArgb());

        rig.Tile.Set("C", light, KeyNotationStyle.Musical, faded: false, "Key code C");
        var seen = new HashSet<int>();
        for (int frame = 0; frame < 14; frame++)
        {
            rig.Run(TimeSpan.FromMilliseconds(30), frames: 1);
            seen.Add(rig.Tile.CodeColourForTest.ToArgb());
        }

        Assert.Contains(Color.White.ToArgb(), seen);                                    // white on the dark end
        // and dark on the light one: the choice was made on the way, not at the end
        Assert.Contains(CamelotBadge.TextColourOn(light).ToArgb(), seen);
    }

    [Fact]
    public void TheFirstTimeAKeySettles_ItGlowsOnce_AndTheGlowFades()
    {
        using var rig = new Rig();
        rig.Tile.Set("Am", Orange, KeyNotationStyle.Musical, faded: true, "Key code Am");       // provisional
        rig.Tile.Motion = TileMotion.Playing;
        rig.Run(TimeSpan.FromSeconds(2), frames: 40);
        Assert.Equal(0, rig.Tile.GlowForTest);

        rig.Tile.Set("Am", Orange, KeyNotationStyle.Musical, faded: false, "Key code Am");      // settled
        Assert.Equal(170, rig.Tile.GlowForTest);
        Assert.True(rig.Tile.ChangingForTest);

        int previous = 170;
        for (int frame = 0; frame < 11; frame++)
        {
            rig.Run(TimeSpan.FromMilliseconds(100), frames: 3);
            int now = rig.Tile.GlowForTest;
            Assert.True(now < previous, $"the glow fades: {previous} then {now}");
            previous = now;
        }

        Assert.InRange(rig.Tile.GlowForTest, 1, 20);                // 1.1 s in: nearly gone
        rig.Run(TimeSpan.FromMilliseconds(200), frames: 6);
        Assert.Equal(0, rig.Tile.GlowForTest);                      // and by 1.3 s it is
        Assert.False(rig.Tile.ChangingForTest);
    }

    [Fact]
    public void ACrossFadeToAKeyThatWasNeverProvisional_DoesNotGlow()
    {
        using var rig = new Rig();
        rig.Tile.Set("Am", Orange, KeyNotationStyle.Musical, faded: false, "Key code Am");
        rig.Tile.Motion = TileMotion.Playing;
        rig.Run(TimeSpan.FromSeconds(2), frames: 40);

        rig.Tile.Set("D", Blue, KeyNotationStyle.Musical, faded: false, "Key code D");
        for (int frame = 0; frame < 15; frame++)
        {
            Assert.Equal(0, rig.Tile.GlowForTest);
            rig.Run(TimeSpan.FromMilliseconds(30), frames: 1);
        }
    }

    private static int[,] Pixels(Bitmap picture)
    {
        var pixels = new int[picture.Width, picture.Height];
        System.Drawing.Imaging.BitmapData data = picture.LockBits(new Rectangle(0, 0, picture.Width, picture.Height),
            System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            var row = new int[picture.Width];
            for (int y = 0; y < picture.Height; y++)
            {
                Marshal.Copy(data.Scan0 + (y * data.Stride), row, 0, picture.Width);
                for (int x = 0; x < picture.Width; x++)
                {
                    pixels[x, y] = row[x];
                }
            }
        }
        finally
        {
            picture.UnlockBits(data);
        }

        return pixels;
    }

    /// <summary>The badge's own bitmap for this tile now: its alpha is the tile's outline, and its full alpha the tile's own.</summary>
    private static int[,] BadgeMask(KeyTile tile, Color fill, bool faded)
    {
        using Bitmap badge = CamelotBadge.Render(tile.ShownTextForTest, fill, tile.Width, faded, KeyNotationStyle.Musical);
        return Pixels(badge);
    }

    [Theory]
    [InlineData(72)]
    [InlineData(144)]
    public void WhileItMoves_ItNeverLeavesTheTilesOutline(int size)
    {
        Color surface = WindowsTheme.Of(dark: false).Surface;
        int surfaceRgb = surface.ToArgb() & 0xFFFFFF;

        void Check(Rig rig, bool faded, string what, int moment)
        {
            using Bitmap picture = Picture(rig.Tile);
            int[,] tile = Pixels(picture);
            int[,] mask = BadgeMask(rig.Tile, Orange, faded);
            int full = faded ? 140 : 255;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int alpha = (mask[x, y] >> 24) & 0xFF;
                    int rgb = tile[x, y] & 0xFFFFFF;
                    if (alpha == 0)
                    {
                        Assert.True(rgb == surfaceRgb,
                            $"{what}, moment {moment}, {size} px: ({x}, {y}) is outside the tile but was drawn on ({rgb:X6})");
                    }
                    else if (alpha == full)
                    {
                        Assert.True(rgb != surfaceRgb, $"{what}, moment {moment}, {size} px: ({x}, {y}) is inside the tile but was left bare");
                    }
                }
            }
        }

        foreach ((string what, TileMotion motion) in new[] { ("playing", TileMotion.Playing), ("searching", TileMotion.Searching) })
        {
            foreach (bool faded in new[] { false, true })
            {
                using var rig = new Rig(size: size);
                rig.Tile.Set("C♯m", Orange, KeyNotationStyle.Musical, faded, "Key code");        // the widest code
                rig.Tile.Motion = motion;
                rig.Run(TimeSpan.FromSeconds(1), frames: 20);
                for (int moment = 0; moment < 30; moment++)
                {
                    rig.Run(TimeSpan.FromMilliseconds(400), frames: 12);      // a third of a turn while searching, a twentieth while playing
                    Check(rig, faded, $"{what}{(faded ? " and provisional" : string.Empty)}", moment);
                }
            }
        }

        using (var rig = new Rig(size: size))
        {
            rig.Tile.Set("Am", Orange, KeyNotationStyle.Musical, faded: false, "Key code Am");
            rig.Tile.Motion = TileMotion.Playing;
            rig.Run(TimeSpan.FromSeconds(2), frames: 40);
            rig.Tile.Set("D", Blue, KeyNotationStyle.Musical, faded: false, "Key code D");
            for (int moment = 0; moment < 30; moment++)
            {
                rig.Run(TimeSpan.FromMilliseconds(15), frames: 1);
                Check(rig, faded: false, "a cross-fade", moment);
            }
        }

        using (var rig = new Rig(size: size))
        {
            rig.Tile.Set("Am", Orange, KeyNotationStyle.Musical, faded: true, "Key code Am");
            rig.Tile.Motion = TileMotion.Playing;
            rig.Run(TimeSpan.FromSeconds(2), frames: 40);
            rig.Tile.Set("Am", Orange, KeyNotationStyle.Musical, faded: false, "Key code Am");      // settles: the glow
            for (int moment = 0; moment < 30; moment++)
            {
                rig.Run(TimeSpan.FromMilliseconds(40), frames: 1);
                Check(rig, faded: false, "the glow", moment);
            }
        }
    }

    [Fact]
    public void WhileItMoves_EveryPixelOfTheFill_KeepsTheCodeReadable()
    {
        const int Side = 72;
        foreach (int index in Enumerable.Range(0, MusicalKey.Count))
        {
            MusicalKey key = MusicalKey.FromIndex(index);
            Color fill = CamelotBadge.ColourOf(key);
            Color code = CamelotBadge.TextColourOn(fill);
            double floor = Math.Min(4.5, ColourMath.Contrast(fill, code)) - 0.1;
            string text = DisplayText.Code(key, KeyNotationStyle.Musical);

            // Where the code's ink is: the tile's fill is only judged elsewhere, since the code sits on it.
            using var ink = new Bitmap(Side, Side);
            using (Graphics g = Graphics.FromImage(ink))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using KeyGlyphRun run = KeyGlyphs.Place(text, KeyGlyphs.SharedEm(KeyNotationStyle.Musical, Side), Side);
                run.Draw(g, Color.Black);
            }

            int[,] inked = Pixels(ink);

            foreach ((TileMotion motion, bool glow) in new[] { (TileMotion.Playing, false), (TileMotion.Searching, false), (TileMotion.Searching,
                true) })
            {
                using var rig = new Rig(size: Side);
                rig.Tile.Set(text, fill, KeyNotationStyle.Musical, faded: glow, "Key code");
                rig.Tile.Motion = motion;
                rig.Run(TimeSpan.FromSeconds(1), frames: 20);
                if (glow)
                {
                    rig.Tile.Set(text, fill, KeyNotationStyle.Musical, faded: false, "Key code");      // settles: the glow is on for the next moments
                    // and the tile is solid again (a provisional one is translucent, and is judged as it always was)
                    rig.Run(TimeSpan.FromMilliseconds(450), frames: 15);
                }

                for (int moment = 0; moment < 8; moment++)
                {
                    rig.Run(TimeSpan.FromMilliseconds(glow ? 100 : 700), frames: glow ? 3 : 20);
                    using Bitmap picture = Picture(rig.Tile);
                    int[,] tile = Pixels(picture);
                    int[,] shape = BadgeMask(rig.Tile, fill, faded: false);
                    for (int y = 2; y < Side - 2; y++)
                    {
                        for (int x = 2; x < Side - 2; x++)
                        {
                            if (((inked[x, y] >> 24) & 0xFF) != 0 || ((shape[x, y] >> 24) & 0xFF) != 255)
                            {
                                continue;      // the code's own pixels, and those outside the tile's square or on its antialiased edge
                            }

                            double contrast = ColourMath.Contrast(Color.FromArgb(tile[x, y]), code);
                            Assert.True(contrast >= floor,
                                $"{text} {motion}{(glow ? " glowing" : string.Empty)}, moment {moment}: ({x}, {y}) has {contrast:0.00}:1 with " +
                                $"the code, needs {floor:0.00}");
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void Turning_Motion_Off_LandsTheTileAtOnce_AsTodaysBadge()
    {
        using var rig = new Rig();
        rig.Tile.Set("Am", Orange, KeyNotationStyle.Musical, faded: false, "Key code Am");
        rig.Tile.Motion = TileMotion.Playing;
        rig.Run(TimeSpan.FromSeconds(2), frames: 40);
        Assert.True(rig.Tile.MotionShareForTest > 0.9);

        rig.Tile.Animate = false;

        Assert.Equal(0, rig.Tile.MotionShareForTest);
        Assert.False(rig.Tile.ChangingForTest);
    }

    [Fact]
    public void MakingAndDisposingTiles_LeavesNoGdiObjectBehind()
    {
        using (var warmUp = new Rig())
        {
            warmUp.Tile.Set("Am", Orange, KeyNotationStyle.Musical, faded: false, "Key code Am");
            warmUp.Tile.Motion = TileMotion.Playing;
            warmUp.Run(TimeSpan.FromMilliseconds(500), frames: 10);
        }

        int before = GdiObjects();

        for (int i = 0; i < 200; i++)
        {
            using var rig = new Rig();
            rig.Tile.Set("Am", Orange, KeyNotationStyle.Musical, faded: false, "Key code Am");
            rig.Tile.Motion = TileMotion.Playing;
            rig.Run(TimeSpan.FromMilliseconds(300), frames: 5);
            rig.Tile.Set("D", Blue, KeyNotationStyle.Musical, faded: false, "Key code D");
            rig.Run(TimeSpan.FromMilliseconds(500), frames: 8);
        }

        int after = GdiObjects();
        Assert.True(after <= before + 5, $"GDI objects went from {before} to {after}");      // a leak only adds
    }
}

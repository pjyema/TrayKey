// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using TrayKey.Tray.Animation;
using TrayKey.Tray.App;
using TrayKey.Tray.Styling;
using TrayKey.Tray.Widgets;

namespace TrayKey.Tray.Flyout;

/// <summary>The panel's key tile: a coloured rounded square with the key's code, still as it always was, and while music plays a soft light that
/// turns across it. The square never changes and the code never moves, turns or shrinks: the code fills 86 % of the tile's width, so no
/// shape that moves inside the tile can hold it, and motion is light instead.</summary>
/// <remarks>
/// A <see cref="BufferedSurface"/>. The fill is a gradient through the key's colour along an axis that turns (<see cref="TileLight"/>),
/// drawn into the same outline as the badge (<see cref="CamelotBadge.TilePath"/>); at rest and with nothing changing it draws the very
/// bitmap the panel always drew (<see cref="CamelotBadge.Render"/>). It eases in and out of motion in 600 ms, slows to a stop over 1.5 s
/// in a rest (and picks up again in 600 ms), cross-fades to a new key's colour in 400 ms with the code changing at the middle (its colour
/// following the fill frame by frame, so it stays readable), and glows once when a key settles. It asks the <see cref="FrameClock"/> to
/// run only while something is changing.
/// </remarks>
internal sealed class KeyTile : BufferedSurface, IAnimated
{
    private const double MotionSeconds = 0.6;
    private const double RestSeconds = 1.5;
    private const double FadeSeconds = 0.4;
    private const int FadedAlpha = 140;

    private readonly FrameClock clock;
    private readonly List<((string Code, int Argb, int Size, KeyNotationStyle Notation) Key, Bitmap Image, Rectangle Box)> codeImages = [];

    // the light's three colours, set in place on each frame rather than allocated, and the glow's colour for the fill it was last worked out for
    private readonly ColorBlend lightBlend = new(3) { Colors = [Color.Empty, Color.Empty, Color.Empty], Positions = [0f, 0.5f, 1f] };
    private int glowTintFill;
    private Color glowTint;

    private ThemePalette palette = WindowsTheme.Of(dark: false);
    private KeyNotationStyle notation;
    private bool animate;
    private TileMotion motion;

    private string shownText = string.Empty;
    private string pendingText = string.Empty;
    private Color colour = CamelotBadge.IdleColour;
    private Color fillFrom = CamelotBadge.IdleColour;
    private Color fillTo = CamelotBadge.IdleColour;
    private int alphaFrom = 255;
    private int alphaTo = 255;
    private bool faded;
    private double fade = 1;

    private double motionShare;          // 0 still, 1 moving: linear in time, eased where it is used
    private double speed = 1;            // 1 at pace, 0 stopped
    private double searching;            // 0 the slow light, 1 the quick one
    private double turn;                 // the light's angle, in radians
    private double sinceSettle = double.PositiveInfinity;      // seconds since a key settled, for the glow
    private TimeSpan? lastStep;
    private double framePeriod;          // a running average of the seconds between this tile's steps, for the light's lead
    private bool wasActive;

    // The light that follows the music: the pulse the driver last handed over, what it is drawn for, and what is on show.
    private LightFollows follows = LightFollows.Off;
    private TimeSpan lightDelay;
    private PulseState? pulse;
    private long pulseNow;               // the capture's clock (QPC, 100 ns ticks) at the frame that handed the pulse over
    private long pulseSegment = -1;
    private long flashAt = long.MinValue;       // when the glow that is on show began: a beat's, or a peak's
    private double flashPeriod;          // the beat's period, or the peak's height
    private double flashStability;
    // the moment drawn when a peak was first on show: a peak is heard after it sounded, so its glow counts from here
    private long peakShownAt;
    private int pulseGlow;               // its opacity now, of 255
    private double energyShare = 1;      // the share of the light's strength the energy leaves: 1 with nothing to follow

    private (string Text, int Argb, bool Faded, KeyNotationStyle Notation, int Size)? restKey;
    private Bitmap? restImage;

    // What the last frame drawn looked like, and the angle the light was at: a frame whose look is the same and whose light has turned too little
    // for any pixel to differ by half a level is not drawn again
    private Look? drawn;
    private double drawnTurn;

    /// <summary>Everything a frame is drawn from except the angle of the light: when none of it changed (and the light turned too little to show),
    /// the frame already on screen is the frame.</summary>
    private readonly record struct Look(string Text, Color Fill, int Alpha, Color Tint, Color Shade, int Glow, bool AtRest);

    // The tile's outline and the glow's picture for this size, made when the size changes and never on a frame (a beat's glow is on in most
    // of the frames: it is laid over the tile with one AlphaBlend)
    private GraphicsPath? tilePath;
    private HaloLayer? halo;
    private int tilePathSize;

    public KeyTile(FrameClock frameClock)
    {
        clock = frameClock;
        TabStop = false;
        AccessibleRole = AccessibleRole.StaticText;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public ThemePalette Palette
    {
        get => palette;
        set
        {
            palette = value;
            FreeImages();
            SettleColour();
            RedrawAll();
        }
    }

    /// <summary>Whether the tile may move. Off, it is today's tile and every change is at once; turning it off mid-motion lands it.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Animate
    {
        get => animate;
        set
        {
            if (animate == value)
            {
                return;
            }

            animate = value;
            if (value)
            {
                Begin();
            }
            else
            {
                Land();
            }
        }
    }

    /// <summary>What the tile is doing: see <see cref="TileMotion"/>. Ignored, and still, while <see cref="Animate"/> is off.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public TileMotion Motion
    {
        get => motion;
        set
        {
            if (motion == value)
            {
                return;
            }

            motion = value;
            if (animate)
            {
                Begin();
            }
        }
    }

    /// <summary>What the tile does for a reading: nothing when nothing plays or motion is off; searching while the key is being found; playing
    /// once it is settled; slowing to a stop in a rest. The panel and the welcome both ask.</summary>
    internal static TileMotion MotionFor(ListeningReading? reading, bool animate)
    {
        if (!animate || reading is null)
        {
            return TileMotion.Still;
        }

        return reading.State switch
        {
            ListeningState.Buffering => TileMotion.Searching,
            ListeningState.Listening => reading.Key is { IsSettled: true } ? TileMotion.Playing : TileMotion.Searching,
            ListeningState.Quiet => reading.Key is not null ? TileMotion.Resting : TileMotion.Still,
            _ => TileMotion.Still,
        };
    }

    /// <summary>What the light follows (<see cref="LightFollows"/>): the panel sets it from the person's setting, and <see cref="Animate"/> off
    /// means <see cref="LightFollows.Off"/> whatever this says. With nothing to follow the tile is today's, to the pixel.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public LightFollows Follows
    {
        get => follows;
        set
        {
            if (follows == value)
            {
                return;
            }

            follows = value;
            ForgetPulse();
            RedrawAll();
        }
    }

    /// <summary>How long the light is held back (<see cref="TraySettings.LightDelayMilliseconds"/>): it is drawn for the music that was
    /// captured this long ago.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public TimeSpan LightDelay
    {
        get => lightDelay;
        set => lightDelay = value < TimeSpan.Zero ? TimeSpan.Zero : value;
    }

    /// <summary>
    /// What the pulse said at this frame, and the capture's clock then (QPC ticks, 100 ns): the tile draws the light for that moment less
    /// <see cref="LightDelay"/>. Called by the <see cref="PulseDriver"/>
    /// first in each frame, so that this frame's <see cref="Step"/> draws it; <c>null</c> forgets it. It lays nothing out and keeps no clock running.
    /// </summary>
    internal void SetPulse(PulseState? state, long nowTicks)
    {
        if (state is null)
        {
            ForgetPulse();
            return;
        }

        pulse = state;
        pulseNow = nowTicks;
    }

    internal int PulseGlowForTest => pulseGlow;

    internal double EnergyShareForTest => energyShare;

    internal double MotionShareForTest => motionShare;

    internal double SpeedForTest => speed;

    internal string ShownTextForTest => shownText;

    internal Color FillForTest => CurrentFill;

    internal bool ChangingForTest => fade < 1 || sinceSettle < TileLight.GlowEnds;

    internal Color CodeColourForTest => CamelotBadge.TextColourOn(CurrentFill);

    internal double LightAngleForTest => turn;

    internal int GlowForTest => TileLight.Glow(sinceSettle);

    /// <summary>Sets what is drawn: the code, the key's wheel colour, whether the estimate is still provisional, and what a screen reader
    /// says.</summary>
    public void Set(string newText, Color newColour, KeyNotationStyle style, bool faded, string accessibleName)
    {
        AccessibleName = accessibleName;
        if (newText == pendingText && newColour == colour && style == notation && faded == this.faded)
        {
            return;
        }

        bool settled = this.faded && !faded && newText != KeyGlyphs.Idle && newText.Length > 0;
        bool sameNotation = style == notation;
        bool hadCode = shownText.Length > 0;
        Color before = CurrentFill;
        int alphaBefore = CurrentAlpha;

        (colour, notation, this.faded) = (newColour, style, faded);
        Color target = Effective(newColour, newText);
        int targetAlpha = faded ? FadedAlpha : 255;
        bool differs = newText != pendingText || target != fillTo || targetAlpha != alphaTo;
        pendingText = newText;

        if (animate && Visible && hadCode && sameNotation && differs)
        {
            // A change the person can see: the colour moves from what is on screen to the new one, and the code changes at the middle.
            (fillFrom, alphaFrom, fillTo, alphaTo, fade) = (before, alphaBefore, target, targetAlpha, 0);
        }
        else
        {
            (fillFrom, alphaFrom, fillTo, alphaTo, fade) = (target, targetAlpha, target, targetAlpha, 1);
            shownText = newText;
        }

        if (animate && settled)
        {
            sinceSettle = 0;         // "got it": a soft glow, once
        }

        if (animate && (fade < 1 || sinceSettle < TileLight.GlowEnds))
        {
            Begin();
        }
        else
        {
            FreeImages();
            RedrawAll();
        }
    }

    /// <summary>How many frames <see cref="Step"/> has drawn, for the motion tool: a tile that has nothing to do draws none.</summary>
    internal long DrawnFrames { get; private set; }

    /// <summary>One frame: everything a little nearer where it is going, and drawn if anything changed. Returns whether the tile still has
    /// something to do: the clock runs until every view says no.</summary>
    public bool Step(TimeSpan now)
    {
        if (!Visible || !EnsureBuffer())
        {
            lastStep = null;
            wasActive = false;
            return false;
        }

        double seconds = lastStep is { } last ? Math.Clamp((now - last).TotalSeconds, 0, 0.25) : 0;
        lastStep = now;
        if (seconds > 0)
        {
            framePeriod = framePeriod <= 0 ? seconds : framePeriod + (0.25 * (seconds - framePeriod));
        }

        double wantMotion = animate && motion != TileMotion.Still ? 1 : 0;
        double wantSpeed = animate && motion == TileMotion.Resting ? 0 : 1;
        double wantSearching = animate && motion == TileMotion.Searching ? 1 : 0;
        motionShare = Approach(motionShare, wantMotion, seconds / MotionSeconds);
        // slows to a stop gently, and picks up with the music quickly
        speed = Approach(speed, wantSpeed, seconds / (wantSpeed < speed ? RestSeconds : MotionSeconds));
        searching = Approach(searching, wantSearching, seconds / MotionSeconds);

        turn += TileLight.TurnRate(Smooth(searching)) * Smooth(speed) * seconds;
        sinceSettle += seconds;
        StepLight();

        if (fade < 1)
        {
            fade = Math.Min(1, fade + (seconds / FadeSeconds));
            if (fade >= 0.5)
            {
                shownText = pendingText;
            }
        }

        bool changing = fade < 1 || sinceSettle < TileLight.GlowEnds || motionShare != wantMotion || speed != wantSpeed
            || searching != wantSearching || pulseGlow > 0;
        bool turning = motionShare > 0 && speed > 0;
        bool active = changing || turning;
        if ((active || wasActive) && NeedsDrawing(out Look look))
        {
            DrawFrame(look);
            DrawnFrames++;
            Invalidate();
        }

        wasActive = active;
        if (!active)
        {
            lastStep = null;
        }

        return active;
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        lastStep = null;
        wasActive = false;
        if (Visible && animate)
        {
            Begin();
        }
    }

    /// <summary>The panel was hidden: nothing is being drawn, and the clock is not to be asked. (A hidden form does not reliably tell its
    /// children.)</summary>
    internal void PanelHidden()
    {
        lastStep = null;
        wasActive = false;
        ForgetPulse();
    }

    protected override void Redraw()
    {
        FreeImages();
        DrawFrame(CurrentLook());
    }

    /// <summary>Draws the frame again whatever the last one looked like, for a test that compares a skipped frame with a fresh one.</summary>
    internal void RedrawForTest()
    {
        if (EnsureBuffer())
        {
            DrawFrame(CurrentLook());
        }
    }

    private Look CurrentLook()
    {
        Color fill = CurrentFill;
        (Color tint, Color shade) = TileLight.Stops(fill, Smooth(searching), Smooth(motionShare) * energyShare);
        int glow = Math.Max(TileLight.Glow(sinceSettle), pulseGlow);        // a key settling and a beat, together: the brighter wins
        bool atRest = motionShare <= 0 && fade >= 1 && sinceSettle >= TileLight.GlowEnds && pulseGlow <= 0;
        return new Look(shownText, fill, CurrentAlpha, tint, shade, glow, atRest);
    }

    /// <summary>Whether the frame differs from the one on screen: anything but the light's angle changed, or the light turned far enough
    /// to show.</summary>
    private bool NeedsDrawing(out Look look)
    {
        look = CurrentLook();
        return drawn is not { } last || last != look || Math.Abs(turn - drawnTurn) >= TileLight.VisibleTurn(look.Tint, look.Fill, look.Shade);
    }

    private void ForgetPulse()
    {
        pulse = null;
        pulseSegment = -1;
        flashAt = long.MinValue;
        pulseGlow = 0;
        energyShare = 1;
    }

    /// <summary>Works out the light that follows the music for this frame, from the pulse the driver handed over: the moment drawn is the frame's
    /// less the person's delay, and half a frame ahead (<see cref="TileLight.FrameLead"/> of the tile's own measured step). A beat's glow
    /// begins at the first beat the moment has reached that is a third of a second after the last glow began (three a second at the most:
    /// above 180 BPM, every other beat), and a peak's at the latest peak, under the same rule; it then falls away with the beat's period or,
    /// for a peak, in a fifth of a second from the frame that first shows it (a peak is heard after it sounded, so it jumps to its height at
    /// once). The energy scales the light's whole strength.</summary>
    private void StepLight()
    {
        if (follows == LightFollows.Off || !animate || pulse is not { } state)
        {
            pulseGlow = 0;
            energyShare = 1;
            return;
        }

        if (state.Segment != pulseSegment)
        {
            pulseSegment = state.Segment;
            flashAt = long.MinValue;
        }

        energyShare = TileLight.EnergyStrength(state.Energy);
        long drawn = pulseNow - lightDelay.Ticks + (long)(TileLight.FrameLead(framePeriod) * TimeSpan.TicksPerSecond);
        long gap = (long)(TileLight.MinimumFlashGapSeconds * TimeSpan.TicksPerSecond);
        if (follows == LightFollows.Beat)
        {
            foreach (long beat in state.BeatTicks)
            {
                if (beat <= drawn && (flashAt == long.MinValue || beat - flashAt >= gap))
                {
                    (flashAt, flashPeriod, flashStability) = (beat, state.PeriodSeconds, state.Stability);
                }
            }

            double since = flashAt == long.MinValue ? -1 : (drawn - flashAt) / (double)TimeSpan.TicksPerSecond;
            pulseGlow = TileLight.Pulse(since, flashPeriod, TileLight.PulseStrength(flashStability) * energyShare);
        }
        else
        {
            if (state.PeakTicks is { } peak && peak <= drawn && (flashAt == long.MinValue || peak - flashAt >= gap))
            {
                (flashAt, flashPeriod, peakShownAt) = (peak, state.PeakHeight, drawn);
            }

            double since = flashAt == long.MinValue ? -1 : (drawn - peakShownAt) / (double)TimeSpan.TicksPerSecond;
            pulseGlow = TileLight.Peak(since, flashPeriod * energyShare);
        }
    }

    private Color CurrentFill => fade >= 1 ? fillTo : ColourMath.Mix(fillFrom, fillTo, Smooth(fade));

    private int CurrentAlpha => fade >= 1 ? alphaTo : (int)Math.Round(alphaFrom + ((alphaTo - alphaFrom) * Smooth(fade)));

    private Color Effective(Color wheel, string text) => palette.HighContrast && text != KeyGlyphs.Idle ? palette.Accent : wheel;

    private void SettleColour()
    {
        Color target = Effective(colour, pendingText);
        (fillFrom, fillTo, fade) = (target, target, 1);
    }

    /// <summary>Starts changing: the clock is woken, and the first frame counts from now.</summary>
    private void Begin()
    {
        lastStep ??= clock.Now;
        clock.Wake();
    }

    private void Land()
    {
        (motionShare, speed, searching, fade, sinceSettle) = (0, 1, 0, 1, double.PositiveInfinity);
        ForgetPulse();
        fillFrom = fillTo;
        alphaFrom = alphaTo;
        shownText = pendingText;
        lastStep = null;
        wasActive = false;
        RedrawAll();
    }

    private int TileSize => Math.Min(Width, Height);

    private KeyGlyphRun Place(string text, int size) =>
        text == KeyGlyphs.Idle ? KeyGlyphs.PlaceIdle(size) : KeyGlyphs.Place(text, KeyGlyphs.SharedEm(notation, size), size);

    private void DrawFrame(Look look)
    {
        if (!HasBuffer)
        {
            return;
        }

        drawn = look;
        drawnTurn = turn;
        Graphics g = Canvas;
        int size = TileSize;
        g.CompositingMode = CompositingMode.SourceCopy;
        g.Clear(palette.Surface);
        if (size < 8 || shownText.Length == 0)
        {
            return;
        }

        (Color fill, int alpha, Color tint, Color shade) = (look.Fill, look.Alpha, look.Tint, look.Shade);
        var whole = new Rectangle(0, 0, size, size);
        g.CompositingMode = CompositingMode.SourceOver;
        if (look.AtRest)
        {
            g.DrawImage(RestImage(size, fill), whole, whole, GraphicsUnit.Pixel);
            return;
        }

        GraphicsPath path = TilePaths(size);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        // as CamelotBadge.Render draws: the surface's own Half would put the outline half a pixel off the still tile's
        g.PixelOffsetMode = PixelOffsetMode.Default;
        (PointF from, PointF to) = TileLight.Axis(turn, size);
        using (var light = new LinearGradientBrush(from, to, tint, shade))
        {
            lightBlend.Colors[0] = ColourMath.WithAlpha(tint, alpha);
            lightBlend.Colors[1] = ColourMath.WithAlpha(fill, alpha);
            lightBlend.Colors[2] = ColourMath.WithAlpha(shade, alpha);
            light.InterpolationColors = lightBlend;
            g.FillPath(light, path);
        }

        int glow = look.Glow;
        if (glow > 0 && halo is not null)
        {
            // A soft round light over the tile, in the brightest tint the code can bear, clipped to the tile.
            IntPtr dc = BeginGdi();
            halo.Draw(dc, GlowTint(fill), (int)Math.Round(glow * alpha / 255.0));
            EndGdi();
        }

        g.PixelOffsetMode = PixelOffsetMode.Half;      // and the code is a bitmap, copied pixel for pixel, from the box that holds it
        (Bitmap code, Rectangle box) = CodeImage(size, CamelotBadge.TextColourOn(fill));
        g.DrawImage(code, box, box, GraphicsUnit.Pixel);
    }

    /// <summary>The brightest tint of the key's colour the code can bear: the glow's colour. Worked out once for a fill, not on every
    /// frame of it.</summary>
    private Color GlowTint(Color fill)
    {
        int argb = fill.ToArgb();
        if (glowTintFill != argb || glowTint.IsEmpty)
        {
            glowTint = TileLight.Stops(fill, 0, 1).Tint;
            glowTintFill = argb;
        }

        return glowTint;
    }

    private GraphicsPath TilePaths(int size)
    {
        if (tilePath is null || halo is null || tilePathSize != size)
        {
            FreePaths();
            tilePath = CamelotBadge.TilePath(size);
            halo = new HaloLayer(size);
            tilePathSize = size;
        }

        return tilePath;
    }

    private void FreePaths()
    {
        tilePath?.Dispose();
        halo?.Dispose();
        (tilePath, halo) = (null, null);
    }

    /// <summary>Today's tile, from the badge renderer, kept until anything about it changes.</summary>
    private Bitmap RestImage(int size, Color fill)
    {
        var key = (shownText, fill.ToArgb(), faded, notation, size);
        if (restImage is null || restKey != key)
        {
            restImage?.Dispose();
            restImage = CamelotBadge.Render(shownText, fill, size, faded, notation);
            restKey = key;
        }

        return restImage;
    }

    /// <summary>The code alone, in <paramref name="textColour"/>, on nothing: laid out once (never on a frame) and kept.</summary>
    private (Bitmap Image, Rectangle Box) CodeImage(int size, Color textColour)
    {
        var key = (shownText, textColour.ToArgb(), size, notation);
        foreach (((string Code, int Argb, int Size, KeyNotationStyle Notation) cached, Bitmap image, Rectangle box) in codeImages)
        {
            if (cached == key)
            {
                return (image, box);
            }
        }

        var bitmap = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using KeyGlyphRun run = Place(shownText, size);
            run.Draw(g, textColour);
        }

        if (codeImages.Count >= 4)
        {
            codeImages[0].Image.Dispose();
            codeImages.RemoveAt(0);
        }

        Rectangle inked = InkBox(bitmap);
        codeImages.Add((key, bitmap, inked));
        return (bitmap, inked);
    }

    /// <summary>The smallest rectangle that holds every pixel of <paramref name="picture"/> that is not fully transparent (empty if there
    /// is none): drawing anything outside it with the picture would change nothing, so a frame draws only inside it.</summary>
    internal static Rectangle InkBox(Bitmap picture)
    {
        BitmapData data = picture.LockBits(new Rectangle(0, 0, picture.Width, picture.Height), ImageLockMode.ReadOnly, picture.PixelFormat);
        try
        {
            var row = new byte[picture.Width * 4];
            int left = picture.Width;
            int right = -1;
            int top = picture.Height;
            int bottom = -1;
            for (int y = 0; y < picture.Height; y++)
            {
                Marshal.Copy(data.Scan0 + (y * data.Stride), row, 0, row.Length);
                for (int x = 0; x < picture.Width; x++)
                {
                    if (row[(x * 4) + 3] != 0)
                    {
                        left = Math.Min(left, x);
                        right = Math.Max(right, x);
                        top = Math.Min(top, y);
                        bottom = y;
                    }
                }
            }

            return right < 0 ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
        }
        finally
        {
            picture.UnlockBits(data);
        }
    }

    private void FreeImages()
    {
        restImage?.Dispose();
        restImage = null;
        restKey = null;
        foreach ((_, Bitmap image, _) in codeImages)
        {
            image.Dispose();
        }

        codeImages.Clear();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            FreeImages();
            FreePaths();
        }

        base.Dispose(disposing);
    }

    private static double Approach(double current, double target, double by) =>
        current < target ? Math.Min(target, current + by) : Math.Max(target, current - by);

    private static double Smooth(double amount) => amount * amount * (3 - (2 * amount));
}

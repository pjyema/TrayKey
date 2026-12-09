// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tray.Tests;

/// <summary>
/// The panel's pulse: the driver on its frame clock, the tile that draws it, and what the panel must not do. A hundred beats lay nothing
/// out; a hidden panel reads no audio; a panel with the light off or motion off has the tile it always had.
/// </summary>
[Collection(WindowsCollection.Name)]
public class PulseLightPanelTests
{
    private const long CaptureBase = 500 * TimeSpan.TicksPerSecond;
    private const int Rate = 22050;

    /// <summary>A panel on a clock moved by hand, a buffer that is fed as that clock goes, and a pulse reading it.</summary>
    private sealed class Rig : IDisposable
    {
        private readonly SteppedTime time = new();
        private readonly Random random = new(1);
        private long appended;

        public Rig(bool animate = true, LightFollows follows = LightFollows.Beat)
        {
            Panel = new InfoPanel(time, () => true, () => CaptureBase + Panel!.Clock.Now.Ticks)
            {
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-32000, -32000),
                ShowInTaskbar = false,
                Opacity = 0,
            };
            Panel.Show();
            Buffer = new ListeningBuffer(Rate, 15);
            Follower = new FakePulseFollower(Rate);
            Pulse = new LivePulse(Buffer, Follower, new LivePulseOptions { MaxSecondsPerAdvance = 0.5 });
            Panel.ShowState(new PanelState
            {
                Capture = new CaptureStatus(true, "Speakers", CaptureProblem.None),
                Reading = new ListeningReading(
                    ListeningState.Listening, new KeyEstimate(KeyNotation.Parse("A minor"), 0.9, 0.95, true, 15), null, null, null,
                        WindowSeconds: 15, LevelDb: -20, TimeSpan.Zero, TimeSpan.Zero, false, TimeSpan.Zero),
                Animate = animate,
                LightFollows = follows,
            });
            Feed(2.0);                                   // the buffer holds music before the first frame, as it does when a panel opens
            for (int i = 0; i < 60; i++)
            {
                Frame();                                 // 2 s of frames: eased into motion, the key's settling glow over
            }
        }

        public InfoPanel Panel { get; }

        public ListeningBuffer Buffer { get; }

        public FakePulseFollower Follower { get; }

        public LivePulse Pulse { get; }

        /// <summary>The capture clock's seconds now: the panel's frame clock, which the panel's driver reads.</summary>
        public double Now => Panel.Clock.Now.TotalSeconds;

        /// <summary>The audio is stamped with the time it will play: a bit ahead of the frame that reads it.</summary>
        public void Feed(double untilSeconds)
        {
            int block = Rate / 100;
            while ((double)appended / Rate < untilSeconds)
            {
                float[] samples = [.. Enumerable.Range(0, block).Select(_ => (float)(0.2 * ((random.NextDouble() * 2) - 1)))];
                Buffer.Append(samples, (long)(appended * 1000.0 / Rate), CaptureBase + (long)(appended * (double)TimeSpan.TicksPerSecond / Rate));
                appended += block;
            }
        }

        /// <summary>One frame of the panel's clock: <paramref name="milliseconds"/> on (the old timer's 32, or 8.33 on a 120 Hz display), the buffer
        /// fed to 42 ms ahead of it, the clock ticked.</summary>
        public void Frame(double milliseconds = 32)
        {
            time.Advance(TimeSpan.FromMilliseconds(milliseconds));
            Feed(Now + 0.042);
            Panel.Clock.TickForTest();
        }

        public void Dispose() => Panel.Dispose();
    }

    [Theory]
    [InlineData(32)]
    [InlineData(8.33)]
    public void WithAPulse_TheTileGlowsOnTheBeats_AsTheDriverHandsItOver(double frameMilliseconds)
    {
        using var rig = new Rig();
        rig.Panel.UsePulse(rig.Pulse);

        int glows = 0;
        int brightest = 0;
        for (double end = rig.Now + 3.2; rig.Now < end;)
        {
            rig.Frame(frameMilliseconds);
            glows += rig.Panel.Tile.PulseGlowForTest > 0 ? 1 : 0;
            brightest = Math.Max(brightest, rig.Panel.Tile.PulseGlowForTest);
        }

        Assert.True(glows * frameMilliseconds > 640, $"{glows} frames of {frameMilliseconds} ms with a glow in 3 s");
        Assert.True(brightest >= TileLight.PulseAlpha * 0.5, $"the brightest glow was {brightest}");
        Assert.True(rig.Follower.TotalFed > 0);
    }

    [Fact]
    public void AHundredBeats_LayNothingOut()
    {
        using var rig = new Rig();
        rig.Panel.UsePulse(rig.Pulse);
        int layouts = rig.Panel.LayoutCount;

        // 7 s: more than a dozen beats; the 100 are the same frames on, and nothing in a frame lays out
        for (int i = 0; i < 220; i++)
        {
            rig.Frame();
        }

        Assert.Equal(layouts, rig.Panel.LayoutCount);
        Assert.True(rig.Panel.Clock.Frames >= 280, "the frames did run");
    }

    [Fact]
    public void WithNoPulse_TheTileIsToday_AndNothingReadsTheBuffer()
    {
        using var rig = new Rig();

        for (int i = 0; i < 60; i++)
        {
            rig.Frame();
        }

        Assert.Equal(0, rig.Panel.Tile.PulseGlowForTest);
        Assert.Equal(0, rig.Follower.TotalFed);
        Assert.Equal(1.0, rig.Panel.Tile.EnergyShareForTest, 9);
    }

    [Fact]
    public void WhenThePulseIsTakenAway_TheGlowGoesAndTheTileIsToday()
    {
        using var rig = new Rig();
        rig.Panel.UsePulse(rig.Pulse);
        for (int i = 0; i < 40; i++)
        {
            rig.Frame();
        }

        rig.Panel.UsePulse(null);
        rig.Frame();

        Assert.Equal(0, rig.Panel.Tile.PulseGlowForTest);
        Assert.Equal(1.0, rig.Panel.Tile.EnergyShareForTest, 9);
    }

    [Fact]
    public void AHiddenPanel_ReadsNoAudio_AndHasNoClockRunning()
    {
        using var rig = new Rig();
        rig.Panel.UsePulse(rig.Pulse);
        for (int i = 0; i < 20; i++)
        {
            rig.Frame();
        }

        rig.Panel.Hide();
        long fedWhenHidden = rig.Follower.TotalFed;
        // ten seconds of music go by, with nobody looking: a hidden panel's clock is stopped, so no frame runs
        rig.Feed(rig.Now + 10);

        Assert.False(rig.Panel.Clock.IsRunning);
        Assert.Equal(fedWhenHidden, rig.Follower.TotalFed);
        Assert.Equal(0, rig.Panel.Tile.PulseGlowForTest);
    }

    [Fact]
    public void WithMotionOff_ThePanelsTileIsStill_WhateverPulseItIsGiven()
    {
        using var rig = new Rig(animate: false);
        rig.Panel.UsePulse(rig.Pulse);

        for (int i = 0; i < 60; i++)
        {
            rig.Frame();
        }

        Assert.Equal(0, rig.Panel.Tile.PulseGlowForTest);
        Assert.Equal(TileMotion.Still, rig.Panel.Tile.Motion);
    }

    [Fact]
    public void WithTheLightOff_ThePanelsTileHasNoGlow_ButIsTodayWithMotionOn()
    {
        using var rig = new Rig(follows: LightFollows.Off);
        rig.Panel.UsePulse(rig.Pulse);

        for (int i = 0; i < 60; i++)
        {
            rig.Frame();
        }

        Assert.Equal(0, rig.Panel.Tile.PulseGlowForTest);
        Assert.Equal(TileMotion.Playing, rig.Panel.Tile.Motion);
    }

    public static TheoryData<bool, bool, bool, string, bool> Wanted() => new()
    {
        { true, true, true, "Beat", true },
        { true, true, true, "Peaks", true },
        { false, true, true, "Beat", false },          // the panel is hidden
        { true, false, true, "Beat", false },          // the person turned the animation off
        { true, true, false, "Beat", false },          // Windows' Animation effects are off
        { true, true, true, "Off", false },            // the light is off
        { false, false, false, "Off", false },
    };

    [Theory]
    [MemberData(nameof(Wanted))]
    public void ThePulseIsWanted_OnlyWhileTheLightCanBeSeenToMove(bool panelVisible, bool animate, bool windowsAnimates, string follows, bool wanted)
    {
        var settings = new TraySettings { AnimatePanel = animate, LightFollows = Enum.Parse<LightFollows>(follows) };

        Assert.Equal(wanted, TrayApplicationContext.PulseWanted(panelVisible, settings, windowsAnimates));
    }
}

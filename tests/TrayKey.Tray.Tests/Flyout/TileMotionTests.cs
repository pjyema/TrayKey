// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;
using TrayKey.Audio;

namespace TrayKey.Tray.Tests;

/// <summary>What the panel's key tile does for each reading, and that it never costs the panel a layout.</summary>
[Collection(WindowsCollection.Name)]
public class TileMotionTests
{
    private static ListeningReading Reading(ListeningState state, bool settled, bool withKey = true) => new(
        state,
        withKey ? new KeyEstimate(KeyNotation.Parse("A minor"), 0.9, 0.95, settled, 15) : null,
        null, null, null, WindowSeconds: 15, LevelDb: -20, TimeSpan.Zero, TimeSpan.Zero, false, TimeSpan.Zero);

    private static PanelState With(ListeningReading? reading, bool animate = true, bool paused = false) => new()
    {
        Capture = new CaptureStatus(true, "Speakers", CaptureProblem.None),
        Reading = reading,
        Animate = animate,
        Paused = paused,
    };

    private static InfoPanel ShownOffScreen(TimeProvider? time = null)
    {
        var panel = new InfoPanel(time, () => true)
        {
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000),
            ShowInTaskbar = false,
            Opacity = 0,
        };
        panel.Show();
        return panel;
    }

    public static TheoryData<ListeningState, bool, bool, bool, string> Table() => new()
    {
        { ListeningState.Listening, true, true, false, "Playing" },       // playing, the key settled
        { ListeningState.Listening, false, true, false, "Searching" },    // playing, the key still being found
        { ListeningState.Buffering, false, false, false, "Searching" },   // music, not yet enough of it
        { ListeningState.Quiet, true, true, false, "Resting" },           // a rest inside a track the session plays
        { ListeningState.Quiet, false, false, false, "Still" },           // a rest with nothing held
        { ListeningState.Idle, true, true, false, "Still" },              // "Last heard"
        { ListeningState.Listening, true, true, true, "Still" },          // paused
    };

    [Theory]
    [MemberData(nameof(Table))]
    public void TheTile_DoesWhatTheReadingSays(ListeningState state, bool settled, bool withKey, bool paused, string expected)
    {
        using InfoPanel panel = ShownOffScreen();

        panel.ShowState(With(Reading(state, settled, withKey), paused: paused));

        Assert.Equal(expected, panel.Tile.Motion.ToString());       // the enum is internal: a public test class names it by its name
    }

    [Fact]
    public void WithNoReading_TheTileIsStill()
    {
        using InfoPanel panel = ShownOffScreen();

        panel.ShowState(With(null));

        Assert.Equal(TileMotion.Still, panel.Tile.Motion);
    }

    [Theory]
    [MemberData(nameof(Table))]
    public void WithMotionOff_TheTileIsAlwaysStill(ListeningState state, bool settled, bool withKey, bool paused, string ignored)
    {
        _ = ignored;
        using InfoPanel panel = ShownOffScreen();

        panel.ShowState(With(Reading(state, settled, withKey), animate: false, paused: paused));

        Assert.Equal(TileMotion.Still, panel.Tile.Motion);
        Assert.False(panel.Tile.Animate);
    }

    [Fact]
    public void AKeyThatSettles_MovesTheTileFromSearchingToPlaying()
    {
        using InfoPanel panel = ShownOffScreen();
        panel.ShowState(With(Reading(ListeningState.Listening, settled: false)));
        Assert.Equal(TileMotion.Searching, panel.Tile.Motion);

        panel.ShowState(With(Reading(ListeningState.Listening, settled: true)));

        Assert.Equal(TileMotion.Playing, panel.Tile.Motion);
    }

    [Fact]
    public void ATileInMotion_NeverLaysOutThePanel_AndAHiddenPanelStartsNoClock()
    {
        var time = new SteppedTime();
        using InfoPanel panel = ShownOffScreen(time);
        panel.ShowState(With(Reading(ListeningState.Listening, settled: true)));
        int layouts = panel.LayoutCount;

        for (int frame = 0; frame < 100; frame++)
        {
            time.Advance(TimeSpan.FromMilliseconds(32));
            panel.Clock.TickForTest();
        }

        Assert.Equal(layouts, panel.LayoutCount);          // a frame draws into what it has
        Assert.True(panel.Clock.IsRunning, "and while music plays the tile turns, so the clock runs");

        panel.Hide();
        Assert.False(panel.Clock.IsRunning, "hidden, nothing runs");
    }

    [Fact]
    public void HidingARunningPanel_EndsTheFrameThread()
    {
        using InfoPanel panel = ShownOffScreen();          // the real frame source: the display's own clock, on a thread
        panel.ShowState(With(Reading(ListeningState.Listening, settled: true)));
        Assert.True(panel.Clock.IsRunning);
        Assert.True(panel.Clock.HasThreadForTest);

        panel.Hide();

        Assert.False(panel.Clock.IsRunning);
        var waited = Stopwatch.StartNew();
        while (panel.Clock.HasThreadForTest && waited.ElapsedMilliseconds < 500)
        {
            Thread.Sleep(5);
        }

        Assert.False(panel.Clock.HasThreadForTest, "a hidden panel has no frame thread");
    }

    [Fact]
    public void WhenTheMusicStops_TheTileEasesBackToTodaysBadge_AndTheClockStops()
    {
        var time = new SteppedTime();
        using InfoPanel panel = ShownOffScreen(time);
        panel.ShowState(With(Reading(ListeningState.Listening, settled: true)));
        for (int frame = 0; frame < 30; frame++)
        {
            time.Advance(TimeSpan.FromMilliseconds(32));
            panel.Clock.TickForTest();
        }

        panel.ShowState(With(Reading(ListeningState.Idle, settled: true)));                  // the music stopped: "Last heard"
        for (int frame = 0; frame < 40; frame++)
        {
            time.Advance(TimeSpan.FromMilliseconds(32));
            panel.Clock.TickForTest();
        }

        Assert.Equal(0, panel.Tile.MotionShareForTest);
        Assert.False(panel.Clock.IsRunning, "a still tile and still bars: nothing asks for frames");
    }
}

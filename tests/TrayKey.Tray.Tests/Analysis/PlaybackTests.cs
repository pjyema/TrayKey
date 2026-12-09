// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>Playing the song in the window: the playhead follows the player, nothing runs while paused or hidden, and listening is told.</summary>
[Collection(WindowsCollection.Name)]
public sealed class PlaybackTests
{
    private static AnalysisWindow Done(
        FakeFilePlayback fake, bool windowsAnimates = true, List<bool>? told = null, SteppedTime? time = null, SongReport? report = null)
    {
        var bindings = new AnalysisBindings(
            () => new TraySettings(), () => KeyDetectionMode.Full, () => KeyCertaintyScale.Fused,
            () => throw new InvalidOperationException("no parts"), (_, _) => { })
        {
            NewPlayer = () => fake,
        };
        AnalysisWindow window = OffScreen.Shown(new AnalysisWindow(bindings, time ?? new SteppedTime(), () => windowsAnimates));
        if (told is not null)
        {
            window.PlayingChanged += (_, playing) => told.Add(playing);
        }

        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(report ?? SnapshotRunner.AnalysisReport());
        return window;
    }

    private static PitchProfile Notes(params double[] energies) =>
        PitchProfile.TryCreate(energies, out PitchProfile? profile) ? profile! : throw new InvalidOperationException("Not a profile.");

    /// <summary>A song with beats every half second whose notes change at 10 s: one chord's notes before, another's after.</summary>
    private static SongReport WithChangingNotes()
    {
        PitchProfile before = Notes(1, 0.1, 0.1, 0.1, 0.8, 0.1, 0.1, 0.7, 0.1, 0.1, 0.1, 0.1);
        PitchProfile after = Notes(0.1, 0.1, 0.9, 0.1, 0.1, 1, 0.1, 0.1, 0.1, 0.8, 0.1, 0.1);
        PitchProfile?[] profiles = [.. Enumerable.Range(0, 1400).Select(i => i * NotesTimeline.IntervalSeconds < 10 ? before : after)];
        return SnapshotRunner.AnalysisReport(beats: true) with { Notes = new NotesTimeline(profiles) };
    }

    /// <summary>Frames of a stepped clock, 16 ms each, until it stops by itself or <paramref name="most"/> have passed.</summary>
    private static int Frames(AnalysisWindow window, SteppedTime time, int most)
    {
        int frames = 0;
        while (frames < most && window.Clock.IsRunning)
        {
            time.Advance(TimeSpan.FromMilliseconds(16));
            window.Clock.TickForTest();
            frames++;
        }

        return frames;
    }

    private static T Find<T>(Control root, string name) where T : Control => (T)root.Controls.Find(name, searchAllChildren: true).Single();

    [Theory]
    [InlineData(false, true, true, "None")]
    [InlineData(true, false, true, "None")]
    [InlineData(true, true, true, "Clock")]
    [InlineData(true, true, false, "Timer")]
    public void WhatMovesThePlayhead_DependsOnPlayingBeingSeenAndMotion(bool playing, bool onScreen, bool motion, string expected) =>
        Assert.Equal(expected, AnalysisWindow.FollowFor(playing, onScreen, motion).ToString());

    [Fact]
    public void TheTimerStepsEveryTwoHundredMilliseconds() => Assert.Equal(200, AnalysisWindow.TimerMilliseconds);

    [Fact]
    public void Play_StartsThePlayer_TellsTheTray_AndThePlayheadFollowsIt()
    {
        var fake = new FakeFilePlayback { Duration = 274 };
        var told = new List<bool>();
        using AnalysisWindow window = Done(fake, told: told);

        window.TogglePlayback();
        Assert.True(fake.IsPlaying);
        Assert.Equal(@"C:\music\Strobe.flac", fake.Path);
        Assert.Equal([true], told);
        Assert.Equal(PlaybackFollow.Clock, window.Following);

        fake.Advance(75);
        Assert.True(window.StepPlayhead());
        Assert.Equal(75, Find<WaveformStrip>(window, "AnalysisWaveform").PlayheadSeconds);
        Assert.Equal(75, Find<ChordTimeline>(window, "AnalysisChordTimeline").PlayheadSeconds);
        Assert.Equal("1:15 / 4:34", window.Transport.PositionText);
    }

    [Fact]
    public void WithMotionOff_ATimerFollowsInstead()
    {
        using AnalysisWindow window = Done(new FakeFilePlayback(), windowsAnimates: false);
        window.TogglePlayback();
        Assert.Equal(PlaybackFollow.Timer, window.Following);
    }

    [Fact]
    public void Pause_StopsFollowing_AndTellsTheTray()
    {
        var told = new List<bool>();
        using AnalysisWindow window = Done(new FakeFilePlayback(), told: told);
        window.TogglePlayback();
        window.TogglePlayback();

        Assert.False(window.IsPlaying);
        Assert.Equal(PlaybackFollow.None, window.Following);
        Assert.False(window.StepPlayhead());
        Assert.Equal([true, false], told);
    }

    [Fact]
    public void Minimising_StopsFollowing_AndRestoringStartsAgain()
    {
        using AnalysisWindow window = Done(new FakeFilePlayback());
        window.TogglePlayback();

        window.WindowState = FormWindowState.Minimized;
        window.UpdateFollow();
        Assert.Equal(PlaybackFollow.None, window.Following);
        Assert.True(window.IsPlaying);       // the sound goes on; only the picture waits

        window.WindowState = FormWindowState.Normal;
        window.UpdateFollow();
        Assert.Equal(PlaybackFollow.Clock, window.Following);
    }

    [Fact]
    public void TheEndOfTheSong_IsAPause_WithThePlayheadAtTheEnd_AndPlayAgainStartsOver()
    {
        var fake = new FakeFilePlayback { Duration = 10 };
        var told = new List<bool>();
        using AnalysisWindow window = Done(fake, told: told);
        window.TogglePlayback();
        fake.Advance(10);
        fake.End();
        for (int i = 0; i < 100 && window.IsPlaying; i++)
        {
            Application.DoEvents();
            Thread.Sleep(5);
        }

        Assert.False(window.IsPlaying);
        Assert.Equal([true, false], told);

        window.TogglePlayback();
        Assert.Equal(0, fake.Position);
        Assert.True(fake.IsPlaying);
    }

    [Fact]
    public void SkipAndSeek_MoveThePlayer_AndStayInsideTheSong()
    {
        var fake = new FakeFilePlayback { Duration = 274 };
        using AnalysisWindow window = Done(fake);
        window.Skip(5);
        Assert.Equal(5, fake.Position);
        window.Skip(-30);
        Assert.Equal(0, fake.Position);
        window.SeekTo(9999);
        Assert.Equal(274, fake.Position);
        Assert.False(fake.IsPlaying);       // seeking never starts the sound
    }

    [Fact]
    public void AClickOnAChordBlock_SeeksToItsStart_AndNeverStartsTheSound()
    {
        var fake = new FakeFilePlayback { Duration = 274 };
        using AnalysisWindow window = Done(fake);
        var timeline = Find<ChordTimeline>(window, "AnalysisChordTimeline");
        double start = SnapshotRunner.AnalysisReport().Chords![1].StartSeconds;
        int row = timeline.LogicalToDeviceUnits(ChordTimeline.LogicalRulerHeight) + 5;

        timeline.MouseDownAt(MouseButtons.Left, new Point(timeline.Geometry.XOf(start + 1), row));

        Assert.Equal(start, fake.Position);
        Assert.False(fake.IsPlaying);
        Assert.Equal(1, timeline.SelectedIndex);
        Assert.Equal(start, timeline.PlayheadSeconds);
        Assert.Equal(start, Find<WaveformStrip>(window, "AnalysisWaveform").PlayheadSeconds);
    }

    [Fact]
    public void ShiftEnterOnAChord_StartsTheSongThere_AndWhilePlayingOnlyMovesIt()
    {
        var fake = new FakeFilePlayback { Duration = 274 };
        var told = new List<bool>();
        using AnalysisWindow window = Done(fake, told: told);
        var timeline = Find<ChordTimeline>(window, "AnalysisChordTimeline");
        IReadOnlyList<ChordSegment> chords = SnapshotRunner.AnalysisReport().Chords!;

        timeline.SelectedIndex = 2;
        timeline.Press(Keys.Enter, shift: true);

        Assert.True(fake.IsPlaying);
        Assert.Equal(chords[2].StartSeconds, fake.Position);       // the player's position was reset by opening it: the seek came after
        Assert.Equal([true], told);

        timeline.SelectedIndex = 4;
        timeline.Press(Keys.Enter, shift: true);

        Assert.True(fake.IsPlaying);
        Assert.Equal(chords[4].StartSeconds, fake.Position);
        Assert.Equal([true], told);       // it was already playing: nothing started again
    }

    [Fact]
    public void ShiftEnter_ForASongThatCannotBePlayed_LeavesTheWindowQuiet()
    {
        var bindings = new AnalysisBindings(
            () => new TraySettings(), () => KeyDetectionMode.Full, () => KeyCertaintyScale.Fused,
            () => throw new InvalidOperationException("no parts"), (_, _) => { })
        {
            NewPlayer = () => throw new InvalidOperationException("no device"),
        };
        using AnalysisWindow window = OffScreen.Shown(new AnalysisWindow(bindings, new SteppedTime(), () => true));
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport());
        var timeline = Find<ChordTimeline>(window, "AnalysisChordTimeline");

        timeline.SelectedIndex = 2;
        timeline.Press(Keys.Enter, shift: true);

        Assert.False(window.IsPlaying);
    }

    [Fact]
    public void ASeek_BringsTheViewToThePlayhead_EvenAfterAPersonScrolledAway()
    {
        var fake = new FakeFilePlayback { Duration = 274 };
        using AnalysisWindow window = Done(fake);
        var timeline = Find<ChordTimeline>(window, "AnalysisChordTimeline");
        window.TogglePlayback();
        window.SeekTo(200);
        Assert.True(timeline.Geometry.OffsetSeconds <= 200 && 200 <= timeline.Geometry.OffsetSeconds + timeline.Geometry.ViewSeconds);

        timeline.Press(Keys.Home);       // the selection moves to the first chord and the view with it: the playhead is out of view
        Assert.Equal(0, timeline.Geometry.OffsetSeconds);
        fake.Advance(1);
        window.StepPlayhead();
        Assert.Equal(0, timeline.Geometry.OffsetSeconds);       // the view stays where the person put it

        window.SeekTo(210);
        Assert.True(timeline.Geometry.OffsetSeconds <= 210 && 210 <= timeline.Geometry.OffsetSeconds + timeline.Geometry.ViewSeconds);
    }

    [Fact]
    public void ThePlayheadMoving_NeverLaysTheWindowOut_AndTheSoundingBlockFollowsIt()
    {
        var fake = new FakeFilePlayback { Duration = 274 };
        using AnalysisWindow window = Done(fake);
        var timeline = Find<ChordTimeline>(window, "AnalysisChordTimeline");
        window.TogglePlayback();
        int layouts = window.LayoutCount;

        for (int step = 0; step < 100; step++)
        {
            fake.Advance(2);
            window.StepPlayhead();
        }

        Assert.Equal(layouts, window.LayoutCount);
        Assert.Equal(SnapshotRunner.AnalysisReport().Chords!.Count(chord => chord.StartSeconds <= 200) - 1, timeline.SoundingIndex);
    }

    [Fact]
    public void AnotherSong_StopsThePlayer_AndLetsListeningGo()
    {
        var fake = new FakeFilePlayback();
        var told = new List<bool>();
        using AnalysisWindow window = Done(fake, told: told);
        window.TogglePlayback();

        window.ShowAnalysing(@"C:\music\Other.flac");

        Assert.True(fake.Disposed);
        Assert.False(window.IsPlaying);
        Assert.Equal([true, false], told);
    }

    [Fact]
    public void ClosingTheWindow_StopsThePlayer_AndLetsListeningGo()
    {
        var fake = new FakeFilePlayback();
        var told = new List<bool>();
        AnalysisWindow window = Done(fake, told: told);
        window.TogglePlayback();

        window.Close();
        window.Dispose();

        Assert.True(fake.Disposed);
        Assert.Equal([true, false], told);
    }

    [Fact]
    public void ASongThatCannotBePlayed_LeavesTheWindowQuiet()
    {
        var bindings = new AnalysisBindings(
            () => new TraySettings(), () => KeyDetectionMode.Full, () => KeyCertaintyScale.Fused,
            () => throw new InvalidOperationException("no parts"), (_, _) => { })
        {
            NewPlayer = () => throw new InvalidOperationException("no device"),
        };
        using AnalysisWindow window = OffScreen.Shown(new AnalysisWindow(bindings, new SteppedTime(), () => true));
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport());

        window.TogglePlayback();
        Assert.False(window.IsPlaying);
    }

    [Fact]
    public void WhilePlayingWithMotion_TheNotesGlide()
    {
        var time = new SteppedTime();
        var fake = new FakeFilePlayback { Duration = 274 };
        using AnalysisWindow window = Done(fake, time: time, report: WithChangingNotes());
        Frames(window, time, 400);
        window.TogglePlayback();
        window.SeekTo(9.8);
        Frames(window, time, 1);
        fake.Advance(0.4);        // 10.2 s: the notes are another chord's now
        float[] before = [.. window.Notes.ShownForTest];

        window.StepPlayhead();
        time.Advance(TimeSpan.FromMilliseconds(16));
        window.Clock.TickForTest();
        time.Advance(TimeSpan.FromMilliseconds(16));
        window.Clock.TickForTest();
        float[] midway = [.. window.Notes.ShownForTest];
        for (int frame = 0; frame < 200; frame++)
        {
            time.Advance(TimeSpan.FromMilliseconds(16));
            window.Clock.TickForTest();
        }

        float[] after = [.. window.Notes.ShownForTest];
        int bar = Enumerable.Range(0, before.Length).MaxBy(i => Math.Abs(after[i] - before[i]));
        Assert.True(Math.Abs(after[bar] - before[bar]) > 0.2, "the two chords have different notes");
        Assert.NotEqual(after[bar], midway[bar]);       // not there yet: it was a glide, not a jump
        Assert.True(
            midway[bar] > Math.Min(before[bar], after[bar]) && midway[bar] < Math.Max(before[bar], after[bar]),
            $"{before[bar]} -> {midway[bar]} -> {after[bar]}");
    }

    [Fact]
    public void WhilePlayingWithMotion_TheTileGetsThePulse_AndNotWhenPaused()
    {
        var time = new SteppedTime();
        var fake = new FakeFilePlayback { Duration = 274 };
        using AnalysisWindow window = Done(fake, time: time, report: SnapshotRunner.AnalysisReport(beats: true));
        Frames(window, time, 400);
        window.TogglePlayback();
        window.SeekTo(10.1);        // a tenth of a second after a beat
        int most = 0;
        for (int frame = 0; frame < 30; frame++)
        {
            time.Advance(TimeSpan.FromMilliseconds(16));
            window.Clock.TickForTest();
            most = Math.Max(most, window.Tile.PulseGlowForTest);
        }

        Assert.True(most > 0, "the tile never glowed on a beat while the song played");
        Assert.Equal(TileMotion.Playing, window.Tile.Motion);

        window.TogglePlayback();
        time.Advance(TimeSpan.FromMilliseconds(16));
        window.Clock.TickForTest();
        Assert.Equal(0, window.Tile.PulseGlowForTest);
        Assert.Equal(TileMotion.Still, window.Tile.Motion);
    }

    [Fact]
    public void WithMotionOff_NoClockRuns_AndTheNotesJump()
    {
        var fake = new FakeFilePlayback { Duration = 274 };
        using AnalysisWindow window = Done(fake, windowsAnimates: false, report: WithChangingNotes());
        window.TogglePlayback();
        window.SeekTo(9.8);
        float[] before = [.. window.Notes.ShownForTest];

        fake.Advance(0.4);
        window.StepPlayhead();

        float[] after = [.. window.Notes.ShownForTest];
        Assert.NotEqual(before, after);       // they are already where they are going
        Assert.False(window.Clock.IsRunning);
        Assert.False(window.Clock.HasThreadForTest);
        Assert.Equal(0, window.Tile.PulseGlowForTest);
        Assert.Equal(PlaybackFollow.Timer, window.Following);
    }

    [Fact]
    public void TheDriver_NeverKeepsTheClockRunning()
    {
        var time = new SteppedTime();
        var fake = new FakeFilePlayback { Duration = 274 };
        using AnalysisWindow window = Done(fake, time: time, report: WithChangingNotes());
        window.TogglePlayback();
        window.SeekTo(9.8);
        Frames(window, time, 20);
        Assert.True(window.Clock.IsRunning);

        window.TogglePlayback();

        // Paused: the notes land and the tile's light comes to rest, and then the clock stops by itself.
        Assert.True(Frames(window, time, 600) < 600, "the clock was still running 600 frames after the pause");
        Assert.False(window.Clock.IsRunning);
    }
}

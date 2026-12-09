// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tray.Tests;

/// <summary>
/// The bars of the notes view move to a new height instead of jumping, only when the panel is on screen and allowed to, and
/// a panel that is hidden or still costs no timer. The panel is shown the way the tray shows it but invisible and off screen; the
/// clock is stepped by hand from a time source the test moves.
/// </summary>
[Collection(WindowsCollection.Name)]
public class NotesMotionTests
{
    private static PitchProfile Profile(params double[] energies) =>
        PitchProfile.TryCreate(energies, out PitchProfile? profile) ? profile! : throw new InvalidOperationException("Not a profile.");

    private static readonly PitchProfile AMinor = Profile(0.55, 0.05, 0.5, 0.06, 0.95, 0.4, 0.05, 0.5, 0.28, 1.0, 0.06, 0.45);

    /// <summary>E leads, and A (the strongest note of <see cref="AMinor"/>) is far behind: A has a long way to fall.</summary>
    private static readonly PitchProfile EStrong = Profile(0.05, 0.05, 0.05, 0.05, 1.0, 0.05, 0.05, 0.5, 0.05, 0.2, 0.05, 0.05);

    /// <summary>
    /// The panel with a settled key and these notes. While music is <i>listening</i> the key tile turns, and keeps the clock going; a test that
    /// is about the notes alone, and about the clock stopping, asks for <see cref="ListeningState.Idle"/> ("Last heard"), where nothing turns.
    /// </summary>
    private static PanelState Playing(PitchProfile profile, bool animate, ListeningState state = ListeningState.Listening) => new()
    {
        Capture = new CaptureStatus(true, "Speakers", CaptureProblem.None),
        Reading = new ListeningReading(
            state,
            new KeyEstimate(KeyNotation.Parse("A minor"), 0.9, 0.95, true, 15),
            null, null, null, WindowSeconds: 15, LevelDb: -20, TimeSpan.Zero, TimeSpan.Zero, false, TimeSpan.Zero),
        Pitch = profile,
        Animate = animate,
    };

    private static InfoPanel ShownOffScreen(TimeProvider time)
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

    private static NotesView NotesOf(InfoPanel panel) => panel.Controls.Cast<Control>().SelectMany(Flatten).OfType<NotesView>().Single();

    private static IEnumerable<Control> Flatten(Control root) => root.Controls.Cast<Control>().SelectMany(Flatten).Prepend(root);

    private static float[] Heights(PitchProfile profile) => [.. Enumerable.Range(0, PitchProfile.Count).Select(i => profile[i])];

    [Fact]
    public void WithMotionOff_TheBarsAreAtTheProfileRightAfterItIsSet()
    {
        using InfoPanel panel = ShownOffScreen(new SteppedTime());

        panel.ShowState(Playing(AMinor, animate: false));

        Assert.Equal(Heights(AMinor), NotesOf(panel).ShownForTest);
        Assert.False(panel.Clock.IsRunning, "nothing moves, so no clock");
    }

    [Fact]
    public void WithWindowsAnimationOff_TheBarsJump_WhateverThePersonAllows()
    {
        var panel = new InfoPanel(new SteppedTime(), () => false)
        {
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000),
            ShowInTaskbar = false,
            Opacity = 0,
        };
        using (panel)
        {
            panel.Show();

            panel.ShowState(Playing(AMinor, animate: true));      // the person allows it; Windows' Animation effects does not

            Assert.Equal(Heights(AMinor), NotesOf(panel).ShownForTest);
            Assert.False(panel.Clock.IsRunning, "nothing moves, so no clock");
        }
    }

    [Fact]
    public void WithMotionOn_TheBarsStartAtNothing_AndReachTheProfileWithinASecond()
    {
        var time = new SteppedTime();
        using InfoPanel panel = ShownOffScreen(time);

        panel.ShowState(Playing(AMinor, animate: true, ListeningState.Idle));
        NotesView notes = NotesOf(panel);

        Assert.All(notes.ShownForTest, height => Assert.Equal(0f, height));      // unchanged until a frame: they rise from nothing
        Assert.True(panel.Clock.IsRunning, "and the clock is on");

        // real frames: the tile's own cross-fade, at most a quarter second a frame, is over too
        Frames(panel, time, TimeSpan.FromSeconds(1), frames: 10);

        float[] expected = Heights(AMinor);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.InRange(notes.ShownForTest[i], expected[i] - 0.01f, expected[i] + 0.01f);
        }

        Assert.False(notes.Step(panel.Clock.Now), "and then nothing is moving");
        Assert.False(panel.Clock.IsRunning, "so the clock stopped itself");
    }

    [Fact]
    public void TheBarsEaseThere_TheyDoNotJump()
    {
        var time = new SteppedTime();
        using InfoPanel panel = ShownOffScreen(time);
        panel.ShowState(Playing(AMinor, animate: true));
        NotesView notes = NotesOf(panel);

        time.Advance(TimeSpan.FromMilliseconds(32));      // one frame
        panel.Clock.TickForTest();

        int strongest = Array.IndexOf(Heights(AMinor), 1f);
        Assert.InRange(notes.ShownForTest[strongest], 0.05f, 0.95f);       // on its way, not there and not still at nothing
        Assert.True(panel.Clock.IsRunning);
    }

    [Fact]
    public void ABarGlides_UpAndDownAlike_WithoutAKick()
    {
        var time = new SteppedTime();
        using InfoPanel panel = ShownOffScreen(time);
        panel.ShowState(Playing(AMinor, animate: true));
        time.Advance(TimeSpan.FromSeconds(2));
        panel.Clock.TickForTest();
        NotesView notes = NotesOf(panel);
        int a = Array.IndexOf(Heights(AMinor), 1f);
        Assert.Equal(1f, notes.ShownForTest[a]);
        float[] before = [.. notes.ShownForTest];

        panel.UpdateNotes(EStrong);           // A falls from 1 to 0.2; E, which was at 0.95, rises
        time.Advance(TimeSpan.FromMilliseconds(33));
        panel.Clock.TickForTest();

        float[] target = Heights(EStrong);
        for (int i = 0; i < target.Length; i++)
        {
            float gap = Math.Abs(target[i] - before[i]);
            if (gap >= 0.2f)
            {
                float moved = Math.Abs(notes.ShownForTest[i] - before[i]);
                Assert.True(moved < 0.12f * gap, $"bar {i} moved {moved / gap:P0} of its way in one frame; a spring starts gently, a kick does not");
            }
        }
    }

    [Fact]
    public void ARiseAndAFallOfTheSameSize_TakeTheSameTime()
    {
        PitchProfile low = Profile(0.2, 0.5, 0.5, 0.5, 1.0, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5);       // C low, E high
        PitchProfile high = Profile(1.0, 0.5, 0.5, 0.5, 0.2, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5);      // C rises by 0.8 and E falls by 0.8
        var time = new SteppedTime();
        using InfoPanel panel = ShownOffScreen(time);
        panel.ShowState(Playing(low, animate: true));
        time.Advance(TimeSpan.FromSeconds(2));
        panel.Clock.TickForTest();
        NotesView notes = NotesOf(panel);

        panel.UpdateNotes(high);
        int? rose = null;
        int? fell = null;
        for (int frame = 1; frame <= 60; frame++)
        {
            time.Advance(TimeSpan.FromMilliseconds(33));
            panel.Clock.TickForTest();
            rose ??= notes.ShownForTest[0] >= 0.2f + (0.63f * 0.8f) ? frame : null;
            fell ??= notes.ShownForTest[4] <= 1f - (0.63f * 0.8f) ? frame : null;
        }

        Assert.NotNull(rose);
        Assert.NotNull(fell);
        Assert.InRange(rose.Value - fell.Value, -1, 1);       // one pace, up and down
    }

    [Fact]
    public void TurningMotionOffWhileMoving_LandsTheBarsAtOnce()
    {
        var time = new SteppedTime();
        using InfoPanel panel = ShownOffScreen(time);
        panel.ShowState(Playing(EStrong, animate: true));
        panel.ShowState(Playing(AMinor, animate: true));
        time.Advance(TimeSpan.FromMilliseconds(32));
        panel.Clock.TickForTest();
        NotesView notes = NotesOf(panel);
        Assert.NotEqual(Heights(AMinor), notes.ShownForTest);

        panel.ShowState(Playing(AMinor, animate: false));           // the person switched it off, or Windows did

        Assert.Equal(Heights(AMinor), notes.ShownForTest);
    }

    [Fact]
    public void AHiddenPanel_HasNoClockRunning_AndHidingOneStopsIt()
    {
        var time = new SteppedTime();
        using var hidden = new InfoPanel(time, () => true);
        hidden.ShowState(Playing(AMinor, animate: true));
        hidden.LayOutPending();
        Assert.False(hidden.Clock.IsRunning, "never shown");

        using InfoPanel shown = ShownOffScreen(time);
        shown.ShowState(Playing(AMinor, animate: true));
        Assert.True(shown.Clock.IsRunning);

        shown.Hide();

        Assert.False(shown.Clock.IsRunning, "a hidden panel has no timer");
    }

    [Fact]
    public void ANewProfile_MovesTheBarsWithoutLayingAnythingOut()
    {
        var time = new SteppedTime();
        using InfoPanel panel = ShownOffScreen(time);
        panel.ShowState(Playing(AMinor, animate: true));
        time.Advance(TimeSpan.FromSeconds(1));
        panel.Clock.TickForTest();
        int layouts = panel.LayoutCount;

        panel.UpdateNotes(EStrong);
        for (int frame = 0; frame < 20; frame++)
        {
            time.Advance(TimeSpan.FromMilliseconds(32));
            panel.Clock.TickForTest();
        }

        Assert.Equal(layouts, panel.LayoutCount);       // a frame draws into what it has: it never lays out
    }

    /// <summary>The panel playing A minor music (the 15 s view), settled, with motion on: the state the live notes join.</summary>
    private static (InfoPanel Panel, SteppedTime Time, NotesView Notes) SettledOnAMinor()
    {
        var time = new SteppedTime();
        InfoPanel panel = ShownOffScreen(time);
        panel.ShowState(Playing(AMinor, animate: true, ListeningState.Idle));
        time.Advance(TimeSpan.FromSeconds(2));
        panel.Clock.TickForTest();
        return (panel, time, NotesOf(panel));
    }

    /// <summary>Steps the clock through <paramref name="total"/> in equal frames, feeding <paramref name="live"/> before each as the live
    /// loop would (a stream that stops is stale after a second).</summary>
    private static void Frames(InfoPanel panel, SteppedTime time, TimeSpan total, int frames = 1, PitchProfile? live = null)
    {
        for (int i = 0; i < frames; i++)
        {
            if (live is not null)
            {
                panel.ShowLiveNotes(live);
            }

            time.Advance(total / frames);
            panel.Clock.TickForTest();
        }
    }

    [Fact]
    public void LiveNotes_MoveTheBars_AndTheLongViewWaitsBehindThem()
    {
        (InfoPanel panel, SteppedTime time, NotesView notes) = SettledOnAMinor();
        using (panel)
        {
            Assert.False(notes.FollowsLiveNotesForTest);      // no live notes: the bars are the long view

            // a fall of 0.8 takes about 2.5 s to land within a hundredth
            Frames(panel, time, TimeSpan.FromSeconds(3), frames: 30, live: EStrong);

            float[] live = Heights(EStrong);
            for (int i = 0; i < live.Length; i++)
            {
                Assert.InRange(notes.ShownForTest[i], live[i] - 0.01f, live[i] + 0.01f);           // the bars are what was just heard
            }

            Assert.True(notes.FollowsLiveNotesForTest);
            Assert.True(panel.Clock.IsRunning, "while live notes keep coming there is always a next frame");

            panel.ShowLiveNotes(null);
            Frames(panel, time, TimeSpan.FromSeconds(4), frames: 40);
            Assert.Equal(Heights(AMinor), notes.ShownForTest);      // the long view was waiting behind them
        }
    }

    [Fact]
    public void WhenTheLiveNotesEnd_TheBarsAreTheLongViewAgain()
    {
        (InfoPanel panel, SteppedTime time, NotesView notes) = SettledOnAMinor();
        using (panel)
        {
            Frames(panel, time, TimeSpan.FromSeconds(1), frames: 20, live: EStrong);

            panel.ShowLiveNotes(null);                       // nothing playing, or not enough music yet
            Frames(panel, time, TimeSpan.FromSeconds(4), frames: 40);

            Assert.Equal(Heights(AMinor), notes.ShownForTest);
            Assert.False(notes.FollowsLiveNotesForTest);
            Assert.False(panel.Clock.IsRunning, "nothing moves and nothing is live: the clock stopped itself");
        }
    }

    [Fact]
    public void ALiveStreamThatSimplyStops_IsNoticedAfterASecond()
    {
        (InfoPanel panel, SteppedTime time, NotesView notes) = SettledOnAMinor();
        using (panel)
        {
            panel.ShowLiveNotes(EStrong);
            Frames(panel, time, TimeSpan.FromMilliseconds(800), frames: 16);      // fed once, at the start: 0.8 s later it is still good
            Assert.True(notes.FollowsLiveNotesForTest);

            Frames(panel, time, TimeSpan.FromMilliseconds(400), frames: 8);              // the live loop died: nothing new came for 1.2 s

            Assert.False(notes.FollowsLiveNotesForTest);
            Frames(panel, time, TimeSpan.FromSeconds(4), frames: 40);
            Assert.Equal(Heights(AMinor), notes.ShownForTest);
        }
    }

    [Fact]
    public void WithMotionOff_TheLiveNotesAreIgnored_AndTheViewIsToday()
    {
        var time = new SteppedTime();
        using InfoPanel panel = ShownOffScreen(time);
        panel.ShowState(Playing(AMinor, animate: false));
        NotesView notes = NotesOf(panel);

        panel.ShowLiveNotes(EStrong);
        Frames(panel, time, TimeSpan.FromSeconds(1), frames: 10);

        Assert.Equal(Heights(AMinor), notes.ShownForTest);
        Assert.False(notes.FollowsLiveNotesForTest);
        Assert.False(panel.Clock.IsRunning);
    }

    [Fact]
    public void ANewLongView_DoesNotMoveTheLiveBars()
    {
        (InfoPanel panel, SteppedTime time, NotesView notes) = SettledOnAMinor();
        using (panel)
        {
            Frames(panel, time, TimeSpan.FromSeconds(3), frames: 30, live: EStrong);
            float[] bars = [.. notes.ShownForTest];

            panel.ShowState(Playing(EStrong, animate: true));                            // the key's analysis brought a new 15 s view
            Frames(panel, time, TimeSpan.FromSeconds(3), frames: 30, live: EStrong);

            Assert.Equal(bars, notes.ShownForTest);
            Assert.True(notes.FollowsLiveNotesForTest);
        }
    }

    /// <summary>
    /// What each pixel of a bar's column is, top to bottom: <c>r</c> for the rail, <c>b</c> for the bar (the colour at its foot), <c>o</c>
    /// for anything else (within 24 in every channel counts as the same colour).
    /// </summary>
    private static string ColumnOf(Bitmap picture, NotesView notes, int index)
    {
        Rectangle rail = notes.BarBoundsForTest(index);
        int x = rail.X + (rail.Width / 2);
        Color railColour = ColourMath.Mix(notes.Palette.Surface, notes.Palette.MutedText, 0.10);
        Color barColour = picture.GetPixel(x, rail.Bottom - 1);
        static bool Near(Color a, Color b) => Math.Abs(a.R - b.R) <= 24 && Math.Abs(a.G - b.G) <= 24 && Math.Abs(a.B - b.B) <= 24;

        var column = new System.Text.StringBuilder();
        for (int y = rail.Top; y < rail.Bottom; y++)
        {
            Color pixel = picture.GetPixel(x, y);
            column.Append(Near(pixel, railColour) ? 'r' : Near(pixel, barColour) ? 'b' : 'o');
        }

        return column.ToString();
    }

    private static Bitmap Picture(NotesView notes)
    {
        var picture = new Bitmap(notes.Width, notes.Height);
        notes.DrawToBitmap(picture, new Rectangle(Point.Empty, notes.Size));
        return picture;
    }

    [Fact]
    public void EveryBarsColumn_IsOneRunOfRailAndOneOfBar_NothingElse()
    {
        (InfoPanel panel, SteppedTime time, NotesView notes) = SettledOnAMinor();
        using (panel)
        {
            Frames(panel, time, TimeSpan.FromSeconds(3), frames: 15, live: EStrong);       // the live notes come every 200 ms, as they do in the app
            using Bitmap picture = Picture(notes);

            for (int i = 0; i < PitchProfile.Count; i++)
            {
                string column = ColumnOf(picture, notes, i);
                int start = column.IndexOfAny(['b', 'o']);
                // the two rows of the bar's rounded end are its own
                string rest = start < 0 ? string.Empty : column[Math.Min(start + 2, column.Length)..];
                Assert.True(rest.All(kind => kind == 'b'), $"bar {i} is rail and then bar with nothing else in its column, but it reads {column}");
            }
        }
    }

    [Fact]
    public void AFaintNote_DrawsNothing_NotAStub()
    {
        (InfoPanel panel, SteppedTime time, NotesView notes) = SettledOnAMinor();
        using (panel)
        {
            double faint = 0.2 / notes.BarBoundsForTest(1).Height;      // a fifth of a pixel of the loudest note's height
            PitchProfile profile = Profile(0.5, faint, 0.5, 0.5, 1.0, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5);

            panel.ShowState(Playing(profile, animate: true, ListeningState.Idle));
            Frames(panel, time, TimeSpan.FromSeconds(3), frames: 30);
            using Bitmap picture = Picture(notes);

            Assert.True(ColumnOf(picture, notes, 1).All(kind => kind == 'r'), "a note too faint to fill a pixel leaves its rail bare");
            Assert.Contains('b', ColumnOf(picture, notes, 4));      // and a loud one is still drawn
        }
    }

    [Fact]
    public void AHiddenPanel_ForgetsTheLiveNotes_AndStartsOverWhenShownAgain()
    {
        (InfoPanel panel, SteppedTime time, NotesView notes) = SettledOnAMinor();
        using (panel)
        {
            Frames(panel, time, TimeSpan.FromMilliseconds(600), frames: 10, live: EStrong);

            panel.Hide();
            Assert.False(notes.FollowsLiveNotesForTest);         // the live stream is forgotten as it hides
            panel.Show();

            Assert.False(notes.FollowsLiveNotesForTest);
            // rising from nothing, to the long view, until the live notes come
            Assert.All(notes.ShownForTest, height => Assert.Equal(0f, height));
        }
    }

    [Theory]
    [InlineData(true, false, true, true, true, true)]
    [InlineData(false, false, true, true, true, false)]      // the panel is hidden: nothing to move, so nothing to measure
    [InlineData(true, false, false, true, true, false)]      // no notes view
    [InlineData(true, false, true, false, true, false)]      // the person turned motion off
    [InlineData(true, false, true, true, false, false)]      // Windows' Animation effects is off
    [InlineData(false, true, false, true, true, true)]       // the welcome is moving, whatever the panel's notes setting says
    [InlineData(false, true, true, true, true, true)]
    [InlineData(false, true, true, false, true, false)]      // but not when the person turned motion off
    [InlineData(false, true, true, true, false, false)]      // nor when Windows' Animation effects is off
    public void TheLiveNotesAreFollowed_OnlyWhenSomeoneCanSeeThemMove(bool visible, bool welcomeWantsMotion, bool showNotes, bool animate,
        bool windowsAnimates, bool expected)
    {
        var settings = new TraySettings { ShowNotes = showNotes, AnimatePanel = animate };

        Assert.Equal(expected, TrayApplicationContext.LiveNotesWanted(visible, welcomeWantsMotion, settings, windowsAnimates));
    }

    [Fact]
    public void ThePanelOpensWithTheBarsRisingFromNothing_EachTimeItIsShown()
    {
        var time = new SteppedTime();
        using InfoPanel panel = ShownOffScreen(time);
        panel.ShowState(Playing(AMinor, animate: true));
        time.Advance(TimeSpan.FromSeconds(1));
        panel.Clock.TickForTest();
        NotesView notes = NotesOf(panel);
        Assert.Equal(Heights(AMinor), notes.ShownForTest);

        panel.Hide();
        panel.Show();

        Assert.All(notes.ShownForTest, height => Assert.Equal(0f, height));
        Assert.True(panel.Clock.IsRunning);
    }
}

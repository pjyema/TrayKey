// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>Page 1 moves with the music, on a frame clock of the welcome's own that runs only while the welcome is on that page, on screen and
/// allowed to move; every other state of the window (another page, closed, minimised, motion off) has no clock and asks the app for
/// nothing.</summary>
[Collection(WindowsCollection.Name)]
public class WelcomeMotionTests
{
    private static readonly WelcomeFacts Facts = new(KeyModelPresent: true, TraySettings.DefaultPanelHotkey, CopyHotkey: null);
    private static readonly PitchProfile Notes = PitchProfile.TryCreate(
        [.. Enumerable.Range(0, PitchProfile.Count).Select(i => i == 9 ? 1.0 : 0.2)], out PitchProfile? profile)
        ? profile!
        : throw new InvalidOperationException("Not a profile.");

    private sealed class Rig : IDisposable
    {
        public Rig(TraySettings? settings = null, bool windowsAnimates = true)
        {
            Time = new SteppedTime();
            Window = OffScreen.Shown(new WelcomeWindow(Facts, settings ?? new TraySettings(), startWithWindows: false, time: Time,
                windowsAnimation: () => windowsAnimates));
        }

        public SteppedTime Time { get; }

        public WelcomeWindow Window { get; }

        public void Frame(double milliseconds = 16)
        {
            Time.Advance(TimeSpan.FromMilliseconds(milliseconds));
            Window.Clock.TickForTest();
        }

        public void Dispose() => Window.Dispose();
    }

    private static ListeningReading Reading(ListeningState state, bool settled = true) =>
        new(
            state,
            state == ListeningState.Buffering ? null : new KeyEstimate(KeyNotation.Parse("A minor"), 0.9, 0.95, settled, 15),
            null,
            state == ListeningState.Buffering ? null : new TempoEstimate(128, 0.9, settled, 15),
            null,
            WindowSeconds: 15, LevelDb: -20, TimeSpan.Zero, TimeSpan.Zero, false, TimeSpan.Zero);

    [Fact]
    public void OnPageOne_WithMusicPlayingAndMotionAllowed_TheClockRuns_AndTheWelcomeWantsMotion()
    {
        using var rig = new Rig();

        rig.Window.ShowHeard(Reading(ListeningState.Listening));

        Assert.True(rig.Window.WantsMotion);
        Assert.True(rig.Window.Clock.IsRunning);
        Assert.Equal(TileMotion.Playing, rig.Window.Hero.Tile.Motion);
    }

    [Fact]
    public void OnPageOne_WithNothingPlaying_TheWelcomeStillWantsTheLiveNotes_ButNothingMovesSoNoClockRuns()
    {
        using var rig = new Rig();

        rig.Window.ShowHeard(null);
        rig.Frame();       // the bars were let rise as the window showed; there is nothing for them to rise to, and the clock stops itself

        Assert.True(rig.Window.WantsMotion, "the live loop sleeps on the audio until something plays; it has to be there to hear it start");
        Assert.False(rig.Window.Clock.IsRunning);
    }

    [Fact]
    public void OnAnotherPage_TheClockStopsAtOnce_AndTheWelcomeWantsNothing_AndBackOnPageOneItStartsAgain()
    {
        using var rig = new Rig();
        rig.Window.ShowHeard(Reading(ListeningState.Listening));
        Assert.True(rig.Window.Clock.IsRunning);

        rig.Window.GoTo(1);

        Assert.False(rig.Window.WantsMotion);
        Assert.False(rig.Window.Clock.IsRunning);
        Assert.False(rig.Window.Clock.HasThreadForTest);

        rig.Window.GoTo(0);

        Assert.True(rig.Window.WantsMotion);
        Assert.True(rig.Window.Clock.IsRunning);
    }

    [Fact]
    public void WhenMinimised_NoClockRuns_AndTheWelcomeWantsNothing_AndWhenRestoredItDoes()
    {
        using var rig = new Rig();
        rig.Window.ShowHeard(Reading(ListeningState.Listening));

        rig.Window.WindowState = FormWindowState.Minimized;

        Assert.False(rig.Window.WantsMotion);
        Assert.False(rig.Window.Clock.IsRunning);

        rig.Window.WindowState = FormWindowState.Normal;

        Assert.True(rig.Window.WantsMotion);
        Assert.True(rig.Window.Clock.IsRunning);
    }

    [Fact]
    public void WhenHidden_NoClockRuns_AndTheWelcomeWantsNothing()
    {
        using var rig = new Rig();
        rig.Window.ShowHeard(Reading(ListeningState.Listening));

        rig.Window.Hide();

        Assert.False(rig.Window.WantsMotion);
        Assert.False(rig.Window.Clock.IsRunning);
    }

    [Fact]
    public void WithTheAnimateSettingOff_PageOneIsStill_WhateverPlays()
    {
        using var rig = new Rig(new TraySettings { AnimatePanel = false });

        rig.Window.ShowHeard(Reading(ListeningState.Listening));

        Assert.False(rig.Window.WantsMotion);
        Assert.False(rig.Window.Clock.IsRunning);
        Assert.Equal(TileMotion.Still, rig.Window.Hero.Tile.Motion);
    }

    [Fact]
    public void WithWindowsAnimationEffectsOff_PageOneIsStill_WhateverPlays()
    {
        using var rig = new Rig(windowsAnimates: false);

        rig.Window.ShowHeard(Reading(ListeningState.Listening));

        Assert.False(rig.Window.WantsMotion);
        Assert.False(rig.Window.Clock.IsRunning);
    }

    [Fact]
    public void ASettingChangedElsewhere_TurnsTheMotionOffAndOn_AndSaysSo()
    {
        using var rig = new Rig();
        rig.Window.ShowHeard(Reading(ListeningState.Listening));
        int changes = 0;
        rig.Window.WantsMotionChanged += (_, _) => changes++;

        rig.Window.SyncFrom(Facts, new TraySettings { AnimatePanel = false }, startWithWindows: false);

        Assert.False(rig.Window.WantsMotion);
        Assert.False(rig.Window.Clock.IsRunning);
        Assert.Equal(1, changes);

        rig.Window.SyncFrom(Facts, new TraySettings { AnimatePanel = false, Notation = KeyNotationStyle.Camelot }, startWithWindows: false);
        Assert.Equal(1, changes);       // nothing about whether it moves changed

        rig.Window.SyncFrom(Facts, new TraySettings(), startWithWindows: false);

        Assert.True(rig.Window.WantsMotion);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void TheWantIsReported_OnlyWhenItChanges()
    {
        using var rig = new Rig();
        int changes = 0;
        rig.Window.WantsMotionChanged += (_, _) => changes++;

        rig.Window.GoTo(0);
        Assert.Equal(0, changes);

        rig.Window.GoTo(2);
        rig.Window.GoTo(3);
        Assert.Equal(1, changes);

        rig.Window.GoTo(0);
        Assert.Equal(2, changes);

        rig.Window.WindowState = FormWindowState.Minimized;
        rig.Window.WindowState = FormWindowState.Normal;
        Assert.Equal(4, changes);
    }

    [Fact]
    public void TheLiveNotes_ReachPageOnesBars_OnlyWhileTheWelcomeMoves()
    {
        using var rig = new Rig();
        rig.Window.ShowHeard(Reading(ListeningState.Listening));

        rig.Window.ShowLiveNotes(Notes);
        Assert.True(rig.Window.Hero.Notes.FollowsLiveNotesForTest);

        rig.Window.GoTo(1);       // the views are told, as a hidden panel's are: what they followed is dropped
        Assert.False(rig.Window.Hero.Notes.FollowsLiveNotesForTest);

        rig.Window.ShowLiveNotes(Notes);
        Assert.False(rig.Window.Hero.Notes.FollowsLiveNotesForTest);
    }

    [Fact]
    public void TheBarsRiseWithTheLiveNotes_AndTheFramesLayNothingOut()
    {
        using var rig = new Rig();
        rig.Window.ShowHeard(Reading(ListeningState.Listening));
        rig.Window.ShowLiveNotes(Notes);
        int layouts = 0;
        rig.Window.Layout += (_, _) => layouts++;
        rig.Window.Hero.Header.Layout += (_, _) => layouts++;

        for (int i = 0; i < 40; i++)
        {
            rig.Frame();
        }

        Assert.True(rig.Window.Hero.Notes.ShownForTest[9] > 0.9f, $"the loudest note is at {rig.Window.Hero.Notes.ShownForTest[9]}");
        Assert.Equal(0, layouts);
        Assert.True(rig.Window.Clock.Frames >= 40);
    }

    [Fact]
    public void APulseGivenToTheWelcome_IsReadOnItsFrames_AndAHiddenPageReadsNothing()
    {
        using var rig = new Rig();
        rig.Window.ShowHeard(Reading(ListeningState.Listening));
        const int Rate = 22050;
        var buffer = new ListeningBuffer(Rate, 15);
        buffer.Append([.. Enumerable.Repeat(0.1f, Rate * 2)], 0, 0);
        var follower = new FakePulseFollower(Rate);
        rig.Window.UsePulse(new LivePulse(buffer, follower, new LivePulseOptions { MaxSecondsPerAdvance = 0.5 }));

        rig.Frame();

        Assert.True(follower.TotalFed > 0, "the first frame read the music");

        rig.Window.GoTo(1);
        long fed = follower.TotalFed;
        buffer.Append([.. Enumerable.Repeat(0.1f, Rate)], 1000, TimeSpan.TicksPerSecond * 2);

        Assert.False(rig.Window.Clock.IsRunning);
        Assert.Equal(fed, follower.TotalFed);
    }

    [Fact]
    public void AWelcomeWhereNothingMoved_HasNoThread_AndAClosedOneWantsNothing()
    {
        using var rig = new Rig();
        rig.Window.ShowHeard(null);

        Assert.False(rig.Window.Clock.HasThreadForTest);

        rig.Window.Close();

        Assert.False(rig.Window.WantsMotion);
    }

    [Fact]
    public void TheHeroesSizes_AreTheLogicalOnes_At96144And192Dpi()
    {
        using var rig = new Rig();
        WelcomeWindow window = rig.Window;
        window.ShowHeard(Reading(ListeningState.Listening));
        KeyTile tile = TextWalk.Descendants(window).OfType<KeyTile>().Single();
        NotesView notes = TextWalk.Descendants(window).OfType<NotesView>().Single();
        KeyNameLabel name = TextWalk.Descendants(window).OfType<KeyNameLabel>().Single();
        Label tempo = TextWalk.Descendants(window).OfType<Label>().Single(label => label.Name == "HeardTempo");
        Label certainty = TextWalk.Descendants(window).OfType<Label>().Single(label => label.Name == "HeardCertainty");

        Assert.Equal(new Size(window.LogicalToDeviceUnits(96), window.LogicalToDeviceUnits(96)), tile.Size);
        // The notes fill the stage: the content's 512 less the stage's inset of 16 on each side.
        Assert.Equal(new Size(window.LogicalToDeviceUnits(480), window.LogicalToDeviceUnits(72)), notes.Size);
        Assert.Equal(Typeface.Title, name.Font.SizeInPoints);
        Assert.True(name.Font.Bold);
        Assert.Equal(Typeface.Subtitle, tempo.Font.SizeInPoints);
        Assert.Equal(Typeface.Caption, certainty.Font.SizeInPoints);
    }

    [Fact]
    public void TheNotesViewSitsUnderTheHero_AndTheTileIsLeftOfTheWords_AtTheContentEdges()
    {
        using var rig = new Rig();
        WelcomeWindow window = rig.Window;
        window.ShowHeard(Reading(ListeningState.Listening));
        KeyTile tile = TextWalk.Descendants(window).OfType<KeyTile>().Single();
        NotesView notes = TextWalk.Descendants(window).OfType<NotesView>().Single();
        KeyNameLabel name = TextWalk.Descendants(window).OfType<KeyNameLabel>().Single();

        Point tileAt = window.PointToClient(tile.PointToScreen(Point.Empty));
        Point notesAt = window.PointToClient(notes.PointToScreen(Point.Empty));
        Point nameAt = window.PointToClient(name.PointToScreen(Point.Empty));

        Assert.Equal(window.LogicalToDeviceUnits(24 + 16), tileAt.X);      // the window's gutter, then the stage's inset
        Assert.Equal(tileAt.X, notesAt.X);
        Assert.True(notesAt.Y >= tileAt.Y + tile.Height, "the notes are under the tile");
        Assert.True(nameAt.X >= tileAt.X + tile.Width, "the words are to the right of the tile");
    }
}

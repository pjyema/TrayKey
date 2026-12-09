// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The one welcome window the tray keeps: opened, brought forward, kept up to date, and gone when it is closed.</summary>
[Collection(WindowsCollection.Name)]
public class WelcomeHostTests
{
    private sealed class Owner
    {
        public WelcomeFacts Facts { get; set; } = new(KeyModelPresent: true, TraySettings.DefaultPanelHotkey, CopyHotkey: null);

        public TraySettings Settings { get; set; } = new();

        public SteppedTime Time { get; } = new();

        /// <summary>What the tray works the light's delay out to be (the setting, the output and the source), in milliseconds.</summary>
        public int LightDelayMilliseconds { get; set; }

        public WelcomeWindow? Last { get; private set; }

        public bool WindowsAnimates { get; set; } = true;

        public bool StartWithWindows { get; set; }

        /// <summary>What the tray's icon is showing now: the reading it last drew.</summary>
        public ListeningReading? Heard { get; set; }

        public int HeardAsked { get; private set; }

        public List<Func<TraySettings, TraySettings>> Changes { get; } = [];

        public List<bool> Startups { get; } = [];

        public int SettingsAsked { get; private set; }

        /// <summary>What the app does after it applies a choice: the real one syncs the open welcome.</summary>
        public Action<Func<TraySettings, TraySettings>>? AfterChange { get; set; }

        public WelcomeHost Host()
        {
            var bindings = new WelcomeBindings(
                () => Facts,
                () => Settings,
                () => StartWithWindows,
                () =>
                {
                    HeardAsked++;
                    return Heard;
                },
                change =>
                {
                    Changes.Add(change);
                    AfterChange?.Invoke(change);
                },
                Startups.Add,
                () => SettingsAsked++,
                () => LightDelayMilliseconds);
            return new WelcomeHost(bindings, window =>
            {
                OffScreen(window);
                Last = window;
            }, Time, () => WindowsAnimates);
        }

        /// <summary>Off screen and invisible: the tests must not flash a window on the developer's desktop.</summary>
        private static void OffScreen(WelcomeWindow window)
        {
            window.StartPosition = FormStartPosition.Manual;
            window.Location = new Point(-32000, -32000);
            window.ShowInTaskbar = false;
            window.Opacity = 0;
        }
    }

    private static IEnumerable<Control> Descendants(Control root) =>
        root.Controls.Cast<Control>().SelectMany(child => Descendants(child).Prepend(child));

    private static WelcomeWindow[] Open() => [.. Application.OpenForms.OfType<WelcomeWindow>()];

    private static void ChooseNotation(WelcomeWindow window, string startsWith)
    {
        ChoiceBox box = Named<ChoiceBox>(window, "NotationBox");
        box.SelectedItem = box.Items.Cast<object>().Single(item => item.ToString()!.StartsWith(startsWith, StringComparison.Ordinal));
    }

    private static string ChosenNotation(WelcomeWindow window) => Named<ChoiceBox>(window, "NotationBox").SelectedItem?.ToString() ?? string.Empty;

    private static T Named<T>(Control root, string name)
        where T : Control =>
        Descendants(root).OfType<T>().Single(control => control.Name == name);

    private static ListeningReading Playing(string key = "A minor", double bpm = 128) =>
        new(
            ListeningState.Listening,
            new KeyEstimate(KeyNotation.Parse(key), 0.9, 0.95, IsSettled: true, 15),
            null,
            new TempoEstimate(bpm, 0.9, IsSettled: true, 15),
            null,
            WindowSeconds: 15, LevelDb: -20, TimeSpan.Zero, TimeSpan.Zero, false, TimeSpan.Zero);

    [Fact]
    public void TheLightsDelay_IsWhatTheTrayWorksOut_WhenTheWelcomeOpens_AndWhenItChangesWhileItIsOpen()
    {
        var owner = new Owner { LightDelayMilliseconds = 200 };
        using WelcomeHost host = owner.Host();

        host.Open();
        Assert.Equal(TimeSpan.FromMilliseconds(200), owner.Last!.LightDelay);

        owner.LightDelayMilliseconds = 0;           // the output changed to a wired one, or the microphone was switched on
        host.SyncLightDelay();
        Assert.Equal(TimeSpan.Zero, owner.Last.LightDelay);

        owner.LightDelayMilliseconds = 150;
        host.Sync();
        Assert.Equal(TimeSpan.FromMilliseconds(150), owner.Last.LightDelay);
    }

    [Fact]
    public void Opening_ShowsTheWelcome_AndOpeningAgainBringsTheSameOneForward()
    {
        var owner = new Owner();
        using WelcomeHost host = owner.Host();

        host.Open();
        WelcomeWindow first = Assert.Single(Open());
        host.Open();

        Assert.True(host.IsOpen);
        Assert.Same(first, Assert.Single(Open()));
    }

    [Fact]
    public void ClosingTheWelcome_LeavesNoneAndNothingHeld_AndItCanBeOpenedAgain()
    {
        var owner = new Owner();
        using WelcomeHost host = owner.Host();
        host.Open();

        Assert.Single(Open()).Close();

        Assert.False(host.IsOpen);
        Assert.Empty(Open());
        host.Open();
        Assert.Single(Open());
    }

    [Fact]
    public void TheChoicesMadeInTheWindow_GoToTheOwner_AsTheyAre()
    {
        var owner = new Owner();
        using WelcomeHost host = owner.Host();
        host.Open();
        WelcomeWindow window = Assert.Single(Open());

        ChooseNotation(window, "Camelot");
        Named<ToggleSwitch>(window, "StartupToggle").Checked = true;

        Assert.Equal(KeyNotationStyle.Camelot, Assert.Single(owner.Changes)(new TraySettings()).Notation);
        Assert.Equal([true], owner.Startups);
    }

    [Fact]
    public void ALinkToSettings_AsksTheOwnerForSettings()
    {
        var owner = new Owner { Facts = new WelcomeFacts(KeyModelPresent: true, PanelHotkey: null, CopyHotkey: null) };
        using WelcomeHost host = owner.Host();
        host.Open();
        WelcomeWindow window = Assert.Single(Open());
        window.GoTo(2);
        LinkLabel link = Descendants(window).OfType<LinkLabel>().First(label => label.Links.Count > 0 && label.Links[0].Length > 0);

        link.AccessibilityObject.GetChild(0)!.DoDefaultAction();

        Assert.Equal(1, owner.SettingsAsked);
    }

    [Fact]
    public void WhenWhatItShowsChangesElsewhere_SyncMovesTheOpenWindow_WithoutRaisingAnything()
    {
        var owner = new Owner();
        using WelcomeHost host = owner.Host();
        host.Open();
        WelcomeWindow window = Assert.Single(Open());

        owner.Settings = new TraySettings { Notation = KeyNotationStyle.OpenKey };
        owner.StartWithWindows = true;
        host.Sync();

        Assert.StartsWith("Open Key", ChosenNotation(window), StringComparison.Ordinal);
        Assert.True(Named<ToggleSwitch>(window, "StartupToggle").Checked);
        Assert.Empty(owner.Changes);
        Assert.Empty(owner.Startups);
    }

    [Fact]
    public void ASyncThatTheOwnersOwnChangeCauses_FromInsideTheWindowsHandler_IsHarmless()
    {
        // The tray applies a choice and then syncs the open welcome: the window is asked to show what it has just said, from inside its own handler.
        var owner = new Owner();
        using WelcomeHost host = owner.Host();
        owner.AfterChange = change =>
        {
            owner.Settings = change(owner.Settings);
            host.Sync();
        };
        host.Open();
        WelcomeWindow window = Assert.Single(Open());

        ChooseNotation(window, "Open Key");
        ChooseNotation(window, "Camelot");

        Assert.Equal(2, owner.Changes.Count);
        Assert.Equal(KeyNotationStyle.Camelot, owner.Settings.Notation);
        Assert.Equal("Camelot wheel (A minor is 8A)", ChosenNotation(window));
    }

    [Fact]
    public void SyncingWithNoWelcomeOpen_DoesNothing_AndCostsNothing()
    {
        var owner = new Owner();
        using WelcomeHost host = owner.Host();

        host.Sync();

        Assert.False(host.IsOpen);
        Assert.Empty(Open());
    }

    [Fact]
    public void AReadingWhileTheWelcomeIsOpen_ReachesPageOne_InThePersonsNotation()
    {
        var owner = new Owner { Settings = new TraySettings { Notation = KeyNotationStyle.Camelot } };
        using WelcomeHost host = owner.Host();
        host.Open();
        WelcomeWindow window = Assert.Single(Open());

        host.ShowHeard(Playing());

        Assert.Equal("A minor", Named<KeyNameLabel>(window, "KeyName").Text);
        Assert.Equal("128 BPM", Named<Label>(window, "HeardTempo").Text);
        Assert.Equal("Key code 8A", Named<KeyTile>(window, "KeyTile").AccessibleName);
    }

    [Fact]
    public void AReadingWhileTheWelcomeIsClosed_GoesNowhere_AndMakesNoWindow()
    {
        var owner = new Owner();
        using WelcomeHost host = owner.Host();

        host.ShowHeard(Playing());
        host.NotePanelShown();

        Assert.False(host.IsOpen);
        Assert.Empty(Open());
        Assert.Equal(0, owner.HeardAsked);
    }

    [Fact]
    public void OpeningWhileMusicPlays_ShowsTheKeyAlreadyHeard_NotAnEmptyTile()
    {
        var owner = new Owner { Heard = Playing("F# minor", 124) };
        using WelcomeHost host = owner.Host();

        host.Open();

        WelcomeWindow window = Assert.Single(Open());
        Assert.Equal("F♯ minor", Named<KeyNameLabel>(window, "KeyName").Text);
        Assert.Equal("124 BPM", Named<Label>(window, "HeardTempo").Text);
        Assert.Equal(1, owner.HeardAsked);
    }

    [Fact]
    public void BringingTheOpenWelcomeForward_AsksForNothing()
    {
        var owner = new Owner { Heard = Playing() };
        using WelcomeHost host = owner.Host();
        host.Open();

        host.Open();

        Assert.Equal(1, owner.HeardAsked);
    }

    [Fact]
    public void WhenThePanelShowsWhileTheWelcomeIsOpen_PageThreesCheckLineAppears()
    {
        var owner = new Owner();
        using WelcomeHost host = owner.Host();
        host.Open();
        WelcomeWindow window = Assert.Single(Open());
        window.GoTo(2);
        Label line = Named<Label>(window, "TriedIt");
        Assert.Empty(line.Text);

        host.NotePanelShown();
        host.NotePanelShown();

        Assert.Equal("That's the panel. Press Win+Shift+K again to hide it.", line.Text);
        Assert.Equal(AccessibleRole.Alert, line.AccessibleRole);
    }

    [Fact]
    public void ThePanelShownBeforeTheWelcomeOpened_DoesNotCount()
    {
        var owner = new Owner();
        using WelcomeHost host = owner.Host();
        host.NotePanelShown();

        host.Open();

        Assert.Empty(Named<Label>(Assert.Single(Open()), "TriedIt").Text);
    }

    [Fact]
    public void AClosedWelcome_WantsNoMotion_HasNoClock_AndTakesNoNotesOrPulse()
    {
        var owner = new Owner();
        using WelcomeHost host = owner.Host();
        int changes = 0;
        host.WantsMotionChanged += (_, _) => changes++;

        host.ShowLiveNotes(null);
        host.UsePulse(null);

        Assert.False(host.WantsMotion);
        Assert.False(host.IsOpen);
        Assert.Empty(Open());
        Assert.Equal(0, changes);
    }

    [Fact]
    public void AnOpenWelcomeOnPageOne_WithMotionAllowed_WantsMotion_AndSaysSoWhenItOpens()
    {
        var owner = new Owner { Heard = Playing() };
        using WelcomeHost host = owner.Host();
        var seen = new List<bool>();
        host.WantsMotionChanged += (_, _) => seen.Add(host.WantsMotion);

        host.Open();

        Assert.True(host.WantsMotion);
        Assert.Equal([true], seen);
        Assert.True(Assert.Single(Open()).Clock.IsRunning, "the music is playing, so the tile moves");
    }

    [Fact]
    public void ChangingPage_ClosingAndMotionSettings_MoveTheWantAndTheHostSaysSoEachTime()
    {
        var owner = new Owner { Heard = Playing() };
        using WelcomeHost host = owner.Host();
        var seen = new List<bool>();
        host.WantsMotionChanged += (_, _) => seen.Add(host.WantsMotion);
        host.Open();
        WelcomeWindow window = Assert.Single(Open());

        window.GoTo(1);
        Assert.False(host.WantsMotion);
        Assert.False(window.Clock.IsRunning);

        window.GoTo(0);
        Assert.True(host.WantsMotion);

        owner.Settings = new TraySettings { AnimatePanel = false };
        host.Sync();
        Assert.False(host.WantsMotion);

        owner.Settings = new TraySettings();
        host.Sync();
        window.Close();

        Assert.False(host.WantsMotion);
        Assert.Equal([true, false, true, false, true, false], seen);
    }

    [Fact]
    public void WithWindowsAnimationEffectsOff_TheOpenWelcomeWantsNoMotion()
    {
        var owner = new Owner { Heard = Playing(), WindowsAnimates = false };
        using WelcomeHost host = owner.Host();

        host.Open();

        Assert.False(host.WantsMotion);
        Assert.False(Assert.Single(Open()).Clock.IsRunning);
    }

    [Fact]
    public void TheLiveNotesTheAppFollows_ReachTheOpenWelcomesBars_AndTheBarsRise()
    {
        var owner = new Owner { Heard = Playing() };
        using WelcomeHost host = owner.Host();
        host.Open();
        WelcomeWindow window = Assert.Single(Open());
        PitchProfile notes = PitchProfile.TryCreate([0.1, 0.1, 0.1, 0.1, 0.1, 0.1, 0.1, 0.1, 0.1, 1.0, 0.1, 0.1], out PitchProfile? made)
            ? made!
            : throw new InvalidOperationException("Not a profile.");

        host.ShowLiveNotes(notes);
        for (int i = 0; i < 40; i++)
        {
            owner.Time.Advance(TimeSpan.FromMilliseconds(16));
            window.Clock.TickForTest();
        }

        Assert.True(window.Hero.Notes.FollowsLiveNotesForTest);
        Assert.True(window.Hero.Notes.ShownForTest[9] > 0.9f);
    }

    [Fact]
    public void DisposingTheHost_ClosesTheWindow()
    {
        var owner = new Owner();
        WelcomeHost host = owner.Host();
        host.Open();

        host.Dispose();

        Assert.False(host.IsOpen);
        Assert.Empty(Open());
    }
}

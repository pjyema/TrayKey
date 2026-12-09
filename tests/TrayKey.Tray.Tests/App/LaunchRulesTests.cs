// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>What the app opens by itself when it starts.</summary>
public class LaunchRulesTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThePersonsFirstRun_OpensTheWelcome_WhateverElseIsSet(bool showPanelOnStart) =>
        Assert.Equal(LaunchSurface.Welcome, LaunchRules.AtLaunch(firstRunDone: false, showPanelOnStart));

    [Fact]
    public void AfterTheFirstRun_ThePanelOpensOnlyIfThePersonAskedForIt() =>
        Assert.Equal(LaunchSurface.Panel, LaunchRules.AtLaunch(firstRunDone: true, showPanelOnStart: true));

    [Fact]
    public void AfterTheFirstRun_WithNothingAskedFor_NothingOpens() =>
        Assert.Equal(LaunchSurface.Nothing, LaunchRules.AtLaunch(firstRunDone: true, showPanelOnStart: false));

    [Fact]
    public void APanelPinnedWhenTheAppEnded_StartsUnpinned_AndForgetsWhereItWasPut()
    {
        var saved = new TraySettings { FirstRunDone = true, PanelPinned = true, PinnedPlace = new Point(640, 360) };

        TraySettings started = LaunchRules.AtStart(saved);

        Assert.False(started.PanelPinned);
        Assert.Null(started.PinnedPlace);
    }

    [Fact]
    public void StartingUnpinned_ChangesNothingElse()
    {
        var saved = new TraySettings
        {
            FirstRunDone = true,
            PanelPinned = true,
            PinnedPlace = new Point(640, 360),
            ShowPanelOnStart = true,
            BpmRange = BpmRange.From80To160,
            Notation = KeyNotationStyle.OpenKey,
            Language = "es",
            ShowCertainty = false,
            AutomaticLightDelay = false,
            LightDelayMilliseconds = 150,
        };

        Assert.Equal(saved with { PanelPinned = false, PinnedPlace = null }, LaunchRules.AtStart(saved));
    }

    [Fact]
    public void ASettingsFileSavedWithThePanelPinned_GivesAnUnpinnedPanelAtStart()
    {
        // the PC was turned off with the panel pinned: the file says so, and the next start must not take it up
        DirectoryInfo directory = Directory.CreateTempSubdirectory("traykey-launch-");
        try
        {
            var store = new SettingsStore(Path.Combine(directory.FullName, "settings.json"));
            store.Save(new TraySettings { FirstRunDone = true, PanelPinned = true, PinnedPlace = new Point(960, 540) });

            TraySettings started = LaunchRules.AtStart(store.Load());

            Assert.False(started.PanelPinned);
            Assert.Null(started.PinnedPlace);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void APanelThatWasPinned_DoesNotOpenByItselfAtLaunch()
    {
        var steps = new List<string>();
        var pinned = new TraySettings { FirstRunDone = true, PanelPinned = true, PinnedPlace = new Point(640, 360) };

        LaunchRules.Show(LaunchRules.AtStart(pinned), _ => steps.Add("save"), () => steps.Add("welcome"), () => steps.Add("panel"));

        Assert.Empty(steps);
    }

    [Fact]
    public void TheFirstRunIsSavedAsDone_BeforeTheWelcomeShows_SoACrashInsideItDoesNotGreetTwice()
    {
        var steps = new List<string>();
        TraySettings saved = new();

        TraySettings after = LaunchRules.Show(
            new TraySettings(), settings => { saved = settings; steps.Add("save"); }, () => steps.Add("welcome"), () => steps.Add("panel"));

        Assert.Equal(["save", "welcome"], steps);
        Assert.True(saved.FirstRunDone);
        Assert.True(after.FirstRunDone);
    }

    [Fact]
    public void AfterTheFirstRun_ThePanelShowsWhenAskedFor_AndNothingIsSaved()
    {
        var steps = new List<string>();
        var settings = new TraySettings { FirstRunDone = true, ShowPanelOnStart = true };

        TraySettings after = LaunchRules.Show(settings, _ => steps.Add("save"), () => steps.Add("welcome"), () => steps.Add("panel"));

        Assert.Equal(["panel"], steps);
        Assert.Same(settings, after);
    }

    [Fact]
    public void AfterTheFirstRun_WithNothingAskedFor_NothingHappens()
    {
        var steps = new List<string>();

        LaunchRules.Show(new TraySettings { FirstRunDone = true }, _ => steps.Add("save"), () => steps.Add("welcome"), () => steps.Add("panel"));

        Assert.Empty(steps);
    }
}

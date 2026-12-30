// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The welcome window: its pages, its buttons, its choices, and that it fits.</summary>
[Collection(WindowsCollection.Name)]
public class WelcomeWindowTests
{
    private static readonly Hotkey PanelKey = TraySettings.DefaultPanelHotkey;
    private static readonly WelcomeFacts Everything = new(KeyModelPresent: true, PanelKey, CopyHotkey: null);

    private static IEnumerable<Control> Descendants(Control root) =>
        root.Controls.Cast<Control>().SelectMany(child => Descendants(child).Prepend(child));

    private static WelcomeWindow Make(WelcomeFacts? facts = null, TraySettings? settings = null, bool startWithWindows = false,
        Func<bool>? openTaskbarSettings = null) =>
        new(facts ?? Everything, settings ?? new TraySettings(), startWithWindows, openTaskbarSettings ?? (() => true));

    /// <summary>Shown the way the tray shows it (modeless), but invisible and off screen: a button that is not shown cannot be clicked.</summary>
    private static WelcomeWindow ShownOffScreen(WelcomeWindow window)
    {
        window.StartPosition = FormStartPosition.Manual;
        window.Location = new Point(-32000, -32000);
        window.ShowInTaskbar = false;
        window.Opacity = 0;
        window.Show();
        return window;
    }

    private static T Find<T>(Control root, Func<T, bool> where)
        where T : Control =>
        Descendants(root).OfType<T>().Single(where);

    private static Button Next(WelcomeWindow window) => Find<Button>(window, button => button.Text == "Next");

    private static Button Close(WelcomeWindow window) => Find<Button>(window, button => button.Text == "Close");

    private static IconButton Back(WelcomeWindow window) => Find<IconButton>(window, button => button.AccessibleName == "Back");

    private static KeyTile Tile(WelcomeWindow window) => Find<KeyTile>(window, _ => true);

    private static ChoiceBox NotationBox(WelcomeWindow window) => Named<ChoiceBox>(window, "NotationBox");

    private static ToggleSwitch Startup(WelcomeWindow window) => Named<ToggleSwitch>(window, "StartupToggle");

    private static void ChooseNotation(WelcomeWindow window, string startsWith)
    {
        ChoiceBox box = NotationBox(window);
        box.SelectedItem = box.Items.Cast<object>().Single(item => item.ToString()!.StartsWith(startsWith, StringComparison.Ordinal));
    }

    private static KeyNameLabel KeyName(WelcomeWindow window) => Find<KeyNameLabel>(window, _ => true);

    /// <summary>A control the window names, so a test finds the one it means and not a look-alike.</summary>
    private static T Named<T>(WelcomeWindow window, string name)
        where T : Control =>
        Find<T>(window, control => control.Name == name);

    private static ListeningReading Reading(ListeningState state, string? key = "A minor", double? bpm = 128, bool settled = true) =>
        new(
            state,
            key is null ? null : new KeyEstimate(KeyNotation.Parse(key), 0.9, 0.95, settled, 15),
            null,
            bpm is { } tempo ? new TempoEstimate(tempo, 0.9, settled, 15) : null,
            null,
            WindowSeconds: 15, LevelDb: -20, TimeSpan.Zero, TimeSpan.Zero, false, TimeSpan.Zero);

    [Fact]
    public void ItOpensOnTheFirstPage_WithNoBackArrow_AndNextAsTheDefaultButton()
    {
        using WelcomeWindow window = ShownOffScreen(Make());

        Assert.Equal(0, window.PageIndex);
        Assert.False(Back(window).Visible);
        Assert.True(Next(window).Visible);
        Assert.Same(Next(window), window.AcceptButton);
        Assert.Equal("Welcome to TrayKey", window.Text);
        Assert.Equal(window.Text, window.AccessibleName);
    }

    [Fact]
    public void Next_WalksThePages_AndBackShowsFromThePageAfterTheFirst()
    {
        using WelcomeWindow window = ShownOffScreen(Make());

        for (int page = 1; page < WelcomeContent.PageCount; page++)
        {
            Next(window).PerformClick();
            Assert.Equal(page, window.PageIndex);
            Assert.True(Back(window).Visible);
        }

        Back(window).PerformClick();
        Assert.Equal(WelcomeContent.PageCount - 2, window.PageIndex);
        Back(window).PerformClick();
        Back(window).PerformClick();
        Assert.Equal(0, window.PageIndex);
        Assert.False(Back(window).Visible);
    }

    [Fact]
    public void OnTheLastPage_CloseAloneIsTheDefault_AndNextIsGone()
    {
        using WelcomeWindow window = ShownOffScreen(Make());

        window.GoTo(WelcomeContent.PageCount - 1);

        Assert.False(Next(window).Visible);
        Assert.True(Close(window).Visible);
        Assert.Same(Close(window), window.AcceptButton);
    }

    [Fact]
    public void OnThePagesBeforeIt_NextIsTheDefault()
    {
        using WelcomeWindow window = ShownOffScreen(Make());

        for (int page = 0; page < WelcomeContent.PageCount - 1; page++)
        {
            window.GoTo(page);
            Assert.Same(Next(window), window.AcceptButton);
            Assert.True(Next(window).Visible);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Close_IsTheCancelButtonOnEveryPage_AndClosesTheWindow(int page)
    {
        using WelcomeWindow window = ShownOffScreen(Make());
        window.GoTo(page);

        // Esc reaches the Close button through Form.ProcessDialogKey, which presses it; the title bar's own close does the same.
        Assert.Same(Close(window), window.CancelButton);
        Close(window).PerformClick();

        Assert.True(window.IsDisposed);
    }

    [Fact]
    public void EachPage_IsAGroupNamedWithItsNumberAndHeadline_WhichTakesFocusWhenThePageChanges()
    {
        using WelcomeWindow window = ShownOffScreen(Make());
        string[] headlines = [.. WelcomeContent.For(Everything).Headlines];

        for (int page = 0; page < WelcomeContent.PageCount; page++)
        {
            window.GoTo(page);

            Assert.Equal($"Page {page + 1} of 4: {headlines[page]}", window.CurrentPage.AccessibleName);
            Assert.Equal(AccessibleRole.Grouping, window.CurrentPage.AccessibleRole);
            Assert.True(window.CurrentPage.Visible);
            Assert.True(window.CurrentPage.Focused, "focus goes to the page, so a screen reader reads it");
            Assert.Single(Descendants(window).OfType<PageDots>(), dots => dots.AccessibleName == $"Page {page + 1} of 4");
        }
    }

    [Fact]
    public void OnlyThePageShown_IsVisible()
    {
        using WelcomeWindow window = ShownOffScreen(Make());

        window.GoTo(2);

        Control[] groups = [.. Descendants(window).Where(control => control.AccessibleRole == AccessibleRole.Grouping
            && control.AccessibleName?.StartsWith("Page ", StringComparison.Ordinal) == true)];
        Assert.Equal(WelcomeContent.PageCount, groups.Length);
        Assert.Single(groups, group => group.Visible);
    }

    [Fact]
    public void TheWindow_IsAtMost560LogicalPixelsTallTitleBarIncluded_AndFitsTheWorkingArea_WhateverTheWordsAre()
    {
        // At the DPI this machine runs at: 96 on the CI runner, 192 on a 200 % display. The same arithmetic holds at both, in logical units.
        // Every case is measured before anything is asserted, so a failure says how tall each one is, not only the first.
        WelcomeFacts[] cases =
        [
            Everything,
            new WelcomeFacts(KeyModelPresent: false, PanelHotkey: null, CopyHotkey: null),
            new WelcomeFacts(KeyModelPresent: false, PanelHotkey: PanelKey, CopyHotkey: new Hotkey(HotkeyModifiers.Control | HotkeyModifiers.Alt,
                Keys.C)),
            new WelcomeFacts(KeyModelPresent: false, PanelHotkey: null, CopyHotkey: null, ChecksForUpdates: true),
        ];
        var tooTall = new List<string>();
        foreach ((WelcomeFacts facts, int index) in cases.Select((facts, index) => (facts, index)))
        {
            using WelcomeWindow window = Make(facts);
            Rectangle workingArea = Screen.FromControl(window).WorkingArea;
            foreach (int page in Enumerable.Range(0, WelcomeContent.PageCount))
            {
                window.GoTo(page);
                if (window.Height > window.LogicalToDeviceUnits(560) || window.Height > workingArea.Height)
                {
                    tooTall.Add($"case {index}, page {page + 1}: {window.Height} px tall at {window.DeviceDpi} DPI (client "
                        + $"{window.ClientSize.Height}, working area {workingArea.Height})");
                }
            }

            Assert.Equal(window.LogicalToDeviceUnits(560), window.ClientSize.Width);
        }

        Assert.True(tooTall.Count == 0, "over 560 logical pixels or the working area: " + string.Join("; ", tooTall));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("es")]
    [InlineData("qps-ploc")]
    public void PageOne_IsAsTallWithAKeyAsWithNone_SoNothingIsCutOffWhenTheFirstReadingComes(string tag)
    {
        using (LanguageScope.Use(UiLanguage.ForTools(tag)!))
        {
            // The tallest page: the note about the key model and the longer privacy line of a copy that checks for updates.
            using WelcomeWindow window = ShownOffScreen(Make(new WelcomeFacts(KeyModelPresent: false, PanelKey, CopyHotkey: null,
                ChecksForUpdates: true)));
            Rectangle page = window.CurrentPage.RectangleToScreen(window.CurrentPage.ClientRectangle);
            int Lowest() => Descendants(window.CurrentPage).Where(control => control.Visible && control.Height > 0)
                .Max(control => control.RectangleToScreen(control.ClientRectangle).Bottom);

            int idle = Lowest();
            Assert.True(idle <= page.Bottom, $"{tag}: with nothing playing the page runs to {idle} and the window to {page.Bottom}");

            foreach (ListeningReading? reading in new[]
            {
                Reading(ListeningState.Listening),
                Reading(ListeningState.Listening, key: "F# minor", settled: false),
                Reading(ListeningState.Buffering, key: null, bpm: null),
                Reading(ListeningState.Quiet),
                null,
            })
            {
                window.ShowHeard(reading);
                window.PerformLayout();

                Assert.Equal(idle, Lowest());
            }
        }
    }

    [Fact]
    public void TheWindow_IsFixed_AndHasATaskbarButtonAndTheAppsIcon()
    {
        using WelcomeWindow window = Make();

        Assert.Equal(FormBorderStyle.FixedDialog, window.FormBorderStyle);
        Assert.True(window.ShowInTaskbar);
        Assert.False(window.MaximizeBox);
        Assert.Equal(FormStartPosition.CenterScreen, window.StartPosition);
    }

    [Fact]
    public void ChoosingANotation_ChangesTheNotation_AndNothingElse()
    {
        Func<TraySettings, TraySettings>? change = null;
        using WelcomeWindow window = Make();
        window.Changed += (_, c) => change = c;

        ChooseNotation(window, "Camelot wheel");

        Assert.NotNull(change);
        TraySettings result = change(new TraySettings { ShowNotes = false, PanelPinned = true, BpmRange = BpmRange.From90To180 });
        Assert.Equal(KeyNotationStyle.Camelot, result.Notation);
        Assert.False(result.ShowNotes);
        Assert.True(result.PanelPinned);
        Assert.Equal(BpmRange.From90To180, result.BpmRange);
    }

    [Fact]
    public void ThreeNotationsAreOffered_InSettingsOwnWords_AndTheCurrentOneIsChosen()
    {
        using WelcomeWindow window = Make(settings: new TraySettings { Notation = KeyNotationStyle.OpenKey });

        ChoiceBox box = NotationBox(window);

        Assert.Equal(NotationChoices.All.Select(choice => choice.Text), box.Items.Cast<object>().Select(item => item.ToString()));
        Assert.Equal("Open Key (A minor is 1m)", box.SelectedItem?.ToString());
    }

    [Fact]
    public void TheStartupSwitch_ShowsWindowsOwnEntry_AndRaisesItsChange()
    {
        var raised = new List<bool>();
        using WelcomeWindow window = Make(startWithWindows: true);
        window.StartWithWindowsChanged += (_, on) => raised.Add(on);
        ToggleSwitch toggle = Startup(window);

        Assert.True(toggle.Checked);
        toggle.Checked = false;

        Assert.Equal([false], raised);
    }

    [Fact]
    public void SyncingFromTheSettings_MovesTheChoices_WithoutRaisingAnything()
    {
        var raised = new List<string>();
        using WelcomeWindow window = Make();
        window.Changed += (_, _) => raised.Add("changed");
        window.StartWithWindowsChanged += (_, on) => raised.Add("startup " + on);

        window.SyncFrom(Everything, new TraySettings { Notation = KeyNotationStyle.Camelot }, startWithWindows: true);

        Assert.Equal("Camelot wheel (A minor is 8A)", NotationBox(window).SelectedItem?.ToString());
        Assert.True(Startup(window).Checked);
        Assert.Empty(raised);
    }

    [Fact]
    public void WhatIsHeard_ShowsOnTheFirstPage_AsTheKeyItsTempoAndHowSure_InThePersonsNotation()
    {
        using WelcomeWindow window = Make();
        Label tempo = Named<Label>(window, "HeardTempo");
        Label certainty = Named<Label>(window, "HeardCertainty");

        window.ShowHeard(Reading(ListeningState.Listening));
        Assert.Equal("A minor", KeyName(window).Text);
        Assert.Equal("A minor", KeyName(window).AccessibleName);
        Assert.Equal("128 BPM", tempo.Text);
        Assert.Equal("Confident", certainty.Text);
        Assert.Equal("Key code Am", Tile(window).AccessibleName);

        window.SyncFrom(Everything, new TraySettings { Notation = KeyNotationStyle.Camelot }, startWithWindows: false);
        Assert.Equal("Key code 8A", Tile(window).AccessibleName);

        window.ShowHeard(Reading(ListeningState.Listening, settled: false));
        Assert.Equal("128 BPM?", tempo.Text);
        Assert.Equal("Settling…", certainty.Text);
    }

    [Fact]
    public void ASharpOrFlatKey_IsSaidInWordsToAScreenReader_AsThePanelDoes()
    {
        using WelcomeWindow window = Make();

        window.ShowHeard(Reading(ListeningState.Listening, key: "Bb major"));

        Assert.Equal("B♭ major", KeyName(window).Text);
        Assert.Equal("B flat major", KeyName(window).AccessibleName);
    }

    [Fact]
    public void NothingPlaying_ShowsTheIdleTile_AndSaysWhatToDo()
    {
        using WelcomeWindow window = ShownOffScreen(Make());
        Label tempo = Named<Label>(window, "HeardTempo");
        Label certainty = Named<Label>(window, "HeardCertainty");

        Assert.Equal("No key yet", Tile(window).AccessibleName);
        Assert.Equal(WelcomeContent.NothingPlaying, KeyName(window).Text);

        window.ShowHeard(Reading(ListeningState.Listening));
        Assert.Equal("Key code Am", Tile(window).AccessibleName);
        Assert.True(tempo.Visible);
        Assert.True(certainty.Visible);

        window.ShowHeard(Reading(ListeningState.Idle));       // a held key from the last track does not look like a live one
        Assert.Equal(WelcomeContent.NothingPlaying, KeyName(window).Text);
        Assert.Equal("No key yet", Tile(window).AccessibleName);
        Assert.False(tempo.Visible);
        Assert.False(certainty.Visible);

        window.ShowHeard(Reading(ListeningState.Buffering, key: null, bpm: null));
        Assert.Equal(WelcomeContent.Listening, KeyName(window).Text);

        window.ShowHeard(null);
        Assert.Equal(WelcomeContent.NothingPlaying, KeyName(window).Text);
    }

    [Fact]
    public void TheTile_IsThePanelsOwnKeyTile_OnTheWheelColourOfTheKey()
    {
        using WelcomeWindow window = Make();

        window.ShowHeard(Reading(ListeningState.Listening));

        Assert.Equal(CamelotBadge.ColourOf(KeyNotation.Parse("A minor")).ToArgb(), Tile(window).FillForTest.ToArgb());
        Assert.Equal("Am", Tile(window).ShownTextForTest);
    }

    [Fact]
    public void WithoutTheKeyModel_NoGradeIsGiven_ButTheKeyIsStillShown()
    {
        using WelcomeWindow window = Make(new WelcomeFacts(KeyModelPresent: false, PanelKey, CopyHotkey: null));

        window.ShowHeard(Reading(ListeningState.Listening));

        Assert.Equal("A minor", KeyName(window).Text);
        Assert.False(Named<Label>(window, "HeardCertainty").Visible);
    }

    [Fact]
    public void WithCertaintyTurnedOff_TheWelcomeSaysNothingOfHowSure_AndTheScaleChangesTheWord()
    {
        using WelcomeWindow quiet = Make(settings: new TraySettings { ShowCertainty = false });
        using WelcomeWindow stricter = Make(new WelcomeFacts(KeyModelPresent: true, PanelKey, CopyHotkey: null,
            new KeyCertaintyScale(ConfidentAt: 0.80, FairlySureAt: 0.60, RelativeAt: 0.70)));
        ListeningReading reading = Reading(ListeningState.Listening) with
        {
            Key = new KeyEstimate(KeyNotation.Parse("A minor"), 0.7, 0.95, true, 15),
        };

        quiet.ShowHeard(reading);
        stricter.ShowHeard(reading);

        Assert.False(Named<Label>(quiet, "HeardCertainty").Visible);
        Assert.Equal("Fairly sure", Named<Label>(stricter, "HeardCertainty").Text);       // 0.7 is "Confident" on the app's own scale
    }

    [Fact]
    public void WhenThePanelShows_TheTryItLineAppearsOnce_AndStays_AsAnAlertForAScreenReader()
    {
        using WelcomeWindow window = Make();
        Label line = Named<Label>(window, "TriedIt");
        window.GoTo(2);

        window.NotePanelShown();

        Assert.Equal("That's the panel. Press Win+Shift+K again to hide it.", line.Text);
        window.NotePanelShown();
        Assert.Equal("That's the panel. Press Win+Shift+K again to hide it.", line.Text);
        Assert.Equal(AccessibleRole.Alert, line.AccessibleRole);
    }

    [Fact]
    public void TheTryItLine_IsKeptThroughAChangeOfShortcut_AndSaysHowThePanelNowHides()
    {
        using WelcomeWindow window = Make();
        window.NotePanelShown();

        window.SyncFrom(new WelcomeFacts(true, PanelHotkey: null, CopyHotkey: null), new TraySettings(), startWithWindows: false);

        Assert.Equal("That's the panel. Press Esc to hide it.", Named<Label>(window, "TriedIt").Text);
    }

    [Fact]
    public void WithNoPanelShortcut_PageThreeSaysToClickTheIcon_AndOffersSettings()
    {
        using WelcomeWindow window = Make(new WelcomeFacts(true, PanelHotkey: null, CopyHotkey: null));

        string[] text = [.. Descendants(window).Select(control => control.Text)];

        Assert.Contains("Click the TrayKey icon to show the panel. Try it now.", text);
        Assert.Contains("To show it from the keyboard, choose a shortcut in Settings.", text);
        Assert.DoesNotContain(text, line => line.Contains("Win+Shift+K", StringComparison.Ordinal));
    }

    [Fact]
    public void ASettingsLink_AsksForSettings()
    {
        int asked = 0;
        using WelcomeWindow window = ShownOffScreen(Make(new WelcomeFacts(true, PanelHotkey: null, CopyHotkey: null)));
        window.GoTo(2);
        window.SettingsRequested += (_, _) => asked++;
        LinkLabel link = Find<LinkLabel>(window, label => label.Text.StartsWith("To show it from the keyboard", StringComparison.Ordinal));

        Assert.Single(link.Links);
        Assert.Equal("Settings", link.Text.Substring(link.Links[0].Start, link.Links[0].Length));
        Click(link);

        Assert.Equal(1, asked);
    }

    [Fact]
    public void TheCopyRow_OffersSettings_WhenNoCopyShortcutIsSet_AndNamesItWhenOneIs()
    {
        using WelcomeWindow window = Make();
        LinkLabel row = Find<LinkLabel>(window, label => label.Text.StartsWith("Copy the key and BPM", StringComparison.Ordinal));
        Assert.Single(row.Links);

        window.SyncFrom(new WelcomeFacts(true, PanelKey, new Hotkey(HotkeyModifiers.Control | HotkeyModifiers.Alt, Keys.C)), new TraySettings(),
            startWithWindows: false);

        Assert.Equal("Copy the key and BPM", row.Text);
        Assert.DoesNotContain(row.Links.Cast<LinkLabel.Link>(), link => link.Length > 0);
        Assert.Contains(Descendants(window).OfType<Label>(), label => label.Text == "Ctrl+Alt+C");
    }

    [Fact]
    public void TheTaskbarButton_AsksWindows_AndASuccessSaysNothing()
    {
        int opened = 0;
        using WelcomeWindow window = ShownOffScreen(Make(openTaskbarSettings: () => { opened++; return true; }));
        window.GoTo(1);

        Find<Button>(window, button => button.Text == "Open taskbar settings").PerformClick();

        Assert.Equal(1, opened);
        Assert.Equal(string.Empty, Named<Label>(window, "TaskbarProblem").Text);
    }

    [Fact]
    public void WhenWindowsWillNotOpenTheTaskbarSettings_TheWindowSaysSoInOneLine_NeverWithAnExceptionsText()
    {
        using WelcomeWindow window = ShownOffScreen(Make(openTaskbarSettings: () => false));
        window.GoTo(1);

        Find<Button>(window, button => button.Text == "Open taskbar settings").PerformClick();

        Label problem = Named<Label>(window, "TaskbarProblem");
        Assert.Equal("Windows would not open its taskbar settings. Open Settings, then Personalization, then Taskbar.", problem.Text);
        Assert.True(problem.ForeColor.R > problem.ForeColor.G + 50, "a refusal is red");
    }

    [Fact]
    public void AMissingKeyModel_IsSaidOnPageOne_AndANormalStartSaysNothingOfIt()
    {
        using WelcomeWindow missing = Make(new WelcomeFacts(KeyModelPresent: false, PanelKey, null));
        using WelcomeWindow present = Make();

        Assert.Contains(Descendants(missing).OfType<Label>(), label => label.Text.StartsWith("The key model is missing", StringComparison.Ordinal));
        Assert.DoesNotContain(Descendants(present).OfType<Label>(), label => label.Text.Contains("model", StringComparison.Ordinal));
    }

    /// <summary>Follows a link the way a screen reader does: the label has no way to click from outside.</summary>
    private static void Click(LinkLabel label) => label.AccessibilityObject.GetChild(0)!.DoDefaultAction();
}

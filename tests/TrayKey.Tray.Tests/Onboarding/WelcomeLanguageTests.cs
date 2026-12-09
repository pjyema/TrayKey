// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The language box in page 1's header: where it is, what it offers, what choosing does, and that it follows Settings.</summary>
[Collection(WindowsCollection.Name)]
public class WelcomeLanguageTests
{
    private static readonly WelcomeFacts Facts = new(KeyModelPresent: true, TraySettings.DefaultPanelHotkey, CopyHotkey: null);

    private static WelcomeWindow Shown(TraySettings? settings = null) =>
        OffScreen.Shown(new WelcomeWindow(Facts, settings ?? new TraySettings(), startWithWindows: false, windowsLanguage: () => UiLanguage.English));

    private static ChoiceBox Box(Control root) => TextWalk.Descendants(root).OfType<ChoiceBox>().Single(box => box.Name == "LanguageBox");

    private static string Chosen(ChoiceBox box) => box.SelectedItem?.ToString() ?? string.Empty;

    [Fact]
    public void PageOnesHeader_HasTheLanguageBox_NamedLanguage_WithAGlobeBeforeIt_AndNoOtherPageHasIt()
    {
        using WelcomeWindow window = Shown();
        ChoiceBox box = Box(window);
        Label globe = TextWalk.Descendants(window).OfType<Label>().Single(label => label.Name == "LanguageGlyph");

        Assert.True(box.Visible);
        Assert.Equal("Language", box.AccessibleName);
        Assert.Equal("", globe.Text);
        Assert.Equal(Typeface.Icons, globe.Font.Name);
        Assert.Equal(12f, globe.Font.SizeInPoints);          // 16 logical pixels, the size of Windows' own glyphs
        Assert.True(globe.PointToScreen(Point.Empty).X + globe.Width <= box.PointToScreen(Point.Empty).X, "the globe comes before the box");

        window.GoTo(1);

        Assert.False(box.Visible);
        Assert.False(globe.Visible);
    }

    [Fact]
    public void TheBox_IsAtTheRightEdgeOfTheContent_AndTheHeaderIsAsTallOnEveryPage()
    {
        using WelcomeWindow window = Shown();
        ChoiceBox box = Box(window);
        IconButton back = TextWalk.Descendants(window).OfType<IconButton>().Single();

        Point boxAt = window.PointToClient(box.PointToScreen(Point.Empty));
        int right = window.ClientSize.Width - window.Padding.Right;
        Assert.True(Math.Abs(boxAt.X + box.Width - right) <= 1, $"the box ends at {boxAt.X + box.Width} and the content at {right}");
        Assert.Equal(window.LogicalToDeviceUnits(296), box.Width);

        int pageTop = window.CurrentPage.PointToScreen(Point.Empty).Y;
        window.GoTo(1);
        Assert.Equal(pageTop, window.CurrentPage.PointToScreen(Point.Empty).Y);
        Assert.True(back.Visible);
    }

    [Fact]
    public void TheBox_IsItsFullHeight_AndItsParentIsAsTall_SoNothingCutsItOff()
    {
        using WelcomeWindow window = Shown();
        ChoiceBox box = Box(window);
        IconButton back = TextWalk.Descendants(window).OfType<IconButton>().Single();
        Control group = box.Parent!;

        Assert.Equal(ChoiceBox.HeightAt(window.DeviceDpi), box.Height);
        Assert.True(group.Height >= box.Height, $"the box is {box.Height} px tall in a parent {group.Height} px tall");
        Assert.Equal(0, box.Top);       // not centred in its cell: it is made its full height after it was placed, and would hang out of it
        Assert.Equal(back.Parent!.Height, group.Height);       // the header row is as tall with the box as with the back arrow alone
    }

    [Fact]
    public void ItOffersTheWindowsDefault_English_AndEspanol_AndChoosesTheCurrentOne()
    {
        using WelcomeWindow system = Shown();
        using WelcomeWindow spanish = Shown(new TraySettings { Language = "es" });

        Assert.Equal(["Windows default (English)", "English", "Español"], Box(system).Items.Cast<object>().Select(item => item.ToString()));
        Assert.Equal("Windows default (English)", Chosen(Box(system)));
        Assert.Equal("Español", Chosen(Box(spanish)));
    }

    [Fact]
    public void ChoosingEspanol_RaisesTheChange_OfTheLanguageAndNothingElse_AndStaysOnPageOne()
    {
        Func<TraySettings, TraySettings>? change = null;
        using WelcomeWindow window = Shown();
        window.Changed += (_, c) => change = c;
        ChoiceBox box = Box(window);

        box.SelectedItem = box.Items.Cast<object>().Single(item => item.ToString() == "Español");

        Assert.NotNull(change);
        TraySettings result = change(new TraySettings { Notation = KeyNotationStyle.Camelot, PanelPinned = true });
        Assert.Equal("es", result.Language);
        Assert.Equal(KeyNotationStyle.Camelot, result.Notation);
        Assert.True(result.PanelPinned);
        Assert.Equal(0, window.PageIndex);
    }

    [Fact]
    public void ChoosingTheWindowsDefault_RaisesAChangeToNoChosenLanguage()
    {
        Func<TraySettings, TraySettings>? change = null;
        using WelcomeWindow window = Shown(new TraySettings { Language = "es" });
        window.Changed += (_, c) => change = c;
        ChoiceBox box = Box(window);

        box.SelectedItem = box.Items.Cast<object>().First();

        Assert.Null(change!(new TraySettings { Language = "es" }).Language);
    }

    [Fact]
    public void ALanguageChosenInSettings_ShowsInTheBox_WithoutRaisingAnything()
    {
        var raised = new List<string>();
        using WelcomeWindow window = Shown();
        window.Changed += (_, _) => raised.Add("changed");

        window.SyncFrom(Facts, new TraySettings { Language = "es" }, startWithWindows: false);
        Assert.Equal("Español", Chosen(Box(window)));

        window.SyncFrom(Facts, new TraySettings(), startWithWindows: false);
        Assert.Equal("Windows default (English)", Chosen(Box(window)));
        Assert.Empty(raised);
    }

    [Fact]
    public void WhenTheAppChangesLanguage_TheEntriesAreRewritten_AndTheChoiceStaysChosen()
    {
        using WelcomeWindow window = Shown(new TraySettings { Language = "es" });
        string[] english = [.. Box(window).Items.Cast<object>().Select(item => item.ToString()!)];

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            window.ApplyText();

            Assert.Equal("Idioma", Box(window).AccessibleName);
            Assert.Equal(["Predeterminado de Windows (English)", "English", "Español"],
                Box(window).Items.Cast<object>().Select(item => item.ToString()));
            Assert.Equal("Español", Chosen(Box(window)));
        }

        using (LanguageScope.Use(UiLanguage.English))
        {
            window.ApplyText();

            Assert.Equal(english, Box(window).Items.Cast<object>().Select(item => item.ToString()));
        }
    }

    [Fact]
    public void TabOnPageOne_GoesFromThePageToTheLanguageBox_ThenCloseThenNext()
    {
        using WelcomeWindow window = Shown();
        window.GoTo(0);
        Assert.Same(window.CurrentPage, window.ActiveControl);
        var visited = new List<string>();

        for (int stop = 0; stop < 3; stop++)
        {
            window.SelectNextControl(window.ActiveControl, forward: true, tabStopOnly: true, nested: true, wrap: true);
            visited.Add(window.ActiveControl is ChoiceBox ? "Language" : window.ActiveControl?.Text ?? string.Empty);
        }

        Assert.Equal(["Language", "Close", "Next"], visited);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void OnTheOtherPages_ShiftTabFromThePageGoesToTheBackArrow(int page)
    {
        using WelcomeWindow window = Shown();
        window.GoTo(page);
        IconButton back = TextWalk.Descendants(window).OfType<IconButton>().Single();

        window.SelectNextControl(window.ActiveControl, forward: false, tabStopOnly: true, nested: true, wrap: false);

        Assert.Same(back, window.ActiveControl);
    }

    [Fact]
    public void TheBoxTakesThePalettesColours()
    {
        using WelcomeWindow window = Shown();

        Assert.Equal(WindowsTheme.Palette, Box(window).Palette);
    }

    [Fact]
    public void ChoosingEspanolOnPageOne_ChangesEveryWindowsWords_AndSettingsShowsEspanol_AndTheWelcomeStaysOnPageOne()
    {
        TraySettings current = new();
        using var settingsWindow = new SettingsWindow(current, startWithWindows: false, (_, _) => null, windowsLanguage: () => UiLanguage.English);
        using var host = new WelcomeHost(
            new WelcomeBindings(() => Facts, () => current, () => false, () => null, change => current = change(current), _ => { }, () => { }),
            window =>
            {
                window.StartPosition = FormStartPosition.Manual;
                window.Location = new Point(-32000, -32000);
                window.ShowInTaskbar = false;
                window.Opacity = 0;
            },
            windowsLanguage: () => UiLanguage.English);
        host.Open();
        WelcomeWindow welcome = Application.OpenForms.OfType<WelcomeWindow>().Single();
        int width = welcome.Width;
        string headline = TextWalk.Descendants(welcome.CurrentPage).OfType<Label>().First().Text;

        ChoiceBox box = Box(welcome);
        box.SelectedItem = box.Items.Cast<object>().Single(item => item.ToString() == "Español");

        Assert.Equal("es", current.Language);

        // what the tray does next, once the event that made the choice has returned
        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            settingsWindow.ApplyText();
            host.ApplyText();
            settingsWindow.SyncFrom(current, startWithWindows: false);
            host.Sync();

            Assert.NotEqual(headline, TextWalk.Descendants(welcome.CurrentPage).OfType<Label>().First().Text);
            Assert.Equal("TrayKey está escuchando", TextWalk.Descendants(welcome.CurrentPage).OfType<Label>().First().Text);
            Assert.Equal("Español", Chosen(Box(welcome)));
            ChoiceBox settingsLanguage = TextWalk.Descendants(settingsWindow).OfType<ChoiceBox>()
                .First(settingsBox => settingsBox.AccessibleName == "Idioma");
            Assert.Equal("Español", Chosen(settingsLanguage));
            Assert.Equal(0, welcome.PageIndex);
            Assert.Equal(width, welcome.Width);
        }
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tray.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("traykey-settings-");

    private string PathOf(string name = "settings.json") => Path.Combine(directory.FullName, name);

    public void Dispose() => directory.Delete(recursive: true);

    [Fact]
    public void WithNoFile_TheDefaultsAreUsed()
    {
        TraySettings settings = new SettingsStore(PathOf()).Load();

        Assert.Equal(new TraySettings(), settings);
        Assert.False(settings.PanelPinned);
        Assert.Equal(BpmRange.Auto, settings.BpmRange);
    }

    [Fact]
    public void WhatIsSaved_IsWhatComesBack()
    {
        var store = new SettingsStore(PathOf());
        var saved = new TraySettings
        {
            PanelPinned = true,
            ShowPanelOnStart = true,
            BpmRange = BpmRange.From80To160,
            Notation = KeyNotationStyle.OpenKey,
            ShowCertainty = false,
            ShowNotes = false,
            Language = "es",
            FirstRunDone = true,
            PanelHotkey = new Hotkey(HotkeyModifiers.Control | HotkeyModifiers.Alt, Keys.K),
            CopyHotkey = new Hotkey(HotkeyModifiers.Windows | HotkeyModifiers.Shift, Keys.F9),
        };

        store.Save(saved);

        Assert.Equal(saved, store.Load());
    }

    [Fact]
    public void TheChosenDevices_AreSavedWithTheirNames_AndComeBack()
    {
        var store = new SettingsStore(PathOf());
        var saved = new TraySettings
        {
            OutputDevice = new AudioDevice("{0.0.0.00000000}.{8e4f1c52-0001}", "Speakers (Realtek(R) Audio)"),
            InputDevice = new AudioDevice("{0.0.1.00000000}.{7a1d3e90-0002}", "Headset \"Studio\" Microphone"),
        };

        store.Save(saved);

        Assert.Equal(saved, store.Load());
    }

    [Fact]
    public void NoDeviceChosen_IsWrittenAsNull_AndReadBackAsWindowsDefault()
    {
        var store = new SettingsStore(PathOf());

        store.Save(new TraySettings());

        Assert.Contains("\"OutputDevice\": null", File.ReadAllText(PathOf()), StringComparison.Ordinal);
        Assert.Null(store.Load().OutputDevice);
        Assert.Null(store.Load().InputDevice);
    }

    [Fact]
    public void AFileFromBeforeDevicesCouldBeChosen_FollowsWindowsDefault_AndKeepsEverythingElse()
    {
        File.WriteAllText(PathOf(), """{ "Version": 4, "PanelPinned": true, "Language": "es" }""");

        TraySettings settings = new SettingsStore(PathOf()).Load();

        Assert.Null(settings.OutputDevice);
        Assert.Null(settings.InputDevice);
        Assert.True(settings.PanelPinned);
        Assert.Equal("es", settings.Language);
    }

    [Theory]
    [InlineData("\"usb\"")]
    [InlineData("42")]
    [InlineData("{ }")]
    [InlineData("""{ "Id": "", "Name": "Empty ID" }""")]
    [InlineData("""{ "Id": 7, "Name": "Number" }""")]
    [InlineData("""{ "Id": "out-1" }""")]
    public void ADeviceThatCannotBeRead_FollowsWindowsDefault_AndCostsNothingElse(string value)
    {
        File.WriteAllText(PathOf(), $$"""{ "PanelPinned": true, "OutputDevice": {{value}}, "InputDevice": {{value}} }""");

        TraySettings settings = new SettingsStore(PathOf()).Load();

        Assert.Null(settings.OutputDevice);
        Assert.Null(settings.InputDevice);
        Assert.True(settings.PanelPinned);
    }

    [Fact]
    public void TheDefaults_AreWhatANewUserGets()
    {
        var defaults = new TraySettings();

        Assert.Equal(KeyNotationStyle.Musical, defaults.Notation);   // Am, F♯, B♭m: what a musician reads
        Assert.True(defaults.ShowCertainty);
        Assert.True(defaults.ShowNotes);
        Assert.Null(defaults.Language);                  // follow Windows' display language
        Assert.False(defaults.FirstRunDone);
        Assert.Equal(TraySettings.DefaultPanelHotkey, defaults.PanelHotkey);    // Win+Shift+K
        Assert.Null(defaults.CopyHotkey);                                       // this one is registered only when asked for
    }

    [Fact]
    public void ANotation_IsWrittenByName_AndAHotkeyAsText()
    {
        var store = new SettingsStore(PathOf());

        store.Save(new TraySettings
        {
            Notation = KeyNotationStyle.Musical,
            PanelHotkey = new Hotkey(HotkeyModifiers.Control | HotkeyModifiers.Alt,
            Keys.K)
        });

        string text = File.ReadAllText(PathOf());
        Assert.Contains("\"Notation\": \"Musical\"", text);
        Assert.Contains("\"PanelHotkey\": \"Ctrl+Alt+K\"", text);
    }

    [Fact]
    public void FollowingWindows_IsWrittenAsNull_AndReadBackAsNull()
    {
        var store = new SettingsStore(PathOf());

        store.Save(new TraySettings { Language = null });

        Assert.Contains("\"Language\": null", File.ReadAllText(PathOf()));
        Assert.Null(store.Load().Language);
    }

    [Fact]
    public void AChosenLanguage_IsWrittenAsItsTag()
    {
        new SettingsStore(PathOf()).Save(new TraySettings { Language = "es" });

        Assert.Contains("\"Language\": \"es\"", File.ReadAllText(PathOf()));
    }

    [Fact]
    public void AFileFromBeforeLanguages_FollowsWindows_AndKeepsEverythingElse()
    {
        File.WriteAllText(PathOf(), """{ "Version": 4, "PanelPinned": true, "Notation": "OpenKey" }""");

        TraySettings settings = new SettingsStore(PathOf()).Load();

        Assert.Null(settings.Language);
        Assert.True(settings.PanelPinned);
        Assert.Equal(KeyNotationStyle.OpenKey, settings.Notation);
    }

    [Theory]
    [InlineData("\"xx\"")]             // a language the app does not have
    [InlineData("\"es-ES\"")]          // only neutral tags are stored
    [InlineData("\"qps-ploc\"")]       // the pseudo-locale is for tools
    [InlineData("\"\"")]
    [InlineData("42")]
    [InlineData("true")]
    [InlineData("{ \"a\": 1 }")]
    [InlineData("null")]
    public void ALanguageThatIsNotOneTheAppHas_MeansFollowWindows_AndCostsNothingElse(string value)
    {
        File.WriteAllText(PathOf(), $$"""{ "PanelPinned": true, "Language": {{value}} }""");

        TraySettings settings = new SettingsStore(PathOf()).Load();

        Assert.Null(settings.Language);
        Assert.True(settings.PanelPinned);
    }

    [Theory]
    [InlineData("\"ES\"", "es")]
    [InlineData("\"En\"", "en")]
    public void ATagInAnotherCase_IsTheSameLanguage_WrittenInOurs(string value, string expected)
    {
        File.WriteAllText(PathOf(), $$"""{ "Language": {{value}} }""");

        Assert.Equal(expected, new SettingsStore(PathOf()).Load().Language);
    }

    [Fact]
    public void AFileThatExistsButPredatesTheFirstRunFlag_MeansTheAppHasRunHere()
    {
        // An upgrade is not a new user: nobody who has been using it for weeks is greeted as a stranger.
        File.WriteAllText(PathOf(), """{ "PanelPinned": true }""");

        Assert.True(new SettingsStore(PathOf()).Load().FirstRunDone);
    }

    [Fact]
    public void WithNoFileAtAll_ItIsTheFirstRun()
    {
        Assert.False(new SettingsStore(PathOf()).Load().FirstRunDone);
    }

    [Theory]
    [InlineData("\"Shift+K\"")]          // Shift alone would take a capital letter from every other program
    [InlineData("\"Ctrl+Alt\"")]         // no key
    [InlineData("\"Ctrl+Alt+Banana\"")]
    [InlineData("42")]
    [InlineData("\"\"")]
    public void AHotkeyThatCannotBeUsed_MeansNoHotkey_AndCostsNothingElse(string value)
    {
        File.WriteAllText(PathOf(), $$"""{ "PanelPinned": true, "CopyHotkey": {{value}} }""");

        TraySettings settings = new SettingsStore(PathOf()).Load();

        Assert.Null(settings.CopyHotkey);
        Assert.True(settings.PanelPinned);
    }

    [Theory]
    [InlineData("\"Shift+K\"")]
    [InlineData("\"Ctrl+Alt\"")]
    [InlineData("\"Ctrl+Alt+Banana\"")]
    [InlineData("42")]
    [InlineData("\"\"")]
    public void AnUnreadablePanelHotkey_MeansTheDefault(string value)
    {
        File.WriteAllText(PathOf(), $$"""{ "Version": 4, "PanelPinned": true, "PanelHotkey": {{value}} }""");

        TraySettings settings = new SettingsStore(PathOf()).Load();

        Assert.Equal(TraySettings.DefaultPanelHotkey, settings.PanelHotkey);      // a value nobody could have meant is not a removal
        Assert.True(settings.PanelPinned);
    }

    [Fact]
    public void MotionIsOnByDefault_ForANewUserAndForAnUpgrade()
    {
        Assert.True(new TraySettings().AnimatePanel);

        File.WriteAllText(PathOf(), """{ "Version": 4, "PanelPinned": true }""");        // a file from before the setting existed

        Assert.True(new SettingsStore(PathOf()).Load().AnimatePanel);
    }

    [Fact]
    public void TurningMotionOff_IsRemembered_AndCostsNothingElse()
    {
        var store = new SettingsStore(PathOf());

        store.Save(new TraySettings { AnimatePanel = false, ShowNotes = false });

        Assert.Contains("\"AnimatePanel\": false", File.ReadAllText(PathOf()));
        TraySettings loaded = store.Load();
        Assert.False(loaded.AnimatePanel);
        Assert.False(loaded.ShowNotes);
    }

    [Fact]
    public void TheLight_FollowsTheBeatByDefault_WithNoDelay_AndAFileFromBeforeItExistedGetsThat()
    {
        var defaults = new TraySettings();
        Assert.Equal(LightFollows.Beat, defaults.LightFollows);                  // L1's default: the beat, with the energy
        Assert.Equal(0, defaults.LightDelayMilliseconds);
        Assert.True(defaults.AutomaticLightDelay);                               // the app chooses the delay unless the person does

        File.WriteAllText(PathOf(), """{ "Version": 4, "ShowNotes": false }""");
        TraySettings loaded = new SettingsStore(PathOf()).Load();

        Assert.Equal(LightFollows.Beat, loaded.LightFollows);
        Assert.Equal(0, loaded.LightDelayMilliseconds);
        Assert.True(loaded.AutomaticLightDelay);
    }

    [Theory]
    [InlineData("0", true)]                      // the old default, or none: Automatic, which is none for a wired output
    [InlineData("150", false)]                   // a delay the person set: kept
    [InlineData("\"slow\"", true)]
    public void AFileFromBeforeTheAutomaticDelay_KeepsTheDelayThePersonSet_AndReadsNoneAsAutomatic(string stored, bool automatic)
    {
        File.WriteAllText(PathOf(), $$"""{ "Version": 4, "LightDelayMilliseconds": {{stored}} }""");

        TraySettings loaded = new SettingsStore(PathOf()).Load();

        Assert.Equal(automatic, loaded.AutomaticLightDelay);
    }

    [Fact]
    public void AutomaticOrAChosenDelay_IsSavedAndComesBack_AlsoAChosenNone()
    {
        var store = new SettingsStore(PathOf());

        store.Save(new TraySettings { AutomaticLightDelay = false, LightDelayMilliseconds = 0 });
        TraySettings none = store.Load();
        store.Save(new TraySettings { AutomaticLightDelay = true, LightDelayMilliseconds = 250 });
        TraySettings automatic = store.Load();

        Assert.False(none.AutomaticLightDelay);
        Assert.Equal(0, none.LightDelayMilliseconds);
        Assert.True(automatic.AutomaticLightDelay);
        Assert.Equal(250, automatic.LightDelayMilliseconds);
        Assert.Contains("\"AutomaticLightDelay\": true", File.ReadAllText(PathOf()));
    }

    [Fact]
    public void TheLightAndItsDelay_AreSavedByNameAndNumber_AndComeBack()
    {
        var store = new SettingsStore(PathOf());

        store.Save(new TraySettings { LightFollows = LightFollows.Peaks, AutomaticLightDelay = false, LightDelayMilliseconds = 200 });

        string text = File.ReadAllText(PathOf());
        Assert.Contains("\"LightFollows\": \"Peaks\"", text);
        Assert.Contains("\"LightDelayMilliseconds\": 200", text);
        TraySettings loaded = store.Load();
        Assert.Equal(LightFollows.Peaks, loaded.LightFollows);
        Assert.Equal(200, loaded.LightDelayMilliseconds);
    }

    [Theory]
    [InlineData("\"Sideways\"")]                 // a name nothing has
    [InlineData("3")]                           // not a name
    [InlineData("null")]
    public void ALightOfTheWrongKind_MeansTheDefault(string stored)
    {
        File.WriteAllText(PathOf(), $$"""{ "Version": 4, "LightFollows": {{stored}} }""");

        Assert.Equal(LightFollows.Beat, new SettingsStore(PathOf()).Load().LightFollows);
    }

    [Theory]
    [InlineData("-50", 0)]
    [InlineData("0", 0)]
    [InlineData("120", 100)]                    // a file edited by hand: the nearest step of 50
    [InlineData("130", 150)]
    [InlineData("300", 300)]
    [InlineData("900", 300)]
    [InlineData("\"slow\"", 0)]
    public void TheDelay_IsHeldToTheStepsOf50BetweenNothingAnd300(string stored, int expected)
    {
        File.WriteAllText(PathOf(), $$"""{ "Version": 4, "LightDelayMilliseconds": {{stored}} }""");

        Assert.Equal(expected, new SettingsStore(PathOf()).Load().LightDelayMilliseconds);
    }

    [Fact]
    public void AMotionValueOfTheWrongKind_MeansOn()
    {
        File.WriteAllText(PathOf(), """{ "Version": 4, "AnimatePanel": "no", "ShowNotes": false }""");

        TraySettings settings = new SettingsStore(PathOf()).Load();

        Assert.True(settings.AnimatePanel);
        Assert.False(settings.ShowNotes);
    }

    [Fact]
    public void ThePinnedPlace_IsRemembered_AsTwoNumbers_AndThereIsNoneToStartWith()
    {
        var store = new SettingsStore(PathOf());
        Assert.Null(new TraySettings().PinnedPlace);

        // a monitor to the left of the main one has negative places
        store.Save(new TraySettings { PanelPinned = true, PinnedPlace = new Point(1234, -56) });

        string text = File.ReadAllText(PathOf());
        Assert.Contains("\"X\": 1234", text);
        Assert.Contains("\"Y\": -56", text);
        Assert.Equal(new Point(1234, -56), store.Load().PinnedPlace);
    }

    [Theory]
    [InlineData("\"PinnedPlace\": null")]
    [InlineData("\"PinnedPlace\": 42")]
    [InlineData("\"PinnedPlace\": \"100,200\"")]
    [InlineData("\"PinnedPlace\": { \"X\": 100 }")]
    [InlineData("\"PinnedPlace\": { \"X\": \"a\", \"Y\": 2 }")]
    [InlineData("\"PinnedPlace\": { \"X\": 1.5, \"Y\": 2 }")]
    public void APlaceThatCannotBeRead_MeansNoPlace_AndCostsNothingElse(string entry)
    {
        File.WriteAllText(PathOf(), "{ \"Version\": 4, \"PanelPinned\": true, " + entry + " }");

        TraySettings settings = new SettingsStore(PathOf()).Load();

        Assert.Null(settings.PinnedPlace);
        Assert.True(settings.PanelPinned);
    }

    [Fact]
    public void AnUnpinnedPanel_HasNoPlaceToKeep_WhenTheTraySavesIt()
    {
        var store = new SettingsStore(PathOf());
        store.Save(new TraySettings { PanelPinned = true, PinnedPlace = new Point(10, 20) });

        store.Save(store.Load() with { PanelPinned = false, PinnedPlace = null });

        Assert.Null(store.Load().PinnedPlace);
        Assert.Contains("\"PinnedPlace\": null", File.ReadAllText(PathOf()));
    }

    [Fact]
    public void ANewFile_ShowsThePanelWithWinShiftK()
    {
        TraySettings settings = new SettingsStore(PathOf()).Load();

        Assert.Equal(new Hotkey(HotkeyModifiers.Windows | HotkeyModifiers.Shift, Keys.K), settings.PanelHotkey);
        Assert.Null(settings.CopyHotkey);
    }

    [Theory]
    [InlineData("""{ "Version": 3, "PanelHotkey": null, "CopyHotkey": null }""")]      // what an earlier version wrote when nothing was set
    [InlineData("""{ "Version": 3 }""")]
    [InlineData("""{ "Version": 2, "PanelHotkey": null }""")]
    [InlineData("""{ "PanelPinned": true }""")]                                          // before settings were versioned
    public void AnOlderFileWithNoPanelHotkey_GetsTheDefaultOnce(string content)
    {
        File.WriteAllText(PathOf(), content);
        var store = new SettingsStore(PathOf());

        TraySettings upgraded = store.Load();
        Assert.Equal(TraySettings.DefaultPanelHotkey, upgraded.PanelHotkey);

        store.Save(upgraded);                                                            // once saved it is a version-4 file, and keeps it
        string text = File.ReadAllText(PathOf());
        Assert.Contains("\"Version\": 4", text);
        Assert.Equal(TraySettings.DefaultPanelHotkey, store.Load().PanelHotkey);
    }

    [Fact]
    public void AVersion4File_WhereTheHotkeyWasRemoved_KeepsItRemoved()
    {
        var store = new SettingsStore(PathOf());
        store.Save(new TraySettings { PanelHotkey = null });        // the person pressed Backspace in Settings

        Assert.Contains("\"PanelHotkey\": null", File.ReadAllText(PathOf()));
        Assert.Null(store.Load().PanelHotkey);
        Assert.Null(store.Load().PanelHotkey);                        // and stays so, load after load
    }

    [Theory]
    [InlineData(null)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(99)]
    public void AChosenHotkey_IsKeptAtEveryVersion(int? version)
    {
        string versionField = version is { } number ? $"\"Version\": {number}, " : string.Empty;
        File.WriteAllText(PathOf(), $$"""{ {{versionField}}"PanelHotkey": "Ctrl+Alt+K" }""");

        TraySettings settings = new SettingsStore(PathOf()).Load();

        Assert.Equal(new Hotkey(HotkeyModifiers.Control | HotkeyModifiers.Alt, Keys.K), settings.PanelHotkey);
    }

    [Fact]
    public void AHotkeyWrittenWithTheWindowsKeyLast_IsReadAndThenWrittenWithItFirst()
    {
        File.WriteAllText(PathOf(), """{ "Version": 3, "PanelHotkey": "Shift+Win+K" }""");
        var store = new SettingsStore(PathOf());

        store.Save(store.Load());

        Assert.Contains("\"PanelHotkey\": \"Win+Shift+K\"", File.ReadAllText(PathOf()));
    }

    [Fact]
    public void TheDefault_IsWrittenWinShiftK()
    {
        new SettingsStore(PathOf()).Save(new TraySettings());

        Assert.Contains("\"PanelHotkey\": \"Win+Shift+K\"", File.ReadAllText(PathOf()));
    }

    [Fact]
    public void Accidentals_AreAutomaticForAnOlderFile_AndAnUnknownValue_AndRoundTrip()
    {
        File.WriteAllText(PathOf(), """{ "Version": 4, "Notation": "Musical" }""");
        Assert.Equal(Accidentals.Automatic, new SettingsStore(PathOf()).Load().Accidentals);

        File.WriteAllText(PathOf(), """{ "Accidentals": "Quarters" }""");
        Assert.Equal(Accidentals.Automatic, new SettingsStore(PathOf()).Load().Accidentals);

        var store = new SettingsStore(PathOf());
        store.Save(new TraySettings { Accidentals = Accidentals.Flats });
        Assert.Equal(Accidentals.Flats, store.Load().Accidentals);
    }

    [Fact]
    public void ANotationThisVersionDoesNotKnow_FallsBackToTheDefault()
    {
        File.WriteAllText(PathOf(), """{ "Notation": "Solfege", "ShowNotes": false }""");

        TraySettings settings = new SettingsStore(PathOf()).Load();

        Assert.Equal(KeyNotationStyle.Musical, settings.Notation);
        Assert.False(settings.ShowNotes);
    }

    // The first version wrote its default, Camelot, into every settings file it saved (version 2), so a Camelot in such a file is
    // not a choice anyone made. It is read as musical names, once; a file written since says what the person chose.
    [Theory]
    [InlineData(2, "Camelot", KeyNotationStyle.Musical)]
    [InlineData(1, "Camelot", KeyNotationStyle.Musical)]
    [InlineData(null, "Camelot", KeyNotationStyle.Musical)]     // a file with no version at all is version 1
    [InlineData(2, "OpenKey", KeyNotationStyle.OpenKey)]        // a real choice, whatever the version
    [InlineData(2, "Musical", KeyNotationStyle.Musical)]
    [InlineData(3, "Camelot", KeyNotationStyle.Camelot)]        // written by 1.1 or later: chosen
    [InlineData(3, "OpenKey", KeyNotationStyle.OpenKey)]
    public void ACamelotFromBefore1_1_IsReadAsMusicalNames_ButAnyOtherChoiceIsKept(int? version, string notation, KeyNotationStyle expected)
    {
        string versionField = version is { } number ? $"\"Version\": {number}, " : string.Empty;
        File.WriteAllText(PathOf(), "{ " + versionField + $"\"Notation\": \"{notation}\", \"PanelPinned\": true }}");

        TraySettings settings = new SettingsStore(PathOf()).Load();

        Assert.Equal(expected, settings.Notation);
        Assert.True(settings.PanelPinned);              // the migration touches nothing else
    }

    [Theory]
    [InlineData("\"3\"")]      // a version that is there but is not a number
    [InlineData("3.5")]
    [InlineData("true")]
    public void AVersionThatCannotBeRead_IsNotAOneDotZeroFile_SoItChangesNoChoice(string version)
    {
        File.WriteAllText(PathOf(), $$"""{ "Version": {{version}}, "Notation": "Camelot" }""");

        Assert.Equal(KeyNotationStyle.Camelot, new SettingsStore(PathOf()).Load().Notation);
    }

    [Fact]
    public void AFileWithNoNotation_OrNoFileAtAll_MeansMusicalNames()
    {
        File.WriteAllText(PathOf(), """{ "Version": 2, "PanelPinned": true }""");
        Assert.Equal(KeyNotationStyle.Musical, new SettingsStore(PathOf()).Load().Notation);

        Assert.Equal(KeyNotationStyle.Musical, new SettingsStore(PathOf("missing.json")).Load().Notation);
    }

    [Fact]
    public void ACamelotChosenAfterTheUpgrade_SurvivesTheNextStart()
    {
        // Saved by this version, so it carries the current version: the migration must not read it as the old default.
        var store = new SettingsStore(PathOf());
        store.Save(new TraySettings { Notation = KeyNotationStyle.Camelot });

        Assert.Equal(KeyNotationStyle.Camelot, store.Load().Notation);
    }

    [Fact]
    public void ARangeIsWrittenByName_SoReorderingTheEnumNeverChangesAFile()
    {
        var store = new SettingsStore(PathOf());

        store.Save(new TraySettings { BpmRange = BpmRange.From70To140 });

        string text = File.ReadAllText(PathOf());
        Assert.Contains("\"BpmRange\": \"From70To140\"", text);
        Assert.Contains($"\"Version\": {TraySettings.CurrentVersion}", text);
    }

    [Fact]
    public void AFileFromBeforeSettingsWereVersioned_IsReadAsItIs_AndTheNewOnesTakeTheirDefaults()
    {
        // What the app wrote up to and including v0.3: two flags, no version.
        File.WriteAllText(PathOf(), """{ "PanelPinned": true, "ShowPanelOnStart": true }""");

        TraySettings settings = new SettingsStore(PathOf()).Load();

        Assert.True(settings.PanelPinned);
        Assert.True(settings.ShowPanelOnStart);
        Assert.Equal(BpmRange.Auto, settings.BpmRange);
        Assert.Equal(KeyNotationStyle.Musical, settings.Notation);
        Assert.True(settings.ShowCertainty);
        Assert.Equal(TraySettings.CurrentVersion, settings.Version);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json at all")]
    [InlineData("[1, 2, 3]")]
    [InlineData("null")]
    public void AFileThatCannotBeRead_MeansDefaults_NotACrash(string content)
    {
        File.WriteAllText(PathOf(), content);

        Assert.Equal(new TraySettings(), new SettingsStore(PathOf()).Load());
    }

    [Fact]
    public void AValueOfTheWrongKind_CostsThatSettingOnly()
    {
        File.WriteAllText(PathOf(), """{ "PanelPinned": "yes please", "ShowPanelOnStart": true }""");

        TraySettings settings = new SettingsStore(PathOf()).Load();

        Assert.False(settings.PanelPinned);
        Assert.True(settings.ShowPanelOnStart);
    }

    [Fact]
    public void ARangeThisVersionDoesNotKnow_FallsBackToAuto_AndKeepsTheRestOfTheFile()
    {
        File.WriteAllText(PathOf(), """{ "PanelPinned": true, "BpmRange": "From100To200" }""");

        TraySettings settings = new SettingsStore(PathOf()).Load();

        Assert.True(settings.PanelPinned);
        Assert.Equal(BpmRange.Auto, settings.BpmRange);
    }

    [Fact]
    public void AFileFromANewerVersion_IsReadForWhatThisVersionKnows()
    {
        File.WriteAllText(PathOf(), """{ "Version": 99, "PanelPinned": true, "SomethingFromTheFuture": { "a": 1 } }""");

        TraySettings settings = new SettingsStore(PathOf()).Load();

        Assert.True(settings.PanelPinned);
    }

    [Fact]
    public void Saving_LeavesNoTemporaryFileBehind_AndCreatesTheFolder()
    {
        string nested = Path.Combine(directory.FullName, "a", "b", "settings.json");

        new SettingsStore(nested).Save(new TraySettings { PanelPinned = true });

        Assert.Equal(["settings.json"], Directory.GetFiles(Path.GetDirectoryName(nested)!).Select(Path.GetFileName));
    }

    [Fact]
    public void Saving_WhereItCannot_IsQuiet()
    {
        // A file where the folder should be: creating the directory fails.
        File.WriteAllText(PathOf("blocker"), "not a folder");

        var store = new SettingsStore(Path.Combine(PathOf("blocker"), "settings.json"));

        store.Save(new TraySettings { PanelPinned = true });   // must not throw
        Assert.Equal(new TraySettings(), store.Load());
    }
}

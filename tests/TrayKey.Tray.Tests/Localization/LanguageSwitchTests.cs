// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.RegularExpressions;

namespace TrayKey.Tray.Tests;

/// <summary>
/// Changing the language while the app runs: each window is built in English, the language is changed, the window is told, and
/// then every text it has is a different one, except a word that is the same in both languages. Going back gives the text of a fresh English build.
/// </summary>
[Collection(WindowsCollection.Name)]
public sealed partial class LanguageSwitchTests
{
    // Words that are written the same in English and in Spanish, or are not the app's to translate: Windows' own name, a section called "Panel" or
    // "General", the unit, a key as Windows spells it on a keyboard. Anything else left unchanged after a switch is a word that was missed.
    private static readonly string[] SameInBoth = ["Panel", "General", "Tempo", "Windows", "TrayKey", "BPM", "ms", "Win", "Ctrl", "Alt", "Insert",
        "Open Key", "Camelot", "Esc", "GPL", "ZIP", "Bluetooth", "DJ"];

    [GeneratedRegex("[A-Za-z]{3,}")]
    private static partial Regex ThreeLetters();

    private static List<string> SameButShouldNotBe((string Where, string Text)[] english, (string Where, string Text)[] spanish, string[] fixtures)
    {
        Assert.Equal(english.Length, spanish.Length);
        List<string> same = [];
        for (int i = 0; i < english.Length; i++)
        {
            Assert.Equal(english[i].Where, spanish[i].Where);
            if (english[i].Text != spanish[i].Text)
            {
                continue;
            }

            string rest = english[i].Text;
            foreach (string name in fixtures.Concat(SameInBoth).Concat(UiLanguage.Supported.Select(language => language.Name)))
            {
                rest = rest.Replace(name, " ", StringComparison.OrdinalIgnoreCase);
            }

            // What is left of the key's own name ("A♭ major" is "La♭ mayor" in Spanish, so it never stays) and of a code ("Am", "8A") has
            // no word in it.
            if (ThreeLetters().IsMatch(rest))
            {
                same.Add($"{english[i].Where}: '{english[i].Text}'");
            }
        }

        return same;
    }


    [Fact]
    public void Settings_ChangedToSpanish_SaysEverythingInSpanish_AndGoingBackIsTheEnglishItWas()
    {
        using var window = new SettingsWindow(new TraySettings(), startWithWindows: false, (_, _) => null, windowsLanguage: () => UiLanguage.English);
        (string, string)[] english = [.. TextWalk.Of(window)];
        double height = window.Height;

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            window.ApplyText();

            Assert.Empty(SameButShouldNotBe(english, [.. TextWalk.Of(window)], PlainEnglish.Fixtures()));
            Assert.Equal("Configuración de TrayKey", window.Text);
            Assert.True(window.Height <= window.WorkingArea.Height, "Settings still fits the working area (it scrolls when it cannot)");
        }

        using (LanguageScope.Use(UiLanguage.English))
        {
            window.ApplyText();

            Assert.Equal(english, TextWalk.Of(window).ToArray());
            Assert.Equal(height, window.Height);
        }
    }

    public static TheoryData<bool, bool, bool> WelcomeShapes() => new()
    {
        { true, true, true },
        { false, false, false },
        { true, false, true },
    };

    [Theory]
    [MemberData(nameof(WelcomeShapes))]
    public void TheWelcome_ChangedToSpanish_SaysEverythingInSpanish_OnEveryPage_AndGoingBackIsTheEnglishItWas(bool model, bool panelHotkey,
        bool copyHotkey)
    {
        var facts = new WelcomeFacts(
            model,
            panelHotkey ? new Hotkey(HotkeyModifiers.Windows | HotkeyModifiers.Shift, Keys.K) : null,
            copyHotkey ? new Hotkey(HotkeyModifiers.Control | HotkeyModifiers.Alt, Keys.C) : null);
        using var window = new WelcomeWindow(facts, new TraySettings(), startWithWindows: false, openTaskbarSettings: () => false);
        (string, string)[] english = [.. TextWalk.Of(window)];

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            window.ApplyText();

            Assert.Empty(SameButShouldNotBe(english, [.. TextWalk.Of(window)], PlainEnglish.Fixtures()));
            Assert.Equal("Te damos la bienvenida a TrayKey", window.Text);
        }

        using (LanguageScope.Use(UiLanguage.English))
        {
            window.ApplyText();

            Assert.Equal(english, TextWalk.Of(window).ToArray());
        }
    }

    [Fact]
    public void TheUpdateWindow_ChangedToSpanish_SaysEverythingInSpanish_AtEveryStage_AndGoingBackIsTheEnglishItWas()
    {
        // No release notes: they are the release's own words, in the language the release was written in.
        ReleaseInfo release = UpdateWindowTests.Release(notes: string.Empty);
        Action<UpdateWindow>[] stages =
        [
            window => window.ShowOffer(release, installable: true),
            window => window.ShowOffer(release, installable: false),
            window => window.ShowDownloading(new DownloadProgress(10_000_000, 52_788_881)),
            window => window.ShowVerifying(),
            window => window.ShowClosing(),
            window => window.ShowFailed(UpdateFailure.DownloadStopped, release),
            window => window.ShowFailed(UpdateFailure.ChecksumFailed, release),
            window => window.ShowFailed(UpdateFailure.SetupNotStarted, release),
        ];
        foreach (Action<UpdateWindow> stage in stages)
        {
            using var window = new UpdateWindow("1.0.1");
            using (LanguageScope.Use(UiLanguage.English))
            {
                stage(window);
            }

            (string, string)[] english = [.. TextWalk.Of(window)];

            using (LanguageScope.Use(UiLanguage.Spanish))
            {
                window.ApplyText();

                Assert.Empty(SameButShouldNotBe(english, [.. TextWalk.Of(window)], PlainEnglish.Fixtures()));
                Assert.Equal("Actualizar TrayKey", window.Text);
            }

            using (LanguageScope.Use(UiLanguage.English))
            {
                window.ApplyText();

                Assert.Equal(english, TextWalk.Of(window).ToArray());
            }
        }
    }

    [Fact]
    public void ThePanel_ChangedToSpanish_SaysEverythingInSpanish_InEveryState_AndItsTitleNamesTheKeyInSpanish()
    {
        foreach ((string name, PanelState englishState) in SnapshotRunner.States())
        {
            using InfoPanel panel = OffScreen.Panel();
            panel.ShowState(englishState);
            panel.LayOutPending();
            (string, string)[] english = [.. TextWalk.Of(panel, panel.ToolTipOf)];

            using (LanguageScope.Use(UiLanguage.Spanish))
            {
                panel.ApplyText();
                panel.ShowState(SnapshotRunner.States().Single(pair => pair.Name == name).State);
                panel.LayOutPending();

                Assert.Empty(SameButShouldNotBe(english, [.. TextWalk.Of(panel, panel.ToolTipOf)], PlainEnglish.Fixtures()));
            }

            using (LanguageScope.Use(UiLanguage.English))
            {
                panel.ApplyText();
                panel.ShowState(englishState);
                panel.LayOutPending();

                Assert.Equal(english, TextWalk.Of(panel, panel.ToolTipOf).ToArray());
            }
        }
    }

    [Fact]
    public void TheTrayMenu_ChangedToSpanish_SaysEverythingInSpanish_AndGoingBackIsTheEnglishItWas()
    {
        var none = new TrayMenuActions(
            () => { }, () => { }, () => { }, _ => { }, () => Task.CompletedTask, () => Task.CompletedTask,
            _ => [], (_, _) => { }, () => { }, () => { }, () => { }, () => { },
            () => { }, () => { }, () => Task.CompletedTask);
        using var menu = new TrayContextMenu(none, keyModelMissing: true, new TraySettings(), startsWithWindows: false);
        // the first line says what is playing: a reading sets it, and the app sets it again, so it is not the menu's own
        menu.Summary.Text = "x";
        (string, string)[] english = [.. TextWalk.Of(menu.Menu.Items)];

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            menu.ApplyText(paused: false);

            (string Where, string Text)[] spanish = [.. TextWalk.Of(menu.Menu.Items)];
            Assert.Empty(SameButShouldNotBe(english, spanish, []));
            Assert.Contains(spanish, text => text.Text == "Pausar la escucha");
            Assert.Contains(spanish, text => text.Text == "Automático (40-240)");
        }

        using (LanguageScope.Use(UiLanguage.English))
        {
            menu.ApplyText(paused: false);

            Assert.Equal(english, TextWalk.Of(menu.Menu.Items).ToArray());
        }
    }
}

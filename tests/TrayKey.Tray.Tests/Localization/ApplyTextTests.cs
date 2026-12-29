// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tray.Tests;

/// <summary>
/// A change of language reaches every word of a window that is already open: each window is built in English, the pseudo-locale
/// is applied, <c>ApplyText()</c> is called, and then the walk for words that were never moved looks again. A word set once in a constructor, or by a
/// control that is not told, is still English then.
/// </summary>
[Collection(WindowsCollection.Name)]
public sealed class ApplyTextTests
{
    [Fact]
    public void Settings_BuiltInEnglish_HasNoEnglishLeft_OnceTheLanguageChangesAndItIsTold()
    {
        using var window = new SettingsWindow(
            new TraySettings { PanelHotkey = TraySettings.DefaultPanelHotkey, CopyHotkey = null }, startWithWindows: false, (_, _) => null);

        using (LanguageScope.Use(UiLanguage.Pseudo))
        {
            window.ApplyText();

            PlainEnglish.NoneLeft(TextWalk.Of(window), "Settings after a change of language");
        }

        using (LanguageScope.Use(UiLanguage.English))
        {
            window.ApplyText();

            Assert.Equal("TrayKey settings", window.Text);
            Assert.Contains(TextWalk.Of(window), text => text.Text == "Win+Shift+K");
            Assert.Contains(TextWalk.Of(window), text => text.Text == "Not set");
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
    public void TheWelcome_BuiltInEnglish_HasNoEnglishLeft_OnceTheLanguageChangesAndItIsTold(bool model, bool panelHotkey, bool copyHotkey)
    {
        var facts = new WelcomeFacts(
            model,
            panelHotkey ? new Hotkey(HotkeyModifiers.Windows | HotkeyModifiers.Shift, Keys.K) : null,
            copyHotkey ? new Hotkey(HotkeyModifiers.Control | HotkeyModifiers.Alt, Keys.C) : null);
        using var window = new WelcomeWindow(facts, new TraySettings(), startWithWindows: false, openTaskbarSettings: () => false);

        using (LanguageScope.Use(UiLanguage.Pseudo))
        {
            window.ApplyText();

            PlainEnglish.NoneLeft(TextWalk.Of(window), "the welcome after a change of language");
        }
    }

    [Fact]
    public void TheWelcome_ASavedRefusal_IsSaidAgainInTheNewLanguage()
    {
        using var window = new WelcomeWindow(new WelcomeFacts(true, null, null), new TraySettings(), startWithWindows: false,
            openTaskbarSettings: () => false)
        {
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000),
            ShowInTaskbar = false,
            Opacity = 0,
        };
        window.Show();      // a button that is not shown cannot be clicked
        window.GoTo(1);
        Control problem = TextWalk.Descendants(window).Single(control => control.Name == "TaskbarProblem");
        Button open = TextWalk.Descendants(window).OfType<Button>().Single(button => button.Text == "Open taskbar settings");
        open.PerformClick();
        Assert.StartsWith("Windows would not open", problem.Text, StringComparison.Ordinal);

        using (LanguageScope.Use(UiLanguage.Pseudo))
        {
            window.ApplyText();

            Assert.StartsWith("[", problem.Text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ThePanel_BuiltInEnglish_InEveryState_HasNoEnglishLeft_OnceTheLanguageChangesAndItIsTold()
    {
        foreach ((string name, PanelState state) in SnapshotRunner.States())
        {
            using InfoPanel panel = OffScreen.Panel();
            panel.ShowState(state);
            panel.LayOutPending();

            using (LanguageScope.Use(UiLanguage.Pseudo))
            {
                panel.ApplyText();

                // What the app does next: it builds the panel's state again (a notice is made from words, so it is made again) and shows it.
                panel.ShowState(SnapshotRunner.States().Single(pair => pair.Name == name).State);
                panel.LayOutPending();

                PlainEnglish.NoneLeft(TextWalk.Of(panel, panel.ToolTipOf), $"the panel, state '{name}', after a change of language");
            }
        }
    }

    [Fact]
    public void ThePinTip_FollowsTheLanguage_WhilePinned()
    {
        using InfoPanel panel = OffScreen.Panel();
        panel.Pinned = true;
        PinButton pin = TextWalk.Descendants(panel).OfType<PinButton>().Single();
        Assert.Equal("Stop keeping on top", panel.ToolTipOf(pin));

        using (LanguageScope.Use(UiLanguage.Pseudo))
        {
            panel.ApplyText();

            Assert.StartsWith("[", panel.ToolTipOf(pin), StringComparison.Ordinal);
            Assert.StartsWith("[", pin.AccessibleName, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheTrayMenu_BuiltInEnglish_HasNoEnglishLeft_OnceTheLanguageChangesAndItIsTold_PausedOrNot()
    {
        var none = new TrayMenuActions(
            () => { }, () => { }, () => { }, _ => { }, () => Task.CompletedTask, () => Task.CompletedTask,
            _ => [], (_, _) => { }, () => { }, () => { }, () => { }, () => { },
            () => { }, () => { }, () => Task.CompletedTask);
        using var menu = new TrayContextMenu(none, keyModelMissing: true, new TraySettings(), startsWithWindows: false);

        foreach (bool paused in new[] { false, true })
        {
            using (LanguageScope.Use(UiLanguage.Pseudo))
            {
                menu.ApplyText(paused);
                // the first line says what is playing: the app sets it with each reading, so it is not the menu's own
                menu.Summary.Text = string.Empty;

                PlainEnglish.NoneLeft(TextWalk.Of(menu.Menu.Items), $"the tray menu, paused {paused}");
            }

            using (LanguageScope.Use(UiLanguage.English))
            {
                menu.ApplyText(paused);

                Assert.Equal(paused ? "Resume listening" : "Pause listening", menu.Pause.Text);
            }
        }
    }

    [Fact]
    public void TheCaptureProblems_AreSaidInTheLanguageAskedForAtTheTime()
    {
        using (LanguageScope.Use(UiLanguage.English))
        {
            Assert.Equal("No usable output device.", DisplayText.ProblemText(CaptureProblem.NoUsableDevice));
        }

        using (LanguageScope.Use(UiLanguage.Pseudo))
        {
            Assert.StartsWith("[", DisplayText.ProblemText(CaptureProblem.NoUsableDevice), StringComparison.Ordinal);
        }
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tray.Tests;

/// <summary>
/// With the pseudo-locale applied (every letter of every word the app owns is accented, bracketed and padded), any run of three plain letters
/// that is left is a word that never moved to the resources, or one a method put together in English. They look at
/// everything a person can meet: every state of the panel, Settings, the four pages of the welcome in each of its shapes, the tray menu and the
/// tooltip. The compiler's analyzer (CA1303) sees only a literal given to a text property, and cannot see a word a method returns; this can.
/// </summary>
[Collection(WindowsCollection.Name)]
public sealed class NoPlainEnglishTests
{
    [Fact]
    public void ThePanel_InEveryState_PinnedOrNot_HasNoPlainEnglish()
    {
        using (LanguageScope.Use(UiLanguage.Pseudo))
        {
            foreach (bool pinned in new[] { false, true })
            {
                foreach ((string name, PanelState state) in SnapshotRunner.States())
                {
                    using InfoPanel panel = OffScreen.Panel(pinned);
                    panel.ShowState(state);
                    panel.LayOutPending();

                    PlainEnglish.NoneLeft(TextWalk.Of(panel, panel.ToolTipOf), $"the panel, state '{name}', pinned {pinned}");
                }
            }
        }
    }

    [Fact]
    public void Settings_HasNoPlainEnglish()
    {
        using (LanguageScope.Use(UiLanguage.Pseudo))
        {
            using var window = new SettingsWindow(new TraySettings(), startWithWindows: false, (_, _) => null);

            PlainEnglish.NoneLeft(TextWalk.Of(window), "Settings");
        }
    }

    public static TheoryData<bool, bool, bool> WelcomeShapes() => new()
    {
        { true, true, true },       // everything in place, both shortcuts held
        { false, false, false },    // no key model, no shortcuts: the links to Settings
        { true, false, true },      // the panel shortcut was refused, the copy shortcut is held
    };

    [Theory]
    [MemberData(nameof(WelcomeShapes))]
    public void TheWelcome_OnEveryPage_HasNoPlainEnglish(bool model, bool panelHotkey, bool copyHotkey)
    {
        using (LanguageScope.Use(UiLanguage.Pseudo))
        {
            var facts = new WelcomeFacts(
                model,
                panelHotkey ? new Hotkey(HotkeyModifiers.Windows | HotkeyModifiers.Shift, Keys.K) : null,
                copyHotkey ? new Hotkey(HotkeyModifiers.Control | HotkeyModifiers.Alt, Keys.C) : null);
            using var window = new WelcomeWindow(facts, new TraySettings(), startWithWindows: false);

            PlainEnglish.NoneLeft(TextWalk.Of(window), $"the welcome, model {model}, panel shortcut {panelHotkey}, copy shortcut {copyHotkey}");
        }
    }

    [Fact]
    public void TheTrayMenu_HasNoPlainEnglish_WhetherListeningOrPaused_WithOrWithoutTheModel()
    {
        using (LanguageScope.Use(UiLanguage.Pseudo))
        {
            foreach (bool modelMissing in new[] { false, true })
            {
                var none = new TrayMenuActions(
                    () => { }, () => { }, () => { }, _ => { }, () => Task.CompletedTask, () => Task.CompletedTask,
                    _ => [], (_, _) => { }, () => { }, () => { }, () => { },
                    () => { }, () => { }, () => { }, () => Task.CompletedTask);
                using var menu = new TrayContextMenu(none, modelMissing, new TraySettings(), startsWithWindows: false);
                foreach (bool paused in new[] { false, true })
                {
                    menu.ApplyText(paused);

                    PlainEnglish.NoneLeft(TextWalk.Of(menu.Menu.Items), $"the tray menu, model missing {modelMissing}, paused {paused}");
                }
            }
        }
    }

    [Fact]
    public void TheTooltip_InEveryState_HasNoPlainEnglish()
    {
        using (LanguageScope.Use(UiLanguage.Pseudo))
        {
            List<(string, string)> texts = [];
            ListeningReading Reading(ListeningState state) =>
                new(state, new KeyEstimate(new MusicalKey(9, KeyMode.Minor), 0.9, 0.95, IsSettled: true, EvidenceSeconds: 15), KeyRaw: null,
                    new TempoEstimate(128, 0.9, IsSettled: true, EvidenceSeconds: 15), TempoRaw: null, WindowSeconds: 15, LevelDb: -20,
                    TimeSpan.Zero, TimeSpan.Zero, StartedNewSegment: false, TimeSpan.FromSeconds(2.5));

            foreach (KeyDetectionMode mode in Enum.GetValues<KeyDetectionMode>())
            {
                foreach (CaptureProblem problem in Enum.GetValues<CaptureProblem>())
                {
                    var capture = new CaptureStatus(IsCapturing: problem == CaptureProblem.None, DeviceName: "Speakers", problem);
                    texts.Add(($"tooltip, mode {mode}, problem {problem}, paused", DisplayText.Tooltip(null, capture, paused: true, mode,
                        KeyNotationStyle.Camelot)));
                    texts.Add(($"tooltip, mode {mode}, problem {problem}", DisplayText.Tooltip(null, capture, paused: false, mode,
                        KeyNotationStyle.Camelot)));
                    texts.Add(($"tooltip, mode {mode}, problem {problem}, idle", DisplayText.Tooltip(Reading(ListeningState.Idle), capture,
                        paused: false, mode, KeyNotationStyle.Camelot)));
                    texts.Add(($"tooltip, mode {mode}, problem {problem}, buffering", DisplayText.Tooltip(Reading(ListeningState.Buffering),
                        capture, paused: false, mode, KeyNotationStyle.Camelot)));
                    texts.Add(($"tooltip, mode {mode}, problem {problem}, listening", DisplayText.Tooltip(Reading(ListeningState.Listening),
                        capture, paused: false, mode, KeyNotationStyle.Musical)));
                    texts.Add(($"tooltip, mode {mode}, problem {problem}, a player heard by no one", DisplayText.Tooltip(null, capture,
                        paused: false, mode, KeyNotationStyle.Camelot, new NowPlaying("Strobe", "deadmau5", "Spotify"))));
                }
            }

            PlainEnglish.NoneLeft(texts, "the tray icon's tooltip");
        }
    }

    [Fact]
    public void TheShortcutTexts_HaveNoPlainEnglish()
    {
        using (LanguageScope.Use(UiLanguage.Pseudo))
        {
            List<(string, string)> texts =
            [
                ("rest", SettingsHotkeyText.Rest),
                ("recording", SettingsHotkeyText.Recording),
            ];
            var panel = new Hotkey(HotkeyModifiers.Windows | HotkeyModifiers.Shift, Keys.K);
            foreach (HotkeyAction action in Enum.GetValues<HotkeyAction>())
            {
                texts.Add(($"saved, {action}", SettingsHotkeyText.Saved(panel, action)));
                texts.Add(($"removed, {action}", SettingsHotkeyText.Removed(action)));
            }

            foreach (Keys key in new[] { Keys.Space, Keys.Insert, Keys.Delete, Keys.Home, Keys.End, Keys.PageUp, Keys.PageDown, Keys.Up,
                Keys.Down, Keys.Left, Keys.Right })
            {
                texts.Add(($"key {key}", HotkeyText.Display(new Hotkey(HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Windows
                    | HotkeyModifiers.Shift, key))));
            }

            using var manager = new HotkeyManager();
            texts.Add(("refused, no modifier", manager.Set(HotkeyAction.TogglePanel, new Hotkey(HotkeyModifiers.Shift, Keys.K)) ?? string.Empty));

            PlainEnglish.NoneLeft(texts, "the shortcut sentences and key names");
        }
    }

    [Fact]
    public void ThePseudoLocale_ReallyReachesThePanel_SoAPassIsNotAnEmptyWalk()
    {
        using (LanguageScope.Use(UiLanguage.Pseudo))
        {
            using InfoPanel panel = OffScreen.Panel();
            panel.ShowState(new PanelState { Capture = new CaptureStatus(true, "Speakers", CaptureProblem.None) });
            panel.LayOutPending();

            (string Where, string Text)[] texts = [.. TextWalk.Of(panel, panel.ToolTipOf)];

            Assert.True(texts.Length > 15, $"only {texts.Length} texts were found on the panel");
            Assert.Contains(texts, text => text.Text.StartsWith('[') && text.Text.EndsWith(']'));      // an entry of the pseudo-locale, bracketed
            Assert.Contains(texts, text => text.Where.Contains("ToolTip", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void TheCheck_SeesAWordThatWasNeverMoved()
    {
        // Proof that the walk is not blind: plain English in a control is found, and a fixture name, the app's name and a key name are not.
        using (LanguageScope.Use(UiLanguage.Pseudo))
        {
            using var label = new Label { Text = "Nothing playing" };
            using var allowed = new Label { Text = "TrayKey, Strobe, B♭ minor, 128 BPM" };

            Assert.ThrowsAny<Exception>(() => PlainEnglish.NoneLeft(TextWalk.Of(label), "a label"));
            PlainEnglish.NoneLeft(TextWalk.Of(allowed), "the app's own names");
        }
    }
}

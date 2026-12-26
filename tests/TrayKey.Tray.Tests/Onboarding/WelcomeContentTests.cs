// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Reflection;
using System.Text.RegularExpressions;

namespace TrayKey.Tray.Tests;

/// <summary>What the welcome says: the words, written once and checked like <see cref="PanelNotices"/>.</summary>
public partial class WelcomeContentTests
{
    private static readonly Hotkey PanelKey = TraySettings.DefaultPanelHotkey;
    private static readonly Hotkey CopyKey = new(HotkeyModifiers.Control | HotkeyModifiers.Alt, Keys.C);

    private static WelcomeContent With(bool model = true, bool panelHotkey = true, bool copyHotkey = false) =>
        WelcomeContent.For(new WelcomeFacts(model, panelHotkey ? PanelKey : null, copyHotkey ? CopyKey : null));

    public static TheoryData<bool, bool, bool> EveryCombination()
    {
        var data = new TheoryData<bool, bool, bool>();
        foreach (bool model in new[] { true, false })
        {
            foreach (bool panel in new[] { true, false })
            {
                foreach (bool copy in new[] { true, false })
                {
                    data.Add(model, panel, copy);
                }
            }
        }

        return data;
    }

    [Fact]
    public void TheWelcome_HasFourPages_EachWithAHeadline()
    {
        WelcomeContent content = With();

        Assert.Equal(WelcomeContent.PageCount, content.Headlines.Count);
        Assert.Equal(4, WelcomeContent.PageCount);
        Assert.All(content.Headlines, headline => Assert.False(string.IsNullOrWhiteSpace(headline)));
        Assert.Equal("Welcome to TrayKey", WelcomeContent.Title);
    }

    [Fact]
    public void ThePanelsHotkey_IsNamedWhenWindowsHoldsOne_ItIsGiven()
    {
        WelcomeContent content = With(panelHotkey: true);

        Assert.Equal("Press Win+Shift+K to show or hide the panel from any app. Try it now.", content.TryIt);
        Assert.Equal("That's the panel. Press Win+Shift+K again to hide it.", content.TriedIt);
        Assert.Contains(content.Shortcuts, row => row is { How: "Win+Shift+K", What: "Show or hide the panel" });
        Assert.Null(content.ChooseAShortcut);
    }

    [Fact]
    public void ThePanelsHotkey_IsNeverPromised_WhenNoneIsHeld()
    {
        // Removed, or another program has it: the welcome must not describe a shortcut that does nothing (as the panel's old welcome did not).
        WelcomeContent content = With(panelHotkey: false);

        Assert.Equal("Click the TrayKey icon to show the panel. Try it now.", content.TryIt);
        Assert.Equal("That's the panel. Press Esc to hide it.", content.TriedIt);
        Assert.DoesNotContain(content.Shortcuts, row => row.How.Contains("Win", StringComparison.Ordinal));
        Assert.DoesNotContain("Press Win", string.Join(" ", AllText(content)), StringComparison.Ordinal);
        Assert.NotNull(content.ChooseAShortcut);
        Assert.Equal("To show it from the keyboard, choose a shortcut in Settings.", content.ChooseAShortcut.Text);
        Assert.Equal("Settings", content.ChooseAShortcut.Link);
        Assert.Contains("Settings", content.ChooseAShortcut.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void WhateverHotkeyWindowsHolds_IsTheOneNamed_NotAlwaysTheDefault()
    {
        WelcomeContent content = WelcomeContent.For(new WelcomeFacts(true, new Hotkey(HotkeyModifiers.Control | HotkeyModifiers.Alt, Keys.J), null));

        Assert.StartsWith("Press Ctrl+Alt+J to show or hide the panel", content.TryIt, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCopyHotkey_IsNamedWhenSet_AndOtherwiseTheRowOffersSettings()
    {
        ShortcutRow set = With(copyHotkey: true).Shortcuts[^1];
        ShortcutRow unset = With(copyHotkey: false).Shortcuts[^1];

        Assert.Equal(new ShortcutRow("Ctrl+Alt+C", "Copy the key and BPM", null), set);
        Assert.Equal("Not set", unset.How);
        Assert.Equal("Copy the key and BPM. Choose one in Settings.", unset.What);
        Assert.Equal("Settings", unset.Link);
    }

    [Fact]
    public void TheShortcutTable_HasTheMouseRowsAlways_AndLeavesOutWhatThePanelShowsItself()
    {
        string table = string.Join("\n", With().Shortcuts.Select(row => $"{row.How} | {row.What}"));

        Assert.Contains("Click the icon | Show the panel", table, StringComparison.Ordinal);
        Assert.Contains("Right-click the icon | Open the menu", table, StringComparison.Ordinal);
        Assert.Contains("Click a recent track | Copy its key and BPM", table, StringComparison.Ordinal);
        Assert.DoesNotContain("Esc", table, StringComparison.Ordinal);       // the panel's own conventions are not explained (F1)
    }

    [Fact]
    public void AMissingKeyModel_IsSaidOnThePageThatShowsTheKey_AndNotWhenItIsInPlace()
    {
        Assert.Null(With(model: true).ModelMissing);

        string? line = With(model: false).ModelMissing;

        Assert.Equal("The key model is missing, so keys come from a simpler method that is right less often. The panel says how to restore it.",
            line);
    }

    [Fact]
    public void ThePrivacyLine_PromisesThatNothingLeaves_OnlyWithoutTheUpdateChecker()
    {
        WelcomeContent without = With();
        WelcomeContent with = WelcomeContent.For(new WelcomeFacts(true, PanelKey, null, ChecksForUpdates: true));

        Assert.Equal("No account, no cloud: nothing leaves this PC.", without.Privacy);
        Assert.Equal("No account: your audio stays here. Only updates use the network.", with.Privacy);
    }

    [Fact]
    public void TheLongestFirstPage_WithTheUpdateChecker_StaysUnderSixtyWords()
    {
        WelcomeContent content = WelcomeContent.For(new WelcomeFacts(false, null, null, ChecksForUpdates: true));

        Assert.All(PageBodies(content), body => Assert.True(Words(body) < 60, $"a page body is {Words(body)} words: {body}"));
    }

    [Fact]
    public void TheChoices_UseSettingsOwnWords_NotACopyThatCouldDrift()
    {
        WelcomeContent content = With();

        Assert.Equal("Start with Windows", WelcomeContent.StartWithWindows);
        Assert.Equal(
            ["Musical names (A minor is Am)", "Camelot wheel (A minor is 8A)", "Open Key (A minor is 1m)"],
            NotationChoices.All.Select(choice => choice.Text));
        Assert.Equal(
            [TrayKey.Core.Music.KeyNotationStyle.Musical, TrayKey.Core.Music.KeyNotationStyle.Camelot,
                TrayKey.Core.Music.KeyNotationStyle.OpenKey],
            NotationChoices.All.Select(choice => choice.Style));
    }

    [Theory]
    [MemberData(nameof(EveryCombination))]
    public void NothingTheWelcomeSays_HasAnExclamationMark_OrAModelThatIsNotTheKeyModel(bool model, bool panelHotkey, bool copyHotkey)
    {
        foreach (string text in AllText(With(model, panelHotkey, copyHotkey)))
        {
            Assert.DoesNotContain('!', text);
            foreach (Match match in ModelWord().Matches(text))
            {
                Assert.True(
                    match.Index >= 4 && text.AsSpan(match.Index - 4, 4).SequenceEqual("key "),
                    $"\"{text}\" says model, not key model");
            }
        }
    }

    [Theory]
    [MemberData(nameof(EveryCombination))]
    public void EveryHeadline_FitsInSixWords_AndEveryPageStaysUnderSixtyWords(bool model, bool panelHotkey, bool copyHotkey)
    {
        // People read three to five words of a tip (F5): the headline carries the point alone, and the body stays short (F6).
        WelcomeContent content = With(model, panelHotkey, copyHotkey);

        Assert.All(content.Headlines, headline => Assert.True(Words(headline) <= 6, $"\"{headline}\" is over six words"));
        Assert.All(PageBodies(content), body => Assert.True(Words(body) < 60, $"a page body is {Words(body)} words: {body}"));
    }

    [Theory]
    [MemberData(nameof(EveryCombination))]
    public void NoWordIsInTitleCase_ButNamesOfThingsAndKeys(bool model, bool panelHotkey, bool copyHotkey)
    {
        string[] proper = ["TrayKey", "Am", "Windows", "Settings", "Taskbar", "Personalization", "Camelot", "Open", "Key", "Musical", "BPM",
            "PC", "Win", "Ctrl", "Alt", "Shift", "Esc"];

        foreach (string text in AllText(With(model, panelHotkey, copyHotkey)))
        {
            foreach (string sentence in text.Split(['.', ':'], StringSplitOptions.RemoveEmptyEntries))
            {
                string[] words = sentence.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                foreach (string word in words.Skip(1))
                {
                    string bare = word.Trim('(', ')', ',', '.', '\'');
                    bool capitalised = bare.Length > 0 && char.IsUpper(bare[0]);
                    bool allowed = proper.Contains(bare) || bare.Any(char.IsDigit) || bare.Contains('+') || bare.All(char.IsUpper)
                        || bare.Length == 1;
                    Assert.True(!capitalised || allowed, $"\"{bare}\" in \"{text}\" is in title case");
                }
            }
        }
    }

    /// <summary>Every string the welcome can say: its constants, read by reflection so a new one cannot escape the lint, and what depends
    /// on the facts.</summary>
    private static IEnumerable<string> AllText(WelcomeContent content) =>
        typeof(WelcomeContent).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .Concat(content.Headlines)
            .Concat(new[] { content.ModelMissing, content.TryIt, content.TriedIt, content.ChooseAShortcut?.Text }.OfType<string>())
            .Concat(content.Shortcuts.SelectMany(row => new[] { row.How, row.What }))
            .Concat(NotationChoices.All.Select(choice => choice.Text));

    /// <summary>What each page says in running text: the shortcut table and the choices are not counted.</summary>
    private static IEnumerable<string> PageBodies(WelcomeContent content) =>
    [
        string.Join(" ", new[] { WelcomeContent.Intro, content.Privacy, content.ModelMissing }.OfType<string>()),
        WelcomeContent.TrayBody + " " + WelcomeContent.TrayHint,
        string.Join(" ", new[] { content.TryIt, content.TriedIt, content.ChooseAShortcut?.Text }.OfType<string>()),
        WelcomeContent.ChoicesNote,
    ];

    private static int Words(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

    [GeneratedRegex(@"\bmodel\b", RegexOptions.IgnoreCase)]
    private static partial Regex ModelWord();
}

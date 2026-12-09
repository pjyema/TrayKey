// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>
/// A hotkey as shown: in English it is exactly what the file holds, in another language its modifiers and named keys are
/// that language's, and the file never changes with the language.
/// </summary>
public class HotkeyTextTests
{
    // The modifiers are passed as their MOD_* values (Alt 1, Ctrl 2, Shift 4, Win 8): the enum is internal and a public test class cannot
    // show it in a signature.
    public static TheoryData<uint, Keys, string> English() => new()
    {
        { 8 | 4, Keys.K, "Win+Shift+K" },
        { 2 | 1, Keys.F9, "Ctrl+Alt+F9" },
        { 8 | 2 | 1 | 4, Keys.D5, "Win+Ctrl+Alt+Shift+5" },
        { 2, Keys.Space, "Ctrl+Space" },
        { 1, Keys.PageDown, "Alt+PageDown" },
        { 8, Keys.Left, "Win+Left" },
    };

    [Theory]
    [MemberData(nameof(English))]
    public void InEnglish_WhatIsShown_IsWhatTheFileHolds(uint modifiers, Keys key, string expected)
    {
        var hotkey = new Hotkey((HotkeyModifiers)modifiers, key);

        using (LanguageScope.Use(UiLanguage.English))
        {
            Assert.Equal(expected, HotkeyText.Display(hotkey));
            Assert.Equal(expected, hotkey.ToString());
        }
    }

    [Theory]
    [MemberData(nameof(English))]
    public void InAnotherLanguage_TheFileTextIsUnchanged_WhateverIsShown(uint modifiers, Keys key, string expected)
    {
        var hotkey = new Hotkey((HotkeyModifiers)modifiers, key);

        using (LanguageScope.Use(UiLanguage.Pseudo))
        {
            Assert.Equal(expected, hotkey.ToString());
            Assert.True(Hotkey.TryParse(hotkey.ToString(), out Hotkey read));
            Assert.Equal(hotkey, read);
            Assert.NotEqual(expected, HotkeyText.Display(hotkey));
        }
    }

    [Fact]
    public void ALetterADigitAndAFunctionKey_AreShownAsTheyAre_InAnyLanguage()
    {
        using (LanguageScope.Use(UiLanguage.Pseudo))
        {
            Assert.EndsWith("+K", HotkeyText.Display(new Hotkey(HotkeyModifiers.Control, Keys.K)), StringComparison.Ordinal);
            Assert.EndsWith("+7", HotkeyText.Display(new Hotkey(HotkeyModifiers.Control, Keys.D7)), StringComparison.Ordinal);
            Assert.EndsWith("+F12", HotkeyText.Display(new Hotkey(HotkeyModifiers.Control, Keys.F12)), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheModifiersAlone_AreInTheFixedOrder_WithTheirJoiningPlus()
    {
        using (LanguageScope.Use(UiLanguage.English))
        {
            Assert.Equal("Win+Ctrl+", HotkeyText.Prefix(HotkeyModifiers.Windows | HotkeyModifiers.Control));
            Assert.Equal("Alt+Shift+", HotkeyText.Prefix(HotkeyModifiers.Shift | HotkeyModifiers.Alt));
            Assert.Equal(string.Empty, HotkeyText.Prefix(HotkeyModifiers.None));
        }
    }

    [Fact]
    public void ASettingsFile_StillHoldsTheEnglishNames_WhileTheAppIsInAnotherLanguage()
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("traykey-hotkeytext-");
        try
        {
            string path = Path.Combine(directory.FullName, "settings.json");
            using (LanguageScope.Use(UiLanguage.Pseudo))
            {
                new SettingsStore(path).Save(new TraySettings { PanelHotkey = new Hotkey(HotkeyModifiers.Windows | HotkeyModifiers.Shift, Keys.K) });
            }

            Assert.Contains("\"PanelHotkey\": \"Win+Shift+K\"", File.ReadAllText(path));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void TheSettingsSentences_NameTheShortcutAsShown_AndWhatItDoes()
    {
        using (LanguageScope.Use(UiLanguage.English))
        {
            var hotkey = new Hotkey(HotkeyModifiers.Windows | HotkeyModifiers.Shift, Keys.K);

            Assert.Equal("Saved. Win+Shift+K now shows or hides the panel from any app.", SettingsHotkeyText.Saved(hotkey, HotkeyAction.TogglePanel));
            Assert.Equal("Saved. Win+Shift+K now copies the key and BPM from any app.", SettingsHotkeyText.Saved(hotkey, HotkeyAction.CopyKeyAndBpm));
            Assert.Equal("Removed. There is no shortcut to show or hide the panel now.", SettingsHotkeyText.Removed(HotkeyAction.TogglePanel));
            Assert.Equal("Removed. There is no shortcut to copy the key and BPM now.", SettingsHotkeyText.Removed(HotkeyAction.CopyKeyAndBpm));
        }
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

public class HotkeyTests
{
    // The modifiers are passed as their MOD_* values (Alt 1, Ctrl 2, Shift 4, Win 8): the enum is internal and a
    // public test class cannot show it in a signature.
    [Theory]
    [InlineData("Ctrl+Alt+K", 2 | 1, Keys.K)]
    [InlineData("ctrl + alt + k", 2 | 1, Keys.K)]
    [InlineData("Control+Shift+9", 2 | 4, Keys.D9)]
    [InlineData("Win+F12", 8, Keys.F12)]
    [InlineData("Windows+Shift+Space", 8 | 4, Keys.Space)]
    [InlineData("Alt+PageUp", 1, Keys.PageUp)]
    [InlineData("Ctrl+F24", 2, Keys.F24)]
    public void AWrittenHotkey_IsRead(string text, uint modifiers, Keys key)
    {
        Assert.True(Hotkey.TryParse(text, out Hotkey hotkey));
        Assert.Equal(new Hotkey((HotkeyModifiers)modifiers, key), hotkey);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("K")]                    // no modifier: it would hijack the letter everywhere
    [InlineData("Shift+K")]              // Shift alone would take every capital
    [InlineData("Ctrl+Alt")]             // no key
    [InlineData("Ctrl+K+Alt")]           // a modifier after the key
    [InlineData("Ctrl+Ctrl+K")]          // the same modifier twice
    [InlineData("Ctrl+K+L")]             // two keys
    [InlineData("Ctrl+F25")]
    [InlineData("Ctrl+F0")]
    [InlineData("Ctrl+;")]               // punctuation sits in different places on different layouts
    [InlineData("Ctrl+Banana")]
    [InlineData("Ctrl+Alt+")]
    public void ACombinationThatIsNotUsable_IsRefused(string? text)
    {
        Assert.False(Hotkey.TryParse(text, out _));
    }

    [Fact]
    public void EveryPermittedKey_WithAModifier_WritesAndReadsBack()
    {
        var keys = new List<Keys>();
        keys.AddRange(Enumerable.Range((int)Keys.A, 26).Select(k => (Keys)k));
        keys.AddRange(Enumerable.Range((int)Keys.D0, 10).Select(k => (Keys)k));
        keys.AddRange(Enumerable.Range((int)Keys.F1, 24).Select(k => (Keys)k));
        keys.AddRange([Keys.Space, Keys.Insert, Keys.Delete, Keys.Home, Keys.End, Keys.PageUp, Keys.PageDown, Keys.Up, Keys.Down, Keys.Left,
            Keys.Right]);

        foreach (Keys key in keys)
        {
            foreach (HotkeyModifiers modifiers in new[]
            {
                HotkeyModifiers.Control, HotkeyModifiers.Alt, HotkeyModifiers.Windows,
                HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift | HotkeyModifiers.Windows,
            })
            {
                var hotkey = new Hotkey(modifiers, key);
                Assert.True(hotkey.IsUsable, hotkey.ToString());
                Assert.True(Hotkey.TryParse(hotkey.ToString(), out Hotkey read), $"'{hotkey}' was not read back");
                Assert.Equal(hotkey, read);
            }
        }
    }

    [Fact]
    public void TheModifiersAreWrittenInOneOrder_WhateverOrderTheyWereGivenIn()
    {
        Assert.True(Hotkey.TryParse("Win+Shift+Alt+Ctrl+Q", out Hotkey hotkey));

        Assert.Equal("Win+Ctrl+Alt+Shift+Q", hotkey.ToString());
    }

    [Fact]
    public void TheWindowsKey_IsWrittenFirst_AsWindowsAndPowerToysWriteIt()
    {
        var hotkey = new Hotkey(HotkeyModifiers.Windows | HotkeyModifiers.Shift, Keys.K);

        Assert.True(hotkey.IsUsable);
        Assert.Equal("Win+Shift+K", hotkey.ToString());
        Assert.True(Hotkey.TryParse("Win+Shift+K", out Hotkey read));
        Assert.Equal(hotkey, read);
    }

    [Theory]
    [InlineData("Ctrl+Alt+Shift+Win+Q")]      // the order earlier versions wrote: a settings file made then still reads
    [InlineData("Shift+Win+K")]
    public void ASettingsFileWrittenWithTheWindowsKeyLast_StillReads(string text)
    {
        Assert.True(Hotkey.TryParse(text, out Hotkey hotkey));
        Assert.True(hotkey.Modifiers.HasFlag(HotkeyModifiers.Windows));
    }

    [Theory]
    [InlineData(0, Keys.K, false)]
    [InlineData(4, Keys.K, false)]
    [InlineData(4, Keys.F5, false)]
    [InlineData(2, Keys.K, true)]
    [InlineData(1, Keys.OemSemicolon, false)]
    [InlineData(2, Keys.None, false)]
    [InlineData(2, Keys.ControlKey, false)]
    public void OnlyACombinationThatCannotGetInTheWayOfTyping_IsUsable(uint modifiers, Keys key, bool usable)
    {
        Assert.Equal(usable, new Hotkey((HotkeyModifiers)modifiers, key).IsUsable);
    }

    [Theory]
    [InlineData(0, "")]
    [InlineData(2, "Ctrl+")]
    [InlineData(2 | 1, "Ctrl+Alt+")]
    [InlineData(8 | 4, "Win+Shift+")]
    [InlineData(8 | 4 | 2 | 1, "Win+Ctrl+Alt+Shift+")]
    public void AHalfPressedCombination_IsShownAsItsModifiers(uint modifiers, string expected)
    {
        Assert.Equal(expected, Hotkey.Prefix((HotkeyModifiers)modifiers));
    }

    [Fact]
    public void TheModifierValues_AreTheOnesRegisterHotKeyTakes()
    {
        // MOD_ALT, MOD_CONTROL, MOD_SHIFT, MOD_WIN: passed straight to the API, so they must never be reordered.
        Assert.Equal(1u, (uint)HotkeyModifiers.Alt);
        Assert.Equal(2u, (uint)HotkeyModifiers.Control);
        Assert.Equal(4u, (uint)HotkeyModifiers.Shift);
        Assert.Equal(8u, (uint)HotkeyModifiers.Windows);
    }
}

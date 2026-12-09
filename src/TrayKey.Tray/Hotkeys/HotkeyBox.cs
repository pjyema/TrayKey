// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Platform;
using TrayKey.Tray.Preferences;

namespace TrayKey.Tray.Hotkeys;

/// <summary>A box you press a key combination into, the way Windows' own shortcut fields work: focus it, hold the keys, and it says what it heard;
/// Backspace or Delete on their own clear it. A read-only text box underneath, so it looks, themes and reads out like one. It says no to a
/// combination that could not be used and says why, so the window can show it. Tab still moves on and Esc still closes the window that
/// holds it: a person who cannot type a hotkey must be able to leave the box, and one pressing Esc to get out must not have wiped a hotkey
/// on the way. While it has focus it is
/// <see cref="Recording"/>: it says "Press the keys now…" instead of the shortcut it holds.</summary>
internal sealed class HotkeyBox : TextBox
{
    private const int VkLeftWindows = 0x5B;
    private const int VkRightWindows = 0x5C;

    private static string Empty => Strings.Hotkey_NotSet;

    internal static string Prompt => Strings.Hotkey_PressKeysNow;

    private Hotkey? value;

    public HotkeyBox()
    {
        ReadOnly = true;
        ShortcutsEnabled = false;      // no paste, no context menu: the only way in is the keys
        ApplyText();
    }

    /// <summary>The box's words in the language the app speaks now: what it holds ("Win+Shift+K", "Not set") unless it is waiting for
    /// keys, and what a screen reader says of how to use it.</summary>
    public void ApplyText()
    {
        AccessibleDescription = SettingsHotkeyText.Recording;
        if (!Recording)
        {
            Text = Shown;
        }
    }

    public event EventHandler? RecordingChanged;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Recording { get; private set; }

    public event EventHandler? ValueChanged;

    public event EventHandler<string>? Rejected;

    /// <summary>What the box holds. Setting it changes what is shown but is not a press: it raises nothing.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Hotkey? Value
    {
        get => value;
        set
        {
            this.value = value;
            Text = Shown;
        }
    }

    private string Shown => value is { } held ? HotkeyText.Display(held) : Empty;

    // Every key is a key to capture, except Tab, which moves on, and Esc on its own, which is the window's to close.
    protected override bool IsInputKey(Keys keyData) => Captures(keyData);

    /// <summary>Whether the box takes this key as the person's answer, rather than leaving it to the window.</summary>
    internal static bool Captures(Keys keyData) => (keyData & Keys.KeyCode) != Keys.Tab && keyData != Keys.Escape;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!Captures(e.KeyData))
        {
            base.OnKeyDown(e);      // Tab and Esc are the window's
            return;
        }

        Press(e);
    }

    internal void Press(KeyEventArgs e)
    {
        e.Handled = true;
        e.SuppressKeyPress = true;
        Keys key = e.KeyCode;
        HotkeyModifiers modifiers = ModifiersHeld(e);
        if (key is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin)
        {
            // Only the modifiers so far: show them, and that a key is still to come.
            Text = modifiers == HotkeyModifiers.None ? Prompt : HotkeyText.Prefix(modifiers) + "…";
            return;
        }

        if (modifiers == HotkeyModifiers.None && key is Keys.Back or Keys.Delete)
        {
            Value = null;
            ValueChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (!Hotkey.IsPermittedKey(key))
        {
            Rejected?.Invoke(this, Strings.Hotkey_KeyNotPermitted);
            Text = Shown;
            return;
        }

        var candidate = new Hotkey(modifiers, key);
        if (!candidate.IsUsable)
        {
            Rejected?.Invoke(this, Strings.Hotkey_NeedsModifier);
            Text = Shown;
            return;
        }

        Value = candidate;
        ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnKeyPress(KeyPressEventArgs e) => e.Handled = true;

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        StartRecording();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        StopRecording();
    }

    internal void StartRecording()
    {
        Recording = true;
        Text = Prompt;
        RecordingChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void StopRecording()
    {
        Recording = false;
        Text = Shown;
        RecordingChanged?.Invoke(this, EventArgs.Empty);
    }

    private static HotkeyModifiers ModifiersHeld(KeyEventArgs e)
    {
        HotkeyModifiers modifiers = HotkeyModifiers.None;
        if (e.Control)
        {
            modifiers |= HotkeyModifiers.Control;
        }

        if (e.Alt)
        {
            modifiers |= HotkeyModifiers.Alt;
        }

        if (e.Shift)
        {
            modifiers |= HotkeyModifiers.Shift;
        }

        // WinForms does not report the Windows key among a key event's modifiers.
        if (IsDown(VkLeftWindows) || IsDown(VkRightWindows))
        {
            modifiers |= HotkeyModifiers.Windows;
        }

        return modifiers;
    }

    private static bool IsDown(int virtualKey) => (User32.GetKeyState(virtualKey) & 0x8000) != 0;
}

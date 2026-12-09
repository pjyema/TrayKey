// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;
using System.Runtime.InteropServices;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Platform;

namespace TrayKey.Tray.Hotkeys;

/// <summary>Owns the app's global hotkeys: registers them with Windows and says when one is pressed. A hotkey works whichever program has focus, so
/// a combination another program already holds cannot be had, and that is a normal outcome here, not an error: <see cref="Set"/> returns
/// the reason in words for the settings window to show and leaves the previous binding as it was. It hangs a message-only window off the
/// UI thread (no window on screen, no timer, no polling), where Windows posts <c>WM_HOTKEY</c>, so it must be created, used and disposed
/// on the UI thread.</summary>
internal sealed class HotkeyManager : NativeWindow, IDisposable
{
    private const int WmHotkey = 0x0312;

    /// <summary>Do not repeat while the keys are held: a held combination is one press, not thirty.</summary>
    private const uint NoRepeat = 0x4000;

    private const int ErrorHotkeyAlreadyRegistered = 1409;
    private static readonly IntPtr MessageOnlyParent = new(-3);   // HWND_MESSAGE

    /// <summary>Each action has two ids, one in each half of this range, and holds one of them: a new combination is tried under the
    /// id it is not holding, while the old one is still registered (see <see cref="Set"/>).</summary>
    private const int SecondId = 0x100;

    private const int ActionMask = SecondId - 1;

    private readonly Dictionary<HotkeyAction, (Hotkey Key, int Id)> registered = [];

    public HotkeyManager() => CreateHandle(new CreateParams { Parent = MessageOnlyParent });

    public event EventHandler<HotkeyAction>? Pressed;

    public Hotkey? Of(HotkeyAction action) => registered.TryGetValue(action, out var held) ? held.Key : null;

    /// <summary>Registers <paramref name="hotkey"/> for <paramref name="action"/>, replacing what it had (<c>null</c> clears it). Returns
    /// <c>null</c> when done, otherwise why it could not be, in words for a person; the action then keeps the hotkey it had.</summary>
    public string? Set(HotkeyAction action, Hotkey? hotkey)
    {
        LastProblemInEnglish = null;
        if (hotkey is { IsUsable: false } unusable)
        {
            return Refused(Strings.Hotkey_WouldGetInTheWay, nameof(Strings.Hotkey_WouldGetInTheWay), unusable);
        }

        Hotkey? previous = Of(action);
        if (previous == hotkey)
        {
            return null;
        }

        if (hotkey is not { } wanted)
        {
            Unregister(action);
            return null;
        }

        // The new combination is tried while the old one is still held, under the other id, and the old one is let go
        // only once Windows has said yes. A refusal then leaves the old binding exactly as it was: there is nothing to put
        // back, and no window in which a failed put-back could leave a hotkey the settings show but Windows does not have.
        int id = registered.TryGetValue(action, out var held) && held.Id == (int)action ? (int)action | SecondId : (int)action;
        if (User32.RegisterHotKey(Handle, id, (uint)wanted.Modifiers | NoRepeat, (uint)wanted.Key))
        {
            Unregister(action);
            registered[action] = (wanted, id);
            return null;
        }

        int error = Marshal.GetLastPInvokeError();
        return error == ErrorHotkeyAlreadyRegistered
            ? Refused(Strings.Hotkey_AlreadyUsed, nameof(Strings.Hotkey_AlreadyUsed), wanted)
            : Refused(Strings.Hotkey_WindowsRefused, nameof(Strings.Hotkey_WindowsRefused), wanted);
    }

    /// <summary>The last refusal <see cref="Set"/> gave, in English with the hotkey as the settings file spells it, or <c>null</c> if the
    /// last call was accepted: what the log keeps, since a log pasted into a bug report reads the same whatever language the person uses.</summary>
    public string? LastProblemInEnglish { get; private set; }

    private string Refused(string format, string resourceName, Hotkey hotkey)
    {
        string english = Strings.ResourceManager.GetString(resourceName, CultureInfo.InvariantCulture) ?? resourceName;
        LastProblemInEnglish = string.Format(CultureInfo.InvariantCulture, english, hotkey);
        return Words.Format(format, HotkeyText.Display(hotkey));
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey && Enum.IsDefined((HotkeyAction)((int)m.WParam & ActionMask)))
        {
            Pressed?.Invoke(this, (HotkeyAction)((int)m.WParam & ActionMask));
            return;
        }

        base.WndProc(ref m);
    }

    public void Dispose()
    {
        foreach (HotkeyAction action in registered.Keys.ToArray())
        {
            Unregister(action);
        }

        if (Handle != IntPtr.Zero)
        {
            DestroyHandle();
        }
    }

    private void Unregister(HotkeyAction action)
    {
        if (registered.Remove(action, out var held))
        {
            _ = User32.UnregisterHotKey(Handle, held.Id);
        }
    }
}

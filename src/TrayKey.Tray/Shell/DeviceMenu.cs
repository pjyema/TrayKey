// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tray.Shell;

/// <summary>A tray submenu of the sound devices of one kind: Windows' default first, the devices plugged in, and a check on the choice in force
/// (<see cref="DeviceEntry"/>). The devices are read from Windows each time the menu is about to open (<see cref="Refresh"/>) and never kept,
/// since they come and go; its words are set by <see cref="ApplyText"/>, which a change of language calls.</summary>
internal sealed class DeviceMenu
{
    private readonly AudioSource source;
    private readonly Func<AudioSource, IReadOnlyList<AudioDevice>> listDevices;
    private readonly Action<AudioSource, AudioDevice?> choose;
    private IReadOnlyList<AudioDevice> active = [];
    private AudioDevice? chosen;

    public DeviceMenu(
        AudioSource source, Func<AudioSource, IReadOnlyList<AudioDevice>> listDevices, Action<AudioSource, AudioDevice?> choose, AudioDevice? chosen)
    {
        this.source = source;
        this.listDevices = listDevices;
        this.choose = choose;
        this.chosen = chosen;
        Item = new ToolStripMenuItem();
        TrayMenu.Style(Item.DropDown);
        ApplyText();
    }

    /// <summary>The menu's item, with the submenu under it.</summary>
    public ToolStripMenuItem Item { get; }

    /// <summary>Puts the item's words, and the line for Windows' default, in the language the app speaks now.</summary>
    public void ApplyText()
    {
        Item.Text = source == AudioSource.Microphone ? Strings.Menu_InputDevice : Strings.Menu_OutputDevice;
        Show();
    }

    /// <summary>Asks Windows which devices are plugged in now.</summary>
    public void Refresh()
    {
        active = listDevices(source);
        Show();
    }

    /// <summary>Remembers the device the person chose, or Windows' default when it is <c>null</c>. The lines are made again when the menu next
    /// opens, never here: this is called from a click on one of them, and an item must not be let go while it raises its own click.</summary>
    public void ShowChosen(AudioDevice? device) => chosen = device;

    private void Show()
    {
        foreach (ToolStripItem old in Item.DropDownItems.Cast<ToolStripItem>().ToList())
        {
            old.Dispose();
        }

        foreach (DeviceEntry entry in DeviceEntry.For(active, chosen))
        {
            // An ampersand in a device's name would otherwise underline the letter after it.
            Item.DropDownItems.Add(TrayMenu.Roomy(new ToolStripMenuItem(entry.Text.Replace("&", "&&", StringComparison.Ordinal), null,
                (_, _) => choose(source, entry.Device))
            {
                Checked = entry.Checked,
            }));
        }
    }
}

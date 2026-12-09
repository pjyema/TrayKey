// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;
using TrayKey.Tray.Localization;

namespace TrayKey.Tray.Shell;

/// <summary>One line of a device submenu: the device it chooses (<c>null</c> for Windows' default), the words on it and whether it is the choice in
/// force.</summary>
internal readonly record struct DeviceEntry(AudioDevice? Device, string Text, bool Checked)
{
    /// <summary>The lines of a submenu: Windows' default first, then the devices that are plugged in, then, if the person's choice is not among
    /// them, that choice as a device that is not connected (still checked: it is what the app goes back to once it is plugged in).</summary>
    public static IReadOnlyList<DeviceEntry> For(IReadOnlyList<AudioDevice> active, AudioDevice? chosen)
    {
        ArgumentNullException.ThrowIfNull(active);
        List<DeviceEntry> entries = [new(Device: null, Strings.Menu_WindowsDefaultDevice, Checked: chosen is null)];
        entries.AddRange(active.Select(device => new DeviceEntry(device, device.Name, Checked: device.Id == chosen?.Id)));
        if (chosen is not null && active.All(device => device.Id != chosen.Id))
        {
            entries.Add(new DeviceEntry(chosen, Words.Format(Strings.Menu_DeviceNotConnected, chosen.Name), Checked: true));
        }

        return entries;
    }
}

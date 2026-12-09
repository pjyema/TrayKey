// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tray.App;

/// <summary>Writes the devices a list offered to a detailed log, and only when the list is not what it was the last time: the tray menu and
/// Settings ask for the lists whenever they open or come forward, which is many times for one list.</summary>
internal sealed class DeviceListLog(IDiagnosticLog log)
{
    private readonly Dictionary<AudioSource, string> last = [];

    public void Offered(AudioSource source, IReadOnlyList<AudioDevice> devices)
    {
        ArgumentNullException.ThrowIfNull(devices);
        if (!log.Verbose)
        {
            return;
        }

        string names = devices.Count == 0 ? "none" : string.Join("; ", devices.Select(device => device.Name));
        if (last.TryGetValue(source, out string? before) && before == names)
        {
            return;
        }

        last[source] = names;
        log.Detail("devices", $"{(source == AudioSource.Microphone ? "input" : "output")} devices offered: {names}");
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Audio;

/// <summary>Tells <see cref="CaptureSupervisor"/> when the device it captures may have changed: the default device of the kind captured, or, when the
/// person chose a device, that device coming or going.</summary>
public interface IDeviceWatcher : IDisposable
{
    /// <summary>Raised, on any thread, when the device to capture may be another one. Windows may raise it several times for one change.</summary>
    event EventHandler? DeviceChanged;
}

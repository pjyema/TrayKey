// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.Versioning;
using NAudio.CoreAudioApi;

namespace TrayKey.Audio;

/// <summary>Watches Windows for what moves the device captured: for a source on Windows' default, a change of the default device of its kind; for
/// one on a chosen device, that device being plugged in or away (<see cref="DeviceRelevance"/> says which notifications count). Notifications
/// arrive on a Windows audio thread that must not call back into the audio stack, so this only raises an event; whoever handles it moves the work
/// elsewhere.</summary>
[SupportedOSPlatform("windows6.1")]
internal sealed class SystemDeviceWatcher : IDeviceWatcher
{
    private readonly MMDeviceEnumerator enumerator = new();
    private readonly MMDeviceNotificationClient notifications;
    private readonly DeviceRelevance relevance;
    private readonly DataFlow flow;
    private readonly Role role;

    /// <summary>Watches for <paramref name="source"/>; <paramref name="chosenId"/> is the device the person chose for it, or <c>null</c> for
    /// Windows' default.</summary>
    public SystemDeviceWatcher(AudioSource source, string? chosenId)
    {
        (flow, role) = AudioDevices.EndpointOf(source);
        relevance = new DeviceRelevance(chosenId, chosenId is not null && AudioDevices.IsActive(source, chosenId));
        notifications = enumerator.CreateNotificationClient(useSynchronizationContext: false);
        notifications.DefaultDeviceChanged += OnDefaultDeviceChanged;
        notifications.DeviceStateChanged += OnDeviceStateChanged;
        notifications.DeviceRemoved += OnDeviceRemoved;
    }

    public event EventHandler? DeviceChanged;

    public void Dispose()
    {
        notifications.DefaultDeviceChanged -= OnDefaultDeviceChanged;
        notifications.DeviceStateChanged -= OnDeviceStateChanged;
        notifications.DeviceRemoved -= OnDeviceRemoved;
        notifications.Dispose();
        enumerator.Dispose();
    }

    private void OnDefaultDeviceChanged(object? sender, DefaultDeviceChangedEventArgs e)
    {
        // Windows reports each role separately: only the one this source is taken from matters.
        if (e.Flow == flow && e.Role == role && relevance.DefaultChanged())
        {
            DeviceChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnDeviceStateChanged(object? sender, DeviceStateChangedEventArgs e)
    {
        if (e.DeviceId is { } id && relevance.StateChanged(id, e.NewState == DeviceState.Active))
        {
            DeviceChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnDeviceRemoved(object? sender, DeviceNotificationEventArgs e)
    {
        if (e.DeviceId is { } id && relevance.StateChanged(id, active: false))
        {
            DeviceChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.Versioning;
using NAudio.CoreAudioApi;

namespace TrayKey.Audio;

/// <summary>The sound devices of this PC that a source can be taken from, and which kind of device each source is: the output devices for this
/// PC's sound (captured in loopback), the input devices for the microphone. Nothing here throws for Windows refusing to answer.</summary>
[SupportedOSPlatform("windows6.1")]
public static class AudioDevices
{
    /// <summary>The devices of the kind <paramref name="source"/> is taken from that are plugged in and enabled, by name.</summary>
    public static IReadOnlyList<AudioDevice> Active(AudioSource source)
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using MMDeviceCollection endpoints = enumerator.EnumerateAudioEndPoints(EndpointOf(source).Flow, DeviceState.Active);
            List<AudioDevice> found = [];
            foreach (MMDevice endpoint in endpoints)
            {
                using (endpoint)
                {
                    found.Add(new AudioDevice(endpoint.ID, endpoint.FriendlyName));
                }
            }

            return [.. found.OrderBy(device => device.Name, StringComparer.CurrentCultureIgnoreCase)];
        }
        catch (Exception exception) when (OutputConnections.IsLookupFailure(exception))
        {
            return [];
        }
    }

    /// <summary>Whether the device <paramref name="id"/> is plugged in, enabled, and of the kind <paramref name="source"/> is taken from.</summary>
    public static bool IsActive(AudioSource source, string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using MMDevice? endpoint = FindActive(enumerator, source, id);
            return endpoint is not null;
        }
        catch (Exception exception) when (OutputConnections.IsLookupFailure(exception))
        {
            return false;
        }
    }

    /// <summary>The device <paramref name="id"/> if it is plugged in, enabled and of the kind <paramref name="source"/> is taken from; otherwise
    /// <c>null</c>. The caller disposes it.</summary>
    internal static MMDevice? FindActive(MMDeviceEnumerator enumerator, AudioSource source, string id)
    {
        MMDevice? endpoint = null;
        try
        {
            endpoint = enumerator.GetDevice(id);
            if (endpoint.DataFlow == EndpointOf(source).Flow && endpoint.State == DeviceState.Active)
            {
                MMDevice found = endpoint;
                endpoint = null;
                return found;
            }
        }
        catch (Exception exception) when (OutputConnections.IsLookupFailure(exception))
        {
            // An ID Windows no longer knows is a device that is gone.
        }
        finally
        {
            endpoint?.Dispose();
        }

        return null;
    }

    /// <summary>Which kind of device <paramref name="source"/> is taken from, and the role Windows' default of that kind is read in: the
    /// multimedia role for this PC's sound (the one players use), the console role for the microphone (what Windows calls the input).</summary>
    internal static (DataFlow Flow, Role Role) EndpointOf(AudioSource source) =>
        source == AudioSource.Microphone ? (DataFlow.Capture, Role.Console) : (DataFlow.Render, Role.Multimedia);
}

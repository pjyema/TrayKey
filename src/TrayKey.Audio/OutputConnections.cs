// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using NAudio.CoreAudioApi;
using Windows.Devices.Enumeration;

namespace TrayKey.Audio;

/// <summary>Tells whether an audio output is on Bluetooth. An endpoint carries the container ID of the physical device it belongs to, and a
/// device that is on Bluetooth has, in that container, a device of the Bluetooth enumerators (<c>BTHENUM</c>, <c>BTHLE</c>). The endpoint's
/// own enumerator is not enough: a laptop whose Bluetooth audio goes through its sound chip (Intel's offload path) has endpoints of the
/// sound chip's enumerator for the headphones, in the headphones' container. An output built into the PC has the PC's own container.</summary>
public static class OutputConnections
{
    /// <summary>The container of everything that is part of the PC itself: its speakers and its jacks.</summary>
    private static readonly Guid BuiltInContainer = new("00000000-0000-0000-ffff-ffffffffffff");

    /// <summary><c>PKEY_Device_ContainerId</c>.</summary>
    private static readonly PropertyKey ContainerId = new(new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"), 2);

    private static readonly string[] BluetoothEnumerators = ["BTHENUM\\", "BTHLE\\", "BTHLEDEVICE\\"];

    /// <summary>The connection of an endpoint in <paramref name="container"/>, given the instance IDs of the devices in that container. No container,
    /// or the PC's own, is wired; a container with a Bluetooth device in it is Bluetooth; any other is wired (a USB or HDMI device).</summary>
    public static OutputConnection Classify(Guid container, IEnumerable<string> deviceInstanceIds)
    {
        ArgumentNullException.ThrowIfNull(deviceInstanceIds);
        if (container == Guid.Empty || container == BuiltInContainer)
        {
            return OutputConnection.Wired;
        }

        return deviceInstanceIds.Any(id => BluetoothEnumerators.Any(prefix => id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            ? OutputConnection.Bluetooth
            : OutputConnection.Wired;
    }

    /// <summary>The connection of the render endpoint <paramref name="deviceId"/>, or of the default one when it is <c>null</c>;
    /// <see cref="OutputConnection.Unknown"/> if Windows will not say. It never throws: the light's delay is not worth a failed capture, so
    /// everything the lookup can fail with (<see cref="IsLookupFailure"/>) is an unknown connection, the finding of the endpoint included.</summary>
    public static OutputConnection FindFor(string? deviceId)
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using MMDevice endpoint = deviceId is not null
                ? enumerator.GetDevice(deviceId)
                : enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            return Find(endpoint);
        }
        catch (Exception exception) when (IsLookupFailure(exception))
        {
            return OutputConnection.Unknown;
        }
    }

    /// <summary>What a lookup of a connection can fail with: Windows' audio or device enumeration refusing, or the device being gone between
    /// the two calls. Anything else is a bug and is not swallowed.</summary>
    public static bool IsLookupFailure(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception is CoreAudioException or InvalidOperationException or AggregateException or System.Runtime.InteropServices.COMException
            or UnauthorizedAccessException or NotSupportedException or ArgumentException;
    }

    /// <summary>The connection of <paramref name="endpoint"/>, or <see cref="OutputConnection.Unknown"/> if Windows will not say (it never throws:
    /// the light's delay is not worth a failed capture). Asks the device enumeration for the devices in the endpoint's container, and gives
    /// up after two seconds.</summary>
    public static OutputConnection Find(MMDevice endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        try
        {
            if (!endpoint.Properties.TryGetValue(ContainerId, out Guid container))
            {
                return OutputConnection.Unknown;
            }

            if (container == Guid.Empty || container == BuiltInContainer)
            {
                return OutputConnection.Wired;
            }

            string query = $"System.Devices.ContainerId:=\"{{{container}}}\"";
            var finding = DeviceInformation.FindAllAsync(query, null, DeviceInformationKind.Device).AsTask();
            if (!finding.Wait(TimeSpan.FromSeconds(2)))
            {
                return OutputConnection.Unknown;
            }

            return Classify(container, finding.Result.Select(device => device.Id));
        }
        catch (Exception exception) when (IsLookupFailure(exception))
        {
            return OutputConnection.Unknown;
        }
    }
}

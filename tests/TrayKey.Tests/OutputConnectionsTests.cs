// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tests;

/// <summary>Whether an output is on Bluetooth, from the container its endpoint belongs to and the devices in that container. The IDs here are
/// made up; a real machine's are never written into a test.</summary>
public class OutputConnectionsTests
{
    private static readonly Guid BuiltIn = new("00000000-0000-0000-ffff-ffffffffffff");
    private static readonly Guid SomeDevice = new("11111111-2222-3333-4444-555555555555");

    [Fact]
    public void TheBuiltInContainer_AndNoContainer_AreWired_WhateverIsInThem()
    {
        Assert.Equal(OutputConnection.Wired, OutputConnections.Classify(BuiltIn, []));
        Assert.Equal(OutputConnection.Wired, OutputConnections.Classify(Guid.Empty, []));
        Assert.Equal(OutputConnection.Wired, OutputConnections.Classify(BuiltIn, [@"BTHENUM\DEV_000000000000\0&0"]));
    }

    [Theory]
    [InlineData(@"BTHENUM\DEV_AABBCCDDEEFF\7&24642C66&0&BLUETOOTHDEVICE_AABBCCDDEEFF")]
    [InlineData(@"BTHENUM\{0000110B-0000-1000-8000-00805F9B34FB}_VID&0002054C_PID&0F1E\7&24642C66&0&AABBCCDDEEFF_C00000000")]
    [InlineData(@"bthenum\dev_aabbccddeeff\lowercase")]
    [InlineData(@"BTHLE\DEV_AABBCCDDEEFF\8&1&0&2")]
    [InlineData(@"BTHLEDEVICE\{0000180F-0000-1000-8000-00805F9B34FB}_DEV_VID&01\1&2")]
    public void AContainerWithABluetoothDeviceInIt_IsBluetooth_ByAnyOfTheBluetoothEnumerators(string bluetoothDevice)
    {
        string[] devices =
        [
            @"SWD\MMDEVAPI\{0.0.0.00000000}.{00000000-0000-0000-0000-000000000001}",
            bluetoothDevice,
            @"INTELAUDIO\CTLR_DEV_7728\5&1&0&0",
        ];

        Assert.Equal(OutputConnection.Bluetooth, OutputConnections.Classify(SomeDevice, devices));
    }

    [Fact]
    public void AContainerWithoutOne_IsWired_ThoughItsEndpointsComeFromTheSoundChipOrAUsbAdapter()
    {
        string[] usb = [@"USB\VID_0000&PID_0000\123456", @"SWD\MMDEVAPI\{0.0.0.00000000}.{00000000-0000-0000-0000-000000000002}"];
        string[] jack = [@"HDAUDIO\FUNC_01&VEN_0000&DEV_0000\4&1&0&0001"];

        Assert.Equal(OutputConnection.Wired, OutputConnections.Classify(SomeDevice, usb));
        Assert.Equal(OutputConnection.Wired, OutputConnections.Classify(SomeDevice, jack));
        Assert.Equal(OutputConnection.Wired, OutputConnections.Classify(SomeDevice, []));
    }

    [Fact]
    public void ADeviceThatOnlyHasBluetoothInItsName_IsNotBluetooth()
    {
        Assert.Equal(OutputConnection.Wired, OutputConnections.Classify(SomeDevice, [@"USB\VID_0000&PID_0000\BTHENUM-adapter-of-a-different-kind"]));
    }

    // The runtime's reserved exception types are what a lookup is asked about: the filter is for COMException, and a bug is a NullReferenceException.
#pragma warning disable CA2201
    public static TheoryData<Exception> WhatALookupCanFailWith => new()
    {
        new System.Runtime.InteropServices.COMException("the device is gone", unchecked((int)0x80070490)),
        new UnauthorizedAccessException(),
        new ArgumentException("not a device id"),
        new InvalidOperationException(),
        new NotSupportedException(),
        new AggregateException(new InvalidOperationException()),
    };

    [Theory]
    [MemberData(nameof(WhatALookupCanFailWith))]
    public void EverythingTheLookupCanFailWith_IsAnUnknownConnection_NotAFailedCapture(Exception failure) =>
        Assert.True(OutputConnections.IsLookupFailure(failure));

    [Fact]
    public void ABug_IsNotSwallowedAsAnUnknownConnection()
    {
        Assert.False(OutputConnections.IsLookupFailure(new NullReferenceException()));
        Assert.False(OutputConnections.IsLookupFailure(new IndexOutOfRangeException()));
    }
#pragma warning restore CA2201

    [Fact]
    public void ADeviceThatIsNotThere_IsUnknown_AndNeverThrows() =>
        Assert.Equal(OutputConnection.Unknown, OutputConnections.FindFor("{0.0.0.00000000}.{00000000-0000-0000-0000-000000000000}"));
}

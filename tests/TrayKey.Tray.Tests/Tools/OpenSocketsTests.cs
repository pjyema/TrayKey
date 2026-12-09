// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Net;
using System.Net.Sockets;

namespace TrayKey.Tray.Tests;

/// <summary>The self-test's proof that the app opens no socket: the count sees a socket the process opens, and the step fails on any.</summary>
public class OpenSocketsTests
{
    [Fact]
    public void ATcpListener_IsCounted()
    {
        int before = OpenSockets.CountOf(Environment.ProcessId)!.Value;
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        Assert.True(OpenSockets.CountOf(Environment.ProcessId) > before);
    }

    [Fact]
    public void AnIPv6TcpListener_IsCounted()
    {
        Assert.SkipUnless(Socket.OSSupportsIPv6, "This machine has no IPv6.");
        int before = OpenSockets.CountOf(Environment.ProcessId)!.Value;
        using var listener = new TcpListener(IPAddress.IPv6Loopback, 0);
        listener.Start();

        Assert.True(OpenSockets.CountOf(Environment.ProcessId) > before);
    }

    [Fact]
    public void AUdpSocket_IsCounted()
    {
        int before = OpenSockets.CountOf(Environment.ProcessId)!.Value;
        using var client = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));

        Assert.True(OpenSockets.CountOf(Environment.ProcessId) > before);
    }

    [Fact]
    public void AnotherProcessesSockets_AreNotCounted()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        Assert.Equal(0, OpenSockets.CountOf(int.MaxValue));
    }

    [Theory]
    [InlineData(0, true, "network: no sockets")]
    [InlineData(2, false, "network: this process holds 2 socket(s)")]
    [InlineData(null, false, "network: Windows could not list this process's sockets")]
    public void TheStep_PassesOnNoSocketAndFailsOtherwise(int? sockets, bool passes, string line)
    {
        var steps = new List<(bool Ok, string What)>();

        SelfTest.ReportSockets((ok, what) => steps.Add((ok, what)), () => sockets);

        Assert.Equal([(passes, line)], steps);
    }
}

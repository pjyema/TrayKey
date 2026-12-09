// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.InteropServices;
using TrayKey.Tray.Platform;

namespace TrayKey.Tray.Tools;

/// <summary>
/// Counts the TCP and UDP endpoints, IPv4 and IPv6, that a process holds, for the self-test's proof that the app opens no socket. Windows lists
/// every endpoint of the machine with its owner, so the process's own are the rows that carry its id.
/// </summary>
internal static class OpenSockets
{
    private const uint AfInet = 2;
    private const uint AfInet6 = 23;
    private const int TcpTableOwnerPidAll = 5;
    private const int UdpTableOwnerPid = 1;
    private const uint InsufficientBuffer = 122;
    private const int Attempts = 4;

    private delegate uint Fetch(nint table, ref uint size);

    /// <summary>How many endpoints <paramref name="processId"/> holds, or <c>null</c> when Windows could not list them.</summary>
    public static int? CountOf(int processId)
    {
        // A row's size, and where its owner's id sits in it, in the four tables (MIB_TCPROW_OWNER_PID and the others).
        (Fetch Fetch, int RowSize, int OwnerOffset)[] tables =
        [
            ((nint table, ref uint size) => Iphlpapi.GetExtendedTcpTable(table, ref size, false, AfInet, TcpTableOwnerPidAll, 0), 24, 20),
            ((nint table, ref uint size) => Iphlpapi.GetExtendedTcpTable(table, ref size, false, AfInet6, TcpTableOwnerPidAll, 0), 56, 52),
            ((nint table, ref uint size) => Iphlpapi.GetExtendedUdpTable(table, ref size, false, AfInet, UdpTableOwnerPid, 0), 12, 8),
            ((nint table, ref uint size) => Iphlpapi.GetExtendedUdpTable(table, ref size, false, AfInet6, UdpTableOwnerPid, 0), 28, 24),
        ];

        int count = 0;
        foreach ((Fetch fetch, int rowSize, int ownerOffset) in tables)
        {
            int? owned = CountRows(fetch, rowSize, ownerOffset, processId);
            if (owned is null)
            {
                return null;
            }

            count += owned.Value;
        }

        return count;
    }

    private static int? CountRows(Fetch fetch, int rowSize, int ownerOffset, int processId)
    {
        uint size = 0;
        for (int attempt = 0; attempt < Attempts; attempt++)
        {
            nint buffer = size == 0 ? 0 : Marshal.AllocHGlobal((int)size);
            try
            {
                uint status = fetch(buffer, ref size);
                if (status == 0 && buffer != 0)
                {
                    int rows = Marshal.ReadInt32(buffer);
                    int owned = 0;
                    for (int row = 0; row < rows; row++)
                    {
                        if (Marshal.ReadInt32(buffer, sizeof(int) + (row * rowSize) + ownerOffset) == processId)
                        {
                            owned++;
                        }
                    }

                    return owned;
                }

                // The first call only asks how much room the table needs; the table can also grow between a call and the next.
                if (status != InsufficientBuffer)
                {
                    return null;
                }
            }
            finally
            {
                if (buffer != 0)
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
        }

        return null;
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.InteropServices;

namespace TrayKey.Tray.Platform;

/// <summary>The IP Helper functions (iphlpapi.dll) the self-test calls to list a process's sockets, declared once.</summary>
internal static partial class Iphlpapi
{
    [LibraryImport("iphlpapi.dll")]
    internal static partial uint GetExtendedTcpTable(
        nint table, ref uint size, [MarshalAs(UnmanagedType.Bool)] bool order, uint addressFamily, int tableClass, uint reserved);

    [LibraryImport("iphlpapi.dll")]
    internal static partial uint GetExtendedUdpTable(
        nint table, ref uint size, [MarshalAs(UnmanagedType.Bool)] bool order, uint addressFamily, int tableClass, uint reserved);
}

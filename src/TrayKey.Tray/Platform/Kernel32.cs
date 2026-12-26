// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.InteropServices;

namespace TrayKey.Tray.Platform;

/// <summary>The kernel32 functions the tray calls, declared once.</summary>
internal static partial class Kernel32
{
    [LibraryImport("kernel32.dll")]
    internal static partial IntPtr GetCurrentProcess();

    /// <summary>Asks Windows to start the program again, with these arguments, if it crashes or hangs: see <c>NativeCrashRestart</c>.</summary>
    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int RegisterApplicationRestart(string commandLine, int flags);

    [LibraryImport("kernel32.dll")]
    internal static partial int UnregisterApplicationRestart();

    /// <summary>Waits for an object to be signalled or the time to pass: 0 if it was, 0x102 if the time did.</summary>
    [LibraryImport("kernel32.dll")]
    internal static partial uint WaitForSingleObject(IntPtr handle, uint milliseconds);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetSystemPowerStatus(out SystemPowerStatus status);

    /// <summary>SYSTEM_POWER_STATUS: <see cref="SystemStatusFlag"/> is 1 while Windows' energy saver is on.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct SystemPowerStatus
    {
        public byte AcLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }

    // The buffer is a ref to its first UTF-16 unit, as a ushort: a blittable parameter, so the generated stub marshals nothing (a
    // char, an array or a span would want runtime marshalling turned off for the whole assembly). A null ref asks only for the size.
    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetUserPreferredUILanguages(uint flags, out uint count, ref ushort buffer, ref uint length);
}

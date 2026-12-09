// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace TrayKey.Tray.Platform;

/// <summary>The user32 functions the tray calls, declared once. Every import loads by its System32 path: the assembly-wide
/// <see cref="DefaultDllImportSearchPathsAttribute"/> in <c>Program.cs</c> says so, and the resolver set there enforces it.</summary>
internal static partial class User32
{
    /// <summary>Sets a property of a user object; with the process handle and index 7, whether Windows swallows an exception raised in a
    /// timer or window callback.</summary>
    [LibraryImport("user32.dll", EntryPoint = "SetUserObjectInformationW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetUserObjectInformation(IntPtr objectHandle, int index, ref int value, uint length);

    [LibraryImport("user32.dll")]
    internal static partial IntPtr GetDC(IntPtr window);

    /// <summary>A property a window carries by name; with <c>OleDropTargetInterface</c>, whether OLE has the window registered for drops.</summary>
    [LibraryImport("user32.dll", EntryPoint = "GetPropW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial IntPtr GetProp(IntPtr window, string name);

    [LibraryImport("user32.dll")]
    internal static partial int ReleaseDC(IntPtr window, IntPtr dc);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool RedrawWindow(nint window, nint update, nint region, uint flags);

    [LibraryImport("user32.dll")]
    internal static partial IntPtr BeginPaint(IntPtr window, out PaintStruct paint);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool EndPaint(IntPtr window, in PaintStruct paint);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool DestroyIcon(IntPtr handle);

    [LibraryImport("user32.dll")]
    internal static partial int GetSystemMetricsForDpi(int index, uint dpi);

    [LibraryImport("user32.dll")]
    internal static partial uint GetDpiForSystem();

    [LibraryImport("user32.dll")]
    internal static partial nint MonitorFromWindow(nint window, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "EnumDisplaySettingsW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool EnumDisplaySettingsW(string deviceName, int modeNumber, ref DeviceMode mode);

    [LibraryImport("user32.dll")]
    internal static partial short GetKeyState(int virtualKey);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool UnregisterHotKey(IntPtr window, int id);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ReleaseCapture();

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    internal static partial IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    /// <summary>Puts a message in a window's queue and returns at once, from any thread.</summary>
    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    /// <summary>The first child of <paramref name="parent"/> after <paramref name="after"/> (zero for the first) whose title is
    /// <paramref name="windowName"/>; with the message-only parent (-3), the message-only windows of this person's session.</summary>
    [LibraryImport("user32.dll", EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? className, string? windowName);

    [LibraryImport("user32.dll")]
    internal static partial uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    /// <summary>Lets the process <paramref name="processId"/> bring a window to the front, which Windows allows only to the process the person is
    /// working in, or one that process has named.</summary>
    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool AllowSetForegroundWindow(uint processId);

    /// <summary>Sends a message and waits for the answer, but no longer than <paramref name="timeoutMilliseconds"/> and not at all for a window
    /// whose program is hung (flags 2). Returns zero if it timed out or failed.</summary>
    [LibraryImport("user32.dll", EntryPoint = "SendMessageTimeoutW", SetLastError = true)]
    internal static partial IntPtr SendMessageTimeout(
        IntPtr window, int message, IntPtr wParam, ref CopyData lParam, uint flags, uint timeoutMilliseconds, out IntPtr result);

    /// <summary>COPYDATASTRUCT: what <c>WM_COPYDATA</c> carries from one process to another. Windows copies the buffer into the receiver's memory
    /// for the length of the call.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct CopyData
    {
        public nint Data;
        public uint Size;
        public IntPtr Pointer;
    }

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SystemParametersInfoW(uint action, uint parameter, out int value, uint winIni);

    [InlineArray(32)]
    internal struct Reserved
    {
        private byte element;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PaintStruct
    {
        public IntPtr Hdc;
        public int Erase;
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
        public int Restore;
        public int IncrementalUpdate;
        public Reserved Reserved;
    }

    /// <summary>A fixed 32-character name field. Its characters are <c>ushort</c>, not <c>char</c>, so that the struct is blittable and needs no
    /// marshalling code; nothing here reads them.</summary>
    [InlineArray(32)]
    internal struct Name32
    {
        private ushort element;
    }

    /// <summary>DEVMODEW, 220 bytes. The two unions are four ints and the fields after them are the ones the display branch of the struct
    /// uses.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct DeviceMode
    {
        public Name32 DeviceName;
        public ushort SpecVersion;
        public ushort DriverVersion;
        public ushort Size;
        public ushort DriverExtra;
        public uint Fields;
        public int PositionOrPrinterA;
        public int PositionOrPrinterB;
        public int OrientationOrPrinterC;
        public int FixedOutputOrPrinterD;
        public short Color;
        public short Duplex;
        public short YResolution;
        public short TrueTypeOption;
        public short Collate;
        public Name32 FormName;
        public ushort LogPixels;
        public uint BitsPerPel;
        public uint PelsWidth;
        public uint PelsHeight;
        public uint DisplayFlags;
        public uint DisplayFrequency;
        public uint IcmMethod;
        public uint IcmIntent;
        public uint MediaType;
        public uint DitherType;
        public uint Reserved1;
        public uint Reserved2;
        public uint PanningWidth;
        public uint PanningHeight;
    }
}

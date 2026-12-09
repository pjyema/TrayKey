// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Reflection;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace TrayKey.Tray.Platform;

/// <summary>
/// Makes every native library the app's assemblies import load from Windows' own folder. Each is a Windows DLL (user32, ole32, avrt...), and
/// in a self-contained build the app's folder is on the runtime's native search list, probed before the search-path attribute applies, so a
/// DLL of that name planted beside the executable (a portable copy is unzipped wherever the person puts it, Downloads included) would be
/// loaded instead. The assemblies are those that import anything: the tray's own and the two NAudio ones. ONNX Runtime ships beside the
/// executable and is loaded by its full path, so it is not here.
/// </summary>
internal static class SystemLibraries
{
    /// <summary>The assemblies whose imports the resolver covers; a test finds every import of the program's assemblies in one of them.</summary>
    public static IReadOnlyList<Assembly> Assemblies { get; } =
    [
        typeof(SystemLibraries).Assembly,
        typeof(MMDeviceEnumerator).Assembly,
        typeof(WaveFormat).Assembly,
    ];

    /// <summary>Where Windows' own copy of a library is: its name in the system folder.</summary>
    public static string PathOf(string name) => Path.Combine(Environment.SystemDirectory, name);

    /// <summary>Sets the resolver; before anything here calls a native function.</summary>
    public static void Register()
    {
        foreach (Assembly assembly in Assemblies)
        {
            NativeLibrary.SetDllImportResolver(assembly, static (name, _, _) => NativeLibrary.Load(PathOf(name)));
        }
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Reflection;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using TrayKey.Audio;

namespace TrayKey.Tray.Tests;

/// <summary>
/// Every native library the program's assemblies import is Windows' own and is loaded from the system folder: the resolver covers the
/// assembly that imports it, and maps its name to a path there that exists.
/// </summary>
public class NativeImportsTests
{
    private static readonly Assembly[] ProgramAssemblies =
    [
        typeof(SystemLibraries).Assembly,
        typeof(CaptureSupervisor).Assembly,
        typeof(MMDeviceEnumerator).Assembly,
        typeof(WaveFormat).Assembly,
    ];

    /// <summary>The library of every <c>DllImport</c> an assembly holds, including the P/Invokes that <c>LibraryImport</c> generates.</summary>
    private static string[] Imports(Assembly assembly)
    {
        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            types = [.. exception.Types.OfType<Type>()];
        }

        const BindingFlags all =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        return
        [
            .. types.SelectMany(type => type.GetMethods(all))
                .Select(method => method.GetCustomAttribute<DllImportAttribute>()?.Value)
                .OfType<string>(),
        ];
    }

    [Fact]
    public void TheImportsOfTheProgramsAssemblies_AreFound()
    {
        string[] imports = [.. ProgramAssemblies.SelectMany(Imports).Select(name => name.ToUpperInvariant()).Distinct()];

        Assert.Contains("USER32.DLL", imports);
        Assert.Contains("OLE32.DLL", imports);
        Assert.Contains("IPHLPAPI.DLL", imports);
    }

    [Fact]
    public void EveryAssemblyThatImportsSomething_IsCoveredByTheResolver()
    {
        foreach (Assembly assembly in ProgramAssemblies.Where(assembly => Imports(assembly).Length > 0))
        {
            Assert.Contains(assembly, SystemLibraries.Assemblies);
        }
    }

    [Fact]
    public void EveryImportedLibrary_ResolvesToWindowsOwnFolder_AndIsThere()
    {
        foreach (string library in ProgramAssemblies.SelectMany(Imports).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string path = SystemLibraries.PathOf(library);

            Assert.Equal(Environment.SystemDirectory, Path.GetDirectoryName(path));
            Assert.True(File.Exists(path) || File.Exists(path + ".dll"), $"{library} is not in {Environment.SystemDirectory}");
        }
    }

    [Fact]
    public void ALibraryNamedLikeAPath_StaysInsideWindowsOwnFolder()
    {
        Assert.StartsWith(Environment.SystemDirectory, Path.GetFullPath(SystemLibraries.PathOf("user32.dll")), StringComparison.OrdinalIgnoreCase);
    }
}

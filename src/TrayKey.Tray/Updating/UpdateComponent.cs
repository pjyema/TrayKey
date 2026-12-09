// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Reflection;
using System.Runtime.Loader;
using TrayKey.Core.Updates;

namespace TrayKey.Tray.Updating;

/// <summary>The optional update checker, found beside the app. The tray does not reference <c>TrayKey.Updates</c>: it loads the DLL by its full
/// path from the app's own folder, only if the file is there, and talks to it through Core's <see cref="IUpdateChecker"/>. A copy without the file
/// (the portable ZIP, or an install that left the box unticked) therefore has no update menu item, no setting and no network code to run.
/// Nothing here touches the network: loading an assembly makes no connection, and the checker does nothing until it is asked.</summary>
internal static class UpdateComponent
{
    /// <summary>The file the installer puts beside the exe when the person ticks the box.</summary>
    public const string FileName = "TrayKey.Updates.dll";

    private const string ExpectedAssembly = "TrayKey.Updates";

    private const string CheckerType = "TrayKey.Updates.UpdateChecker";

    /// <summary>The checker from <paramref name="folder"/>, or <c>null</c> when the file is not there or is not what it should be (the reason goes to
    /// <paramref name="log"/>). A damaged or foreign file is no checker rather than a crash at start.</summary>
    public static IUpdateChecker? TryLoad(string folder, Action<string> log)
    {
        string path = Path.Combine(folder, FileName);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            if (AssemblyName.GetAssemblyName(path).Name != ExpectedAssembly)
            {
                log($"{FileName} is not the update component; ignored");
                return null;
            }

            Assembly assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
            if (assembly.GetType(CheckerType) is not { } type || !typeof(IUpdateChecker).IsAssignableFrom(type)
                || Activator.CreateInstance(type) is not IUpdateChecker checker)
            {
                log($"{FileName} has no update checker; ignored");
                return null;
            }

            return checker;
        }
        catch (Exception exception) when (exception is BadImageFormatException or FileLoadException or FileNotFoundException or TypeLoadException
            or MissingMethodException or TargetInvocationException or IOException or UnauthorizedAccessException or ArgumentException
            or InvalidCastException or NotSupportedException or InvalidOperationException)
        {
            log($"{FileName} could not be loaded ({exception.GetType().Name}); ignored");
            return null;
        }
    }
}
